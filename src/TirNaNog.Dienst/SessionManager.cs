using System.Buffers;
using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using TirNaNog.Adapters;
using TirNaNog.Core;
using TirNaNog.Protocol;
using TirNaNog.Pty;

namespace TirNaNog.Dienst;

/// <summary>
/// Besitzt alle Sitzungen: startet sie, hält ihren Zustand, bedient angehängte Terminals und legt sie ab.
/// Jede Methode entspricht einer Methode aus Vertrag 0002; Fehler sind die Fehlercodes von dort.
/// </summary>
public sealed class SessionManager : IAsyncDisposable
{
    /// <summary>So lange wartet eine Sitzung auf ihr erstes Signal, bevor die Ausgabe gedeutet wird.</summary>
    public static readonly TimeSpan SignalGrace = TimeSpan.FromSeconds(20);

    /// <summary>So lange hat eine CLI nach Strg+C Zeit, sich selbst zu beenden.</summary>
    public static readonly TimeSpan StopGrace = TimeSpan.FromSeconds(5);

    /// <summary>Aktivität allein löst höchstens eine Mitteilung in dieser Zeit aus.</summary>
    public static readonly TimeSpan ActivityInterval = TimeSpan.FromSeconds(1);

    /// <summary>Name der Aufzeichnung im Ordner der Sitzung (Vertrag 0003, B5).</summary>
    public const string RecordFile = "signale.jsonl";

    private const string ServiceEndedDetail = "Dienst beendet";

    private const string StoppedByUserDetail = "vom Nutzer beendet";

    private const string AbortedByUserDetail = "vom Nutzer abgebrochen";

    private static readonly TimeSpan HarnessCacheFor = TimeSpan.FromSeconds(60);

    private static readonly UTF8Encoding Utf8NoBom = new(encoderShouldEmitUTF8Identifier: false);

    /// <summary>
    /// Abstand zwischen Text und Enter. Manche CLIs werten schnell getippten Text als Einfügen und ein Enter
    /// kurz danach als Zeilenwechsel statt als Absenden: Codex tut das 120 ms lang nach dem letzten Zeichen
    /// (<c>PASTE_ENTER_SUPPRESS_WINDOW</c> in <c>codex-rs/tui/src/bottom_pane/paste_burst.rs</c>). Der Abstand
    /// liegt mit dem Zweieinhalbfachen darüber, weil die CLI die Zeichen etwas später sieht, als der Hub sie
    /// schreibt.
    /// </summary>
    private static readonly TimeSpan SubmitDelay = TimeSpan.FromMilliseconds(300);

    private readonly HubOptions _options;
    private readonly IPtyFactory _ptyFactory;
    private IReadOnlyList<IHarnessAdapter> _adapters;
    private readonly ISessionStore _store;
    private readonly TimeProvider _time;
    private readonly HubLog _log;
    private readonly ConcurrentDictionary<string, LiveSession> _live = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, Session> _ended = new(StringComparer.Ordinal);

    /// <summary>Was im Terminal beendeter Verwaltungssitzungen stand (Vertrag 0008, Regel 13); nur im Speicher.</summary>
    private readonly ConcurrentDictionary<string, byte[]> _keptOutput = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, FeedListener> _feeds = new(StringComparer.Ordinal);
    private readonly IFeedTransport? _feedTransport;
    private readonly Lock _harnessLock = new();
    private IReadOnlyList<(IHarnessAdapter Adapter, HarnessInfo Info)>? _harnesses;
    private DateTimeOffset _harnessesAt;

    /// <param name="feedTransport">
    /// Öffnet die Ereignisströme CLI-eigener Dienste; null: der Dienst hört keinem zu (so in den Tests).
    /// </param>
    public SessionManager(
        HubOptions options,
        IPtyFactory ptyFactory,
        IReadOnlyList<IHarnessAdapter> adapters,
        ISessionStore store,
        TimeProvider time,
        HubLog log,
        IFeedTransport? feedTransport = null)
    {
        _options = options;
        _ptyFactory = ptyFactory;
        _adapters = adapters;
        _store = store;
        _time = time;
        _log = log;
        _feedTransport = feedTransport;

        // Was beim letzten Lauf noch lief, hat den Dienst nicht überlebt (Vertrag 0001, Fehler und Grenzen).
        var now = _time.GetUtcNow();
        foreach (var stored in _store.LoadAll())
        {
            var session = stored;
            if (!StateMachine.IsFinal(session.State))
            {
                session = session with
                {
                    State = SessionState.Failed,
                    StateSince = now,
                    StateDetail = ServiceEndedDetail,
                    StateSource = StateSource.Process,
                    Attention = false,
                    Pid = null,
                    EndedAt = now,
                };
                _store.Save(session);
            }

            _ended[session.Id] = session;
        }
    }

    /// <summary>Die Projekte, für Zuordnung und Worktrees (Vertrag 0004); null: der Dienst führt keine.</summary>
    public ProjectManager? Projects { get; set; }

    /// <summary>Wird bei jeder Änderung einer Sitzung gerufen, auch beim Anlegen.</summary>
    public Action<Session>? OnSessionChanged { get; set; }

    public Action<string>? OnSessionRemoved { get; set; }

    public Action<HubNotice>? OnNotice { get; set; }

    public IReadOnlyList<Harness> ListHarnesses() =>
        [.. Detect().Select(h => new Harness(
            h.Adapter.Id, h.Adapter.Name, h.Info.Installed, h.Info.Version, h.Info.Path, h.Adapter.Capabilities))];

    /// <summary>Die Profile (Vertrag 0004); null: der Dienst kennt nur die eingebauten.</summary>
    public ProfileManager? Profiles { get; set; }

    /// <summary>Der Stand der Abos; ohne ihn bekommt keine Sitzung die Statuszeile des Hubs (Vertrag 0005).</summary>
    public UsageManager? Usage { get; set; }

    /// <summary>Die Adapter mit dem, was über ihre CLI bekannt ist; höchstens eine Minute alt.</summary>
    public IReadOnlyList<(IHarnessAdapter Adapter, HarnessInfo Info)> Harnesses() => Detect();

    /// <summary>
    /// Liest eine Umgebungsvariable des Dienstes: nur beim Start einer Sitzung, deren CLI den Schlüssel einer
    /// Quelle unter eigenem Namen braucht (Vertrag 0008, Regel 23).
    /// </summary>
    public Func<string, string?> ReadVariable { get; set; } = Environment.GetEnvironmentVariable;

    /// <summary>
    /// Liest den gespeicherten Schlüssel einer Quelle für den Start einer Sitzung (Vertrag 0009, Regel 4).
    /// Ohne das hat keine Quelle einen gespeicherten Schlüssel.
    /// </summary>
    internal StoredKeyReader? ReadStoredKey { get; set; }

    /// <summary>Was der Schlüsselspeicher zum Schlüssel einer Quelle sagt, und der Wert, wenn er lesbar ist.</summary>
    internal delegate StoredKeyState StoredKeyReader(string sourceId, out string? value);

    /// <summary>Sagt je Kennung, ob die CLI angeschaltet ist; fehlt das, sind es alle.</summary>
    public Func<string, bool>? IsEnabled { get; set; }

    /// <summary>
    /// Eine CLI ist dazugekommen, weggefallen, ab- oder angeschaltet (Vertrag 0008): von nun an gelten diese
    /// Adapter, und der nächste Blick auf die CLIs liest sie neu. Laufende Sitzungen behalten den Adapter,
    /// mit dem sie starteten, und laufen weiter.
    /// </summary>
    public void SetAdapters(IReadOnlyList<IHarnessAdapter> adapters)
    {
        lock (_harnessLock)
        {
            _adapters = adapters;
            _harnesses = null;
        }
    }

    /// <summary>Der nächste Blick auf die CLIs liest sie neu, statt zu nehmen, was bis zu einer Minute alt ist.</summary>
    public void Rescan()
    {
        lock (_harnessLock)
        {
            _harnesses = null;
        }
    }

    /// <summary>Gerufen, wenn eine Verwaltungssitzung beendet und abgelegt ist (Vertrag 0008, Regel 13).</summary>
    public Action<Session>? MaintenanceEnded { get; set; }

    public IReadOnlyList<Profile> ListProfiles() =>
        Profiles?.List()
        ?? [.. Detect().Where(h => AdapterCatalog.HasProfile(h.Adapter, h.Info)).Select(h => AdapterCatalog.ProfileFor(h.Adapter, h.Info))];

    public IReadOnlyList<Session> List(bool includeEnded)
    {
        var sessions = new List<Session>();
        foreach (var live in _live.Values)
        {
            lock (live.Gate)
            {
                sessions.Add(live.Snapshot());
            }
        }

        if (includeEnded)
        {
            // Eine Sitzung, die gerade endet, steht kurz in beiden Listen; die laufende Fassung gewinnt.
            sessions.AddRange(_ended.Values.Where(e => sessions.TrueForAll(s => s.Id != e.Id)));
        }

        sessions.Sort((a, b) => string.CompareOrdinal(a.Id, b.Id));
        return sessions;
    }

    public Session Get(string sessionId)
    {
        if (_live.TryGetValue(sessionId, out var live))
        {
            lock (live.Gate)
            {
                return live.Snapshot();
            }
        }

        return _ended.TryGetValue(sessionId, out var ended) ? ended : throw UnknownSession(sessionId);
    }

    public Session Create(SessionCreateParams parameters)
    {
        var (adapter, info, profile, source) = FindProfile(parameters.ProfileId);
        CheckSize(parameters.Cols, parameters.Rows);
        var id = Ulid.New(_time.GetUtcNow());
        var cwd = parameters.Cwd;
        var projectId = string.IsNullOrWhiteSpace(parameters.ProjectId) ? null : parameters.ProjectId;
        string? worktree = null;
        var created = false;

        // Wo die Sitzung läuft (Vertrag 0004): im gewählten Worktree, sonst im genannten Ordner, sonst im
        // Ordner des Projekts. Ohne Projekt bekommt sie das, in dessen Ordner sie startet.
        if (parameters.Worktree is { } wanted)
        {
            if (Projects is null || projectId is null)
            {
                throw new RpcException(ErrorCodes.InvalidParams, "worktree verlangt projectId.");
            }

            if (!string.IsNullOrWhiteSpace(wanted.Path))
            {
                worktree = Projects.RequireWorktree(projectId, wanted.Path);
                if (string.IsNullOrWhiteSpace(cwd))
                {
                    cwd = worktree;
                }
                else if (!ProjectRules.Contains(worktree, cwd))
                {
                    throw new RpcException(ErrorCodes.InvalidParams, "cwd liegt nicht im gewählten Worktree.");
                }
            }
            else
            {
                worktree = Projects.CreateWorktree(
                    new WorktreeCreateParams(projectId, wanted.Name, wanted.Base), parameters.Title, id).Path;
                cwd = worktree;
                created = true;
            }
        }
        else if (projectId is not null)
        {
            var folder = (Projects ?? throw new RpcException(ErrorCodes.UnknownProject, $"Projekt unbekannt: {projectId}"))
                .PathOf(projectId);
            if (string.IsNullOrWhiteSpace(cwd))
            {
                cwd = folder;
            }
        }
        else
        {
            projectId = Projects?.Assign(cwd);
        }

        var title = string.IsNullOrWhiteSpace(parameters.Title)
            ? $"{profile.Name} · {Path.GetFileName(Path.TrimEndingDirectorySeparator(cwd ?? string.Empty))}"
            : parameters.Title.Trim();
        Session session;
        try
        {
            session = Launch(
                adapter, info, profile, cwd ?? string.Empty, title, projectId, parameters.Cols, parameters.Rows,
                adapter.BuildLaunch, id, worktree, source);
        }
        catch (RpcException e) when (created)
        {
            // Der Worktree ist leer und sauber; entfernt wird er trotzdem nur auf Wunsch (Vertrag 0004).
            throw new RpcException(e.Code, $"{e.Message} Der Worktree {worktree} ist angelegt und bleibt stehen.", e.Data);
        }

        if (projectId is not null)
        {
            Projects?.Touch(projectId);
        }

        return session;
    }

    /// <summary>Ein Projekt ist aus der Liste genommen: seine Sitzungen verlieren die Zuordnung (Regel 5).</summary>
    public void ClearProject(string projectId)
    {
        foreach (var live in _live.Values)
        {
            Session? snapshot = null;
            lock (live.Gate)
            {
                if (live.ProjectId == projectId)
                {
                    live.ProjectId = null;
                    snapshot = live.Snapshot();
                }
            }

            if (snapshot is not null)
            {
                Publish(snapshot, persist: true);
            }
        }

        foreach (var ended in _ended.Values.Where(e => e.ProjectId == projectId).ToList())
        {
            var cleared = ended with { ProjectId = null };
            if (_ended.TryUpdate(ended.Id, cleared, ended))
            {
                Publish(cleared, persist: true);
            }
        }
    }

    /// <summary>
    /// Startet die Befehlszeile eines freigegebenen Plans als sichtbare Sitzung (Vertrag 0008, Regel 9): im
    /// Benutzerordner, mit der Umgebung des Dienstes ohne die Schlüsselvariablen. Der Dienst hängt nichts an
    /// die Befehlszeile und tippt nichts hinein; Rückfragen beantwortet der Nutzer im Terminal. Gerufen nur
    /// von <see cref="HarnessMaintenance"/>, das den Plan aus <see cref="MaintenanceRules"/> gebaut und mit
    /// dem gezeigten verglichen hat.
    /// </summary>
    internal Session StartMaintenance(MaintenanceStart start)
    {
        CheckSize(start.Cols, start.Rows);
        var plan = start.Plan;
        if (plan.Command is not { Count: > 0 } command || plan.Way is not { } way)
        {
            throw new RpcException(ErrorCodes.InternalError, "Ein Plan ohne Befehlszeile lässt sich nicht ausführen.");
        }

        var cwd = _options.HomeDir;
        if (string.IsNullOrWhiteSpace(cwd) || !Directory.Exists(cwd))
        {
            throw new RpcException(ErrorCodes.FolderMissing, $"Ordner fehlt oder ist nicht lesbar: {cwd}");
        }

        var environment = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
        foreach (var name in SubscriptionGuard.KeyVariables.Concat(start.KeyVariables))
        {
            environment[name] = null;
        }

        // Vertrag 0009, Regel 7: der Name für gespeicherte Schlüssel gehört in keine Sitzung ohne Quelle.
        environment[SecretRules.SourceKeyVariable] = null;

        var now = _time.GetUtcNow();
        var id = Ulid.New(now);
        IPty pty;
        try
        {
            pty = _ptyFactory.Start(new PtyStart(start.Program, [.. command.Skip(1)], environment, cwd, start.Cols, start.Rows));
        }
        catch (Exception e) when (e is PtyStartException or IOException or UnauthorizedAccessException)
        {
            throw new RpcException(
                ErrorCodes.LaunchFailed,
                $"Start von {command[0]} gescheitert.",
                RpcConnection.ToElement(new DetailData(e.Message), ProtocolJson.Default.DetailData));
        }

        var title = MaintenanceRules.Title(plan.Action, start.Name);
        var live = new LiveSession(
            id,
            title,
            new Profile(string.Empty, title, plan.HarnessId, Billing.Unknown, Startable: false, Reason: null),
            start.Adapter,
            projectId: null,
            cwd,
            Convert.ToHexString(RandomNumberGenerator.GetBytes(16)),
            pty,
            start.Cols,
            start.Rows,
            now)
        {
            Maintenance = new SessionMaintenance(plan.HarnessId, plan.Action, way),
        };
        Session snapshot;
        lock (live.Gate)
        {
            snapshot = live.Snapshot();
        }

        _live[id] = live;
        Publish(snapshot, persist: true);
        _ = Task.Factory.StartNew(
            () => Pump(live), CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);
        return snapshot;
    }

    public Session Resume(SessionResumeParams parameters)
    {
        if (_live.ContainsKey(parameters.SessionId))
        {
            throw new RpcException(ErrorCodes.StateForbids, "Die Sitzung läuft noch.");
        }

        if (!_ended.TryGetValue(parameters.SessionId, out var ended))
        {
            throw UnknownSession(parameters.SessionId);
        }

        if (ended.Maintenance is not null)
        {
            throw new RpcException(
                ErrorCodes.StateForbids,
                "Eine Verwaltungssitzung lässt sich nicht fortsetzen. Lass dir den Plan neu zeigen und gib ihn frei.");
        }

        if (Profiles?.Exists(ended.ProfileId) == false)
        {
            throw ProfileManager.NotStartable("Das Profil dieser Sitzung gibt es nicht mehr; sie lässt sich nicht fortsetzen.");
        }

        var (adapter, info, profile, source) = FindProfile(ended.ProfileId);
        if (ended.Worktree is { } worktree && !Directory.Exists(worktree))
        {
            throw new RpcException(
                ErrorCodes.FolderMissing, $"Der Worktree der Sitzung fehlt; sie lässt sich nicht fortsetzen: {worktree}");
        }

        return Launch(
            adapter, info, profile, ended.Cwd, ended.Title, ended.ProjectId, parameters.Cols, parameters.Rows,
            request => adapter.BuildResume(ended, request)
                ?? throw new RpcException(ErrorCodes.StateForbids, $"{adapter.Name} kann diese Sitzung nicht fortsetzen."),
            worktree: ended.Worktree,
            source: source);
    }

    public SessionAttachResult Attach(SessionAttachParams parameters, object owner)
    {
        CheckSize(parameters.Cols, parameters.Rows);
        if (!_live.ContainsKey(parameters.SessionId) && _keptOutput.TryGetValue(parameters.SessionId, out var kept))
        {
            return Replay(kept, owner);
        }

        var live = RequireLive(parameters.SessionId);
        DataChannel channel;
        int replayBytes;
        lock (live.Gate)
        {
            foreach (var previous in live.Channels.Where(c => ReferenceEquals(c.Owner, owner)).ToList())
            {
                previous.Close();
                live.Channels.Remove(previous);
            }

            // Kopie des Puffers und Eintragen des Kanals in einem Zug: dazwischen geht keine Ausgabe verloren.
            var replay = live.Buffer.Snapshot();
            replayBytes = replay.Length;
            channel = new DataChannel(PipeNames.Data(_options.PipeName), owner, replay, live.WriteInputAsync);
            live.Channels.Add(channel);
            ResizeLocked(live, parameters.Cols, parameters.Rows);
        }

        _ = Task.Run(async () =>
        {
            await channel.RunAsync().ConfigureAwait(false);
            lock (live.Gate)
            {
                live.Channels.Remove(channel);
            }

            // Ausgetragen wird unter dem Riegel der Sitzung; danach ruft niemand den Kanal mehr.
            channel.Dispose();
        });
        return new SessionAttachResult(channel.PipeName, replayBytes);
    }

    /// <summary>
    /// Eine beendete Verwaltungssitzung ansehen (Vertrag 0008, Regel 13): der Kanal liefert, was in ihrem
    /// Terminal stand, und schließt. Eingaben nimmt er nicht an; es läuft nichts mehr.
    /// </summary>
    private SessionAttachResult Replay(byte[] output, object owner)
    {
        var channel = new DataChannel(PipeNames.Data(_options.PipeName), owner, output, _ => Task.CompletedTask);
        channel.Complete();
        _ = Task.Run(async () =>
        {
            await channel.RunAsync().ConfigureAwait(false);
            channel.Dispose();
        });
        return new SessionAttachResult(channel.PipeName, output.Length);
    }

    public void Detach(string sessionId, object owner)
    {
        if (!_live.TryGetValue(sessionId, out var live))
        {
            if (_ended.ContainsKey(sessionId))
            {
                return;
            }

            throw UnknownSession(sessionId);
        }

        CloseChannels(live, owner);
    }

    /// <summary>Eine Verbindung ist weg: ihre Datenkanäle schließen, ihre Sitzungen laufen weiter.</summary>
    public void DetachAll(object owner)
    {
        foreach (var live in _live.Values)
        {
            CloseChannels(live, owner);
        }
    }

    public void Resize(SessionResizeParams parameters)
    {
        CheckSize(parameters.Cols, parameters.Rows);
        var live = RequireLive(parameters.SessionId);
        lock (live.Gate)
        {
            ResizeLocked(live, parameters.Cols, parameters.Rows);
        }
    }

    public async Task SendTextAsync(SessionSendTextParams parameters)
    {
        var live = RequireLive(parameters.SessionId);
        if (live.Maintenance is not null)
        {
            // Vertrag 0008, Regel 9: Lizenz, Quellenvereinbarung und „wirklich entfernen?" beantwortet der
            // Nutzer selbst. Ein getipptes „j" über den Hub wäre der Schalter, den N3 verbietet.
            throw new RpcException(
                ErrorCodes.StateForbids, "In eine Verwaltungssitzung tippt der Hub nichts. Antworte im Terminal der Sitzung.");
        }

        var typed = parameters.Text.Length > 0;
        if (typed)
        {
            // Die Tasten des Adapters gehen im selben Zug hinter den Text: die CLI liest sie der Reihe nach,
            // also erst, wenn sie den Text ganz aufgenommen hat – wie lange das auch dauert.
            var keys = parameters.Submit ? live.Adapter.BeforeSubmit : null;
            await live.WriteInputAsync(Encoding.UTF8.GetBytes(parameters.Text + keys)).ConfigureAwait(false);
        }

        if (parameters.Submit)
        {
            // Ein Enter allein braucht weder Abstand noch Tasten davor: es folgt auf nichts, das der Hub eben
            // getippt hat, und in einer Auswahlliste würde eine Taste wie „Ende" die Wahl verschieben.
            if (typed)
            {
                await Task.Delay(SubmitDelay).ConfigureAwait(false);
            }

            await live.WriteInputAsync("\r"u8.ToArray()).ConfigureAwait(false);
        }
    }

    public Session MarkSeen(string sessionId)
    {
        if (!_live.TryGetValue(sessionId, out var live))
        {
            return Get(sessionId);
        }

        Session snapshot;
        bool changed;
        lock (live.Gate)
        {
            changed = live.Tracker.MarkSeen(_time.GetUtcNow());
            snapshot = live.Snapshot();
        }

        if (changed)
        {
            Publish(snapshot, persist: true);
        }

        return snapshot;
    }

    public async Task<Session> StopAsync(SessionStopParams parameters)
    {
        if (!_live.TryGetValue(parameters.SessionId, out var live))
        {
            return Get(parameters.SessionId);
        }

        // Von hier an ist jedes Ende ein Ende durch den Nutzer, gleich mit welchem Exit-Code (Vertrag 0002).
        lock (live.Gate)
        {
            live.StopRequested = true;
        }

        if (parameters.Mode == StopMode.Graceful)
        {
            await live.WriteInputAsync(new byte[] { 0x03 }).ConfigureAwait(false);
            if (await EndsWithinAsync(live, StopGrace).ConfigureAwait(false))
            {
                return await live.Ended.Task.ConfigureAwait(false);
            }
        }

        live.Pty.Kill();
        if (await EndsWithinAsync(live, StopGrace).ConfigureAwait(false))
        {
            return await live.Ended.Task.ConfigureAwait(false);
        }

        lock (live.Gate)
        {
            return live.Snapshot();
        }
    }

    /// <summary>
    /// Nimmt die Sperre eines Gates von der Sitzung (Vertrag 0007, Regel 4): das ändert nur die Anzeige, auch
    /// an einer beendeten Sitzung. Sperrt das Gate nicht, bleibt die Sitzung, wie sie ist.
    /// </summary>
    public Session ClearGate(string sessionId, string gate)
    {
        Session? ending = null;
        if (_live.TryGetValue(sessionId, out var live))
        {
            Session snapshot;
            bool changed;
            lock (live.Gate)
            {
                var cleared = GateRules.Clear(live.Gates, gate);
                changed = !ReferenceEquals(cleared, live.Gates);
                live.Gates = cleared;
                snapshot = live.Snapshot();
            }

            // Endet die Sitzung in diesem Augenblick, gilt ihre Fassung in der Liste der beendeten weiter unten.
            if (snapshot.EndedAt is null)
            {
                if (changed)
                {
                    Publish(snapshot, persist: true);
                }

                return snapshot;
            }

            ending = snapshot;
        }

        while (_ended.TryGetValue(sessionId, out var ended))
        {
            var cleared = GateRules.Clear(ended.Gates, gate);
            if (ReferenceEquals(cleared, ended.Gates))
            {
                return ended;
            }

            var next = ended with { Gates = cleared };
            if (_ended.TryUpdate(sessionId, next, ended))
            {
                Publish(next, persist: true);
                return next;
            }
        }

        return ending ?? throw UnknownSession(sessionId);
    }

    public void Remove(string sessionId)
    {
        if (_live.ContainsKey(sessionId))
        {
            throw new RpcException(ErrorCodes.StateForbids, "Nur beendete Sitzungen lassen sich entfernen.");
        }

        if (!_ended.TryRemove(sessionId, out _))
        {
            throw UnknownSession(sessionId);
        }

        _keptOutput.TryRemove(sessionId, out _);
        _store.Delete(sessionId);
        DeleteSessionDir(sessionId);
        OnSessionRemoved?.Invoke(sessionId);
    }

    public void ReportSignal(SignalReportParams parameters)
    {
        if (!_live.TryGetValue(parameters.SessionId, out var live))
        {
            if (_ended.ContainsKey(parameters.SessionId))
            {
                return;
            }

            throw UnknownSession(parameters.SessionId);
        }

        // Ohne passenden Zufallswert wird das Signal verworfen, ohne dem Absender etwas zu verraten.
        if (!CryptographicOperations.FixedTimeEquals(
            Encoding.UTF8.GetBytes(parameters.Token), Encoding.UTF8.GetBytes(live.Token)))
        {
            return;
        }

        if (parameters.Event == GateRules.Event)
        {
            // Vertrag 0007, Regel 2: die Meldung eines Gates geht am Adapter vorbei. Sie ändert den Zustand
            // nicht und zählt nicht als Signal der CLI.
            ReportGate(live, parameters.Payload);
            return;
        }

        var signal = new Signal(parameters.Event, parameters.Payload);
        if (live.Adapter.Usage is StatusLineUsage && parameters.Event == ClaudeAdapter.StatusLineEvent)
        {
            // Die Statuszeile sagt nichts über den Zustand der Sitzung; sie nennt nur das Kontingent.
            lock (live.Gate)
            {
                Record(live, signal, SignalWay.Hook, _time.GetUtcNow());
            }

            Usage?.ReportStatusLine(live.Adapter, live.Profile.Billing, parameters.Payload);
            return;
        }

        ApplySignal(live, signal, SignalWay.Hook);
    }

    /// <summary>
    /// Eine Meldung aus dem Ereignisstrom einer CLI (Vertrag 0003, B1). <paramref name="harnessSessionId"/>
    /// ist die Kennung der Sitzung bei der CLI; gehört sie zu keiner laufenden Sitzung, geschieht nichts.
    /// </summary>
    public void ReportFeedSignal(IHarnessAdapter adapter, string harnessSessionId, Signal signal)
    {
        foreach (var live in _live.Values)
        {
            if (!ReferenceEquals(live.Adapter, adapter))
            {
                continue;
            }

            bool match;
            lock (live.Gate)
            {
                match = live.Tracker.HarnessSessionId == harnessSessionId;
            }

            if (match)
            {
                ApplySignal(live, signal, SignalWay.Feed);
                return;
            }
        }
    }

    /// <summary>
    /// Einmal je Sekunde vom Dienst gerufen: deutet Ruhe als Zustand und liefert aufgeschobene Mitteilungen nach.
    /// </summary>
    public void Tick()
    {
        var now = _time.GetUtcNow();
        foreach (var live in _live.Values)
        {
            Session? snapshot = null;
            var stateChanged = false;
            lock (live.Gate)
            {
                if (live.EndedAt is not null)
                {
                    continue;
                }

                var result = ApplyHeuristic(live, [], now - live.LastOutputAt, now);
                stateChanged = result is ApplyResult.Changed or ApplyResult.Refreshed;
                if (stateChanged || (live.Dirty && now - live.LastNotifiedAt >= ActivityInterval))
                {
                    live.Dirty = false;
                    live.LastNotifiedAt = now;
                    snapshot = live.Snapshot();
                }
            }

            if (snapshot is not null)
            {
                Publish(snapshot, persist: stateChanged);
            }
        }
    }

    public async ValueTask DisposeAsync()
    {
        foreach (var feed in _feeds.Values)
        {
            await feed.DisposeAsync().ConfigureAwait(false);
        }

        _feeds.Clear();

        // Wie nach einem Absturz: die Sitzungen stehen als "Dienst beendet" in der Liste und lassen sich
        // fortsetzen, wenn die CLI das kann (Vertrag 0002, hub.shutdown).
        var ending = _live.Values.ToList();
        foreach (var live in ending)
        {
            lock (live.Gate)
            {
                live.ServiceEnding = true;
            }

            live.Pty.Kill();
        }

        foreach (var live in ending)
        {
            await EndsWithinAsync(live, StopGrace).ConfigureAwait(false);
        }
    }

    private static RpcException UnknownSession(string sessionId) =>
        new(ErrorCodes.UnknownSession, $"Sitzung unbekannt: {sessionId}");

    private static void CheckSize(int cols, int rows)
    {
        if (cols is < 1 or > 1000 || rows is < 1 or > 1000)
        {
            throw new RpcException(ErrorCodes.InvalidParams, "cols und rows müssen zwischen 1 und 1000 liegen.");
        }
    }

    private static void ResizeLocked(LiveSession live, int cols, int rows)
    {
        if (live.Cols == cols && live.Rows == rows)
        {
            return;
        }

        live.Cols = cols;
        live.Rows = rows;
        live.Pty.Resize(cols, rows);
    }

    private static void CloseChannels(LiveSession live, object owner)
    {
        lock (live.Gate)
        {
            foreach (var channel in live.Channels.Where(c => ReferenceEquals(c.Owner, owner)).ToList())
            {
                channel.Close();
                live.Channels.Remove(channel);
            }
        }
    }

    private static async Task<bool> EndsWithinAsync(LiveSession live, TimeSpan limit)
    {
        var finished = await Task.WhenAny(live.Ended.Task, Task.Delay(limit)).ConfigureAwait(false);
        return finished == live.Ended.Task;
    }

    private IReadOnlyList<(IHarnessAdapter Adapter, HarnessInfo Info)> Detect()
    {
        lock (_harnessLock)
        {
            var now = _time.GetUtcNow();
            if (_harnesses is null || now - _harnessesAt >= HarnessCacheFor)
            {
                // --version kostet je CLI bis zu einer Sekunde; nebeneinander statt nacheinander.
                // Eine abgeschaltete CLI wird nicht gesucht und nicht gefragt (Vertrag 0008, Regel 14).
                var infos = new HarnessInfo[_adapters.Count];
                var enabled = IsEnabled;
                Parallel.For(
                    0,
                    _adapters.Count,
                    i => infos[i] = enabled?.Invoke(_adapters[i].Id) == false ? HarnessInfo.Off : _adapters[i].Detect());
                _harnesses = [.. _adapters.Select((adapter, i) => (adapter, infos[i]))];
                _harnessesAt = now;
            }

            return _harnesses;
        }
    }

    /// <summary>Der Grund, wenn sich der Schlüssel einer Quelle zwischen dem Prüfen des Profils und dem Start geändert hat.</summary>
    internal const string KeyChanged = "Der Schlüssel der Quelle hat sich gerade geändert. Starte noch einmal.";

    /// <summary>
    /// Der gespeicherte Schlüssel der Quelle, an die das Profil gebunden ist; null, wenn dort keiner liegt.
    /// Ist der Speicher zu oder der Wert nicht lesbar, startet nichts (Vertrag 0009, Regeln 7 und 10). Das
    /// Profil hat das schon geprüft; hier steht die zweite Sicherung, falls sich dazwischen etwas geändert hat.
    /// </summary>
    private string? StoredKeyFor(Profile profile, SourceInfo? source)
    {
        // Einen gespeicherten Schlüssel hat nur eine Quelle der Art „kompatibel“. Was sonst unter einer Kennung
        // im Speicher liegt, ist zurückgeblieben und gehört dieser Quelle nicht (Vertrag 0009, N29).
        if (source is null
            || source.Kind != SourceRules.CompatibleKind
            || profile.SourceId is not { } sourceId
            || ReadStoredKey is not { } read)
        {
            return null;
        }

        var state = read(sourceId, out var value);
        var named = string.Equals(source.KeyVariable, SecretRules.SourceKeyVariable, StringComparison.OrdinalIgnoreCase);
        return state switch
        {
            StoredKeyState.Locked => throw ProfileManager.NotStartable(SecretRules.LockedProblem),
            StoredKeyState.Unreadable => throw ProfileManager.NotStartable(SecretRules.UnreadableProblem),

            // Der Adapter muss denselben Stand gesehen haben wie dieser Start, sonst zeigte die CLI auf die falsche Variable.
            StoredKeyState.Readable when named && !string.IsNullOrEmpty(value) => value,
            StoredKeyState.Missing when !named => null,
            _ => throw ProfileManager.NotStartable(KeyChanged),
        };
    }

    /// <summary>Das Profil für einen Start; unbekannt oder nicht startbar ist der Fehler -32003 mit Grund.</summary>
    private ResolvedProfile FindProfile(string profileId)
    {
        if (Profiles is { } profiles)
        {
            return profiles.Resolve(profileId);
        }

        foreach (var (adapter, info) in Detect())
        {
            var candidate = AdapterCatalog.ProfileFor(adapter, info);
            if (candidate.Id == profileId)
            {
                return candidate.Startable
                    ? new ResolvedProfile(adapter, info, candidate, null)
                    : throw ProfileManager.NotStartable(candidate.Reason ?? "Profil nicht startbar.");
            }
        }

        throw ProfileManager.NotStartable($"Profil unbekannt: {profileId}");
    }

    private Session Launch(
        IHarnessAdapter adapter,
        HarnessInfo info,
        Profile profile,
        string cwd,
        string title,
        string? projectId,
        int cols,
        int rows,
        Func<LaunchRequest, LaunchSpec> build,
        string? id = null,
        string? worktree = null,
        SourceInfo? source = null)
    {
        CheckSize(cols, rows);
        if (string.IsNullOrWhiteSpace(cwd) || !Directory.Exists(cwd))
        {
            throw new RpcException(ErrorCodes.FolderMissing, $"Ordner fehlt oder ist nicht lesbar: {cwd}");
        }

        var now = _time.GetUtcNow();
        id ??= Ulid.New(now);
        var token = Convert.ToHexString(RandomNumberGenerator.GetBytes(16));
        // Die Statuszeile des Hubs nur für Sitzungen über das Abo: nur dort nennt die CLI ein Kontingent.
        var statusLine = source is null
            && profile.Billing == Billing.Subscription
            && (Usage?.WantsStatusLine(adapter, cwd) ?? false);
        var request = new LaunchRequest(
            id, token, cwd, profile, _options.DataDir, cols, rows, _options.SignalProgram, source, profile.Model, statusLine);
        LaunchSpec spec;
        try
        {
            spec = build(request);
        }
        catch (InvalidOperationException e)
        {
            // Der Adapter kann mit Quelle oder Modell des Profils nicht: lieber kein Start als einer, der
            // still etwas anderes anspricht.
            throw ProfileManager.NotStartable(e.Message);
        }

        // Zweite Sicherung des Abo-Schutzes: kein Adapter bringt einen Headless-Start durch (ADR 0001).
        if (SubscriptionGuard.FindHeadlessSwitch(spec.Arguments) is { } headless)
        {
            throw new RpcException(
                ErrorCodes.InternalError, $"Adapter {adapter.Id} verlangt einen Headless-Start ({headless}); verweigert.");
        }

        var environment = new Dictionary<string, string?>(spec.Environment, StringComparer.OrdinalIgnoreCase)
        {
            [PipeNames.OverrideVariable] = _options.PipeName,
        };
        PutSignalProgramOnPath(environment);

        // Vertrag 0008, Regel 23 und N62: braucht die CLI den Schlüssel einer Quelle unter eigenem Namen,
        // liest der Dienst ihn erst hier und setzt ihn nur in die Umgebung dieses einen Prozesses. Der Wert
        // steht in keiner Ablage, keinem Protokoll, keiner Mitteilung und keiner Startdatei.
        //
        // Vertrag 0009, Regeln 4 bis 7: liegt der Schlüssel im Schlüsselspeicher, gilt er vor der Variable. Der
        // Adapter hat dann nur den festen Namen TIRNANOG_SOURCE_KEY gesehen. Diese Variable fällt aus jeder
        // Sitzung; nur wo die CLI sie selbst liest (Codex, OpenCode), setzt der Dienst sie auf den Wert.
        environment[SecretRules.SourceKeyVariable] = null;
        var storedKey = StoredKeyFor(profile, source);
        if (storedKey is not null && spec.ReadsKeyVariable)
        {
            environment[SecretRules.SourceKeyVariable] = storedKey;
        }

        foreach (var (target, name) in spec.Secrets)
        {
            if (string.Equals(name, SecretRules.SourceKeyVariable, StringComparison.OrdinalIgnoreCase))
            {
                environment[target] = storedKey ?? throw ProfileManager.NotStartable(KeyChanged);
                continue;
            }

            var value = ReadVariable(name);
            if (string.IsNullOrEmpty(value))
            {
                throw ProfileManager.NotStartable(
                    $"Die Variable {name} mit dem Schlüssel der Quelle ist nicht gesetzt. Setze sie und starte den Dienst neu: "
                    + "er kennt nur, was bei seinem Start gesetzt war.");
            }

            environment[target] = value;
        }

        IPty pty;
        try
        {
            WriteFiles(request.SessionDir, spec.Files);
            pty = _ptyFactory.Start(new PtyStart(spec.Program, spec.Arguments, environment, cwd, cols, rows));
        }
        catch (Exception e) when (e is PtyStartException or IOException or UnauthorizedAccessException)
        {
            DeleteSessionDir(id);
            throw new RpcException(
                ErrorCodes.LaunchFailed,
                $"Start von {adapter.Name} gescheitert.",
                RpcConnection.ToElement(new DetailData(e.Message), ProtocolJson.Default.DetailData));
        }

        var live = new LiveSession(id, title, profile, adapter, projectId, cwd, token, pty, cols, rows, now)
        {
            StreamSignals = adapter.CreateStreamSignals(),
            Worktree = worktree,
        };
        Session snapshot;
        lock (live.Gate)
        {
            // Gibt der Adapter der CLI die Kennung vor, ist sie vom ersten Augenblick an bekannt: zum
            // Fortsetzen und um Meldungen aus dem Ereignisstrom zuzuordnen.
            live.Tracker.Apply(new StateChange(null, HarnessSessionId: spec.HarnessSessionId), StateSource.Process, now);
            snapshot = live.Snapshot();
        }

        _live[id] = live;
        Publish(snapshot, persist: true);
        ListenToFeed(adapter);

        foreach (var notice in spec.Notices)
        {
            OnNotice?.Invoke(new HubNotice(NoticeLevel.Warn, notice, id));
        }

        if (info is { Installed: true, VersionChecked: false })
        {
            OnNotice?.Invoke(new HubNotice(
                NoticeLevel.Warn, $"Adapter {adapter.Name} ist nicht gegen Fassung {info.Version ?? "?"} geprüft.", id));
        }

        _ = Task.Factory.StartNew(
            () => Pump(live), CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);
        return snapshot;
    }

    /// <summary>Liest die Ausgabe einer Sitzung, bis ihr Programm beendet ist. Läuft auf einem eigenen Thread.</summary>
    private void Pump(LiveSession live)
    {
        var buffer = new byte[16 * 1024];
        try
        {
            while (true)
            {
                int read;
                try
                {
                    read = live.Pty.Output.Read(buffer, 0, buffer.Length);
                }
                catch (Exception e) when (e is IOException or ObjectDisposedException)
                {
                    break;
                }

                if (read <= 0)
                {
                    break;
                }

                OnOutput(live, buffer.AsSpan(0, read));
            }
        }
        finally
        {
            Finish(live);
        }
    }

    private void OnOutput(LiveSession live, ReadOnlySpan<byte> output)
    {
        var now = _time.GetUtcNow();
        Session? snapshot = null;
        bool stateChanged;
        lock (live.Gate)
        {
            live.Buffer.Append(output);
            foreach (var channel in live.Channels)
            {
                channel.Enqueue(output);
            }

            var sinceLastOutput = now - live.LastOutputAt;
            live.LastOutputAt = now;
            live.LastActivityAt = now;

            // Erst, was die CLI selbst im Strom über sich sagt; dann, falls noch nötig, die Deutung.
            stateChanged = false;
            if (live.StreamSignals is { } stream)
            {
                foreach (var signal in stream.Read(output))
                {
                    stateChanged |= ApplySignalLocked(live, signal, SignalWay.Stream, now);
                }
            }

            var result = ApplyHeuristic(live, output, sinceLastOutput, now);
            stateChanged |= result is ApplyResult.Changed or ApplyResult.Refreshed;
            if (stateChanged || now - live.LastNotifiedAt >= ActivityInterval)
            {
                live.Dirty = false;
                live.LastNotifiedAt = now;
                snapshot = live.Snapshot();
            }
            else
            {
                live.Dirty = true;
            }
        }

        if (snapshot is not null)
        {
            Publish(snapshot, persist: stateChanged);
        }
    }

    /// <summary>
    /// Die Ausgabe-Deutung gilt, wenn die CLI gar keine Signale liefert, oder wenn 20 Sekunden nach dem
    /// Start noch keines kam (Vertrag 0003). Den Vorrang der Quellen regelt danach der SessionTracker.
    /// </summary>
    private static ApplyResult ApplyHeuristic(
        LiveSession live, ReadOnlySpan<byte> output, TimeSpan sinceLastOutput, DateTimeOffset now)
    {
        if (live.Adapter.Heuristic is not { } heuristic)
        {
            return ApplyResult.Unchanged;
        }

        var active = !live.Adapter.Capabilities.Signals
            || (!live.SignalSeen && now - live.CreatedAt >= SignalGrace);
        if (!active || heuristic.Observe(output, sinceLastOutput) is not { } change)
        {
            return ApplyResult.Unchanged;
        }

        return live.Tracker.Apply(change, StateSource.Output, now);
    }

    private void Finish(LiveSession live)
    {
        int code;
        try
        {
            code = live.Pty.Exited.GetAwaiter().GetResult();
        }
        catch (Exception e) when (e is IOException or InvalidOperationException or OperationCanceledException)
        {
            code = -1;
        }

        var now = _time.GetUtcNow();
        Session snapshot;
        lock (live.Gate)
        {
            StateChange end;
            if (live.ServiceEnding)
            {
                end = new StateChange(SessionState.Failed, ServiceEndedDetail);
            }
            else if (live.StopRequested)
            {
                // Ein abgebrochener Verwaltungsbefehl ist gescheitert, nicht beendet (Vertrag 0008, Fehler
                // und Grenzen): was er halb getan hat, weiß der Hub nicht.
                end = live.Maintenance is null
                    ? new StateChange(SessionState.Exited, StoppedByUserDetail)
                    : new StateChange(SessionState.Failed, AbortedByUserDetail);
            }
            else
            {
                end = code == 0 ? new StateChange(SessionState.Exited) : new StateChange(SessionState.Failed, $"Exit-Code {code}");
            }

            live.Tracker.Apply(end, StateSource.Process, now);
            live.EndedAt = now;
            live.ExitCode = code;
            live.LastActivityAt = now;
            foreach (var channel in live.Channels)
            {
                channel.Complete();
            }

            if (live.Maintenance is not null)
            {
                // Regel 13: eine beendete Verwaltungssitzung steht mit ihrer Ausgabe da, auch für den, der
                // nicht zusah. Im Speicher, bis sie entfernt wird oder der Dienst endet.
                _keptOutput[live.Id] = live.Buffer.Snapshot();
            }

            snapshot = live.Snapshot();
        }

        // Erst in die Liste der beendeten, dann aus der der laufenden: die Sitzung ist nie unauffindbar.
        _ended[live.Id] = snapshot;
        _live.TryRemove(live.Id, out _);
        Publish(snapshot, persist: true);
        live.Pty.DisposeAsync().AsTask().GetAwaiter().GetResult();
        live.Ended.TrySetResult(snapshot);
        if (snapshot.Maintenance is not null && !live.ServiceEnding)
        {
            // Regel 13: nach dem Ende liest der Dienst die CLI neu. Hört er selbst gerade auf, liest er sie
            // beim nächsten Start.
            MaintenanceEnded?.Invoke(snapshot);
        }
    }

    private void ApplySignal(LiveSession live, Signal signal, SignalWay way)
    {
        var now = _time.GetUtcNow();
        Session? snapshot = null;
        lock (live.Gate)
        {
            if (live.EndedAt is null && ApplySignalLocked(live, signal, way, now))
            {
                live.LastActivityAt = now;
                live.LastNotifiedAt = now;
                snapshot = live.Snapshot();
            }
        }

        if (snapshot is not null)
        {
            Publish(snapshot, persist: true);
        }
    }

    /// <summary>
    /// Die Meldung eines Gates (Vertrag 0007): setzt oder löscht die Sperre an der Sitzung. Grund und
    /// Gegenstand gehen nie in das Protokoll des Dienstes; sie können Teile einer Befehlszeile enthalten.
    /// </summary>
    private void ReportGate(LiveSession live, JsonElement? payload)
    {
        if (GateRules.Parse(payload) is not { } report)
        {
            lock (live.Gate)
            {
                if (live.LoggedEvents.Add(GateRules.Event))
                {
                    _log.Write($"Sitzung {live.Id}: Meldung eines Gates verworfen (Form passt nicht).");
                }
            }

            return;
        }

        var now = _time.GetUtcNow();
        Session? snapshot = null;
        lock (live.Gate)
        {
            if (live.EndedAt is not null)
            {
                return;
            }

            var next = GateRules.Apply(live.Gates, report, now);
            var changed = !ReferenceEquals(next, live.Gates);
            live.Gates = next;

            // Regel 6: eine Abweisung ruft den Nutzer; eine Nachfrage nicht, die Sitzung wartet dann ohnehin.
            if (report.Decision == GateDecision.Deny && live.Tracker.CallAttention())
            {
                changed = true;
            }

            if (changed)
            {
                live.LastNotifiedAt = now;
                snapshot = live.Snapshot();
            }
        }

        if (snapshot is not null)
        {
            Publish(snapshot, persist: true);
        }
    }

    /// <summary>
    /// Deutet ein Signal und wendet es an; liefert true, wenn sich die Sitzung dadurch geändert hat. Nur
    /// unter dem Riegel der Sitzung aufrufen. Die Nutzlast geht dabei nie in das Protokoll.
    /// </summary>
    private bool ApplySignalLocked(LiveSession live, Signal signal, SignalWay way, DateTimeOffset now)
    {
        Record(live, signal, way, now);
        var change = live.Adapter.Interpret(signal);

        // Ein Hook oder der Ereignisstrom meldet alle Zustände: von da an wird die Ausgabe nicht mehr
        // gedeutet. Im Terminal-Strom meldet manche CLI nur, dass sie wartet (Codex); die Deutung bleibt
        // dann, bis der Strom auch einen anderen Zustand gemeldet hat – sonst bliebe "wartet" für immer stehen.
        if (way != SignalWay.Stream || change is { State: not null and not SessionState.Blocked })
        {
            live.SignalSeen = true;
        }

        if (change is null)
        {
            if (way == SignalWay.Hook && live.LoggedEvents.Add(signal.Event))
            {
                _log.Write($"Sitzung {live.Id}: Signal '{signal.Event}' ohne Bedeutung für {live.Adapter.Id}.");
            }

            return false;
        }

        var result = live.Tracker.Apply(change, StateSource.Signal, now);
        if (result == ApplyResult.Rejected)
        {
            _log.Write($"Sitzung {live.Id}: Übergang {live.Tracker.State} -> {change.State} verworfen.");
        }

        return result is ApplyResult.Changed or ApplyResult.Refreshed;
    }

    /// <summary>Schreibt das Signal in die Aufzeichnung der Sitzung, wenn das eingeschaltet ist (B5).</summary>
    private void Record(LiveSession live, Signal signal, SignalWay way, DateTimeOffset now)
    {
        if (!_options.RecordSignals)
        {
            return;
        }

        var buffer = new ArrayBufferWriter<byte>();
        using (var writer = new Utf8JsonWriter(buffer))
        {
            writer.WriteStartObject();
            writer.WriteString("at", now);
            writer.WriteString("way", way switch { SignalWay.Hook => "hook", SignalWay.Stream => "stream", _ => "feed" });
            writer.WriteString("event", signal.Event);
            if (signal.Payload is { } payload)
            {
                // Nur was der Adapter auswertet, mit seinem Wert; von allem anderen Name und Art.
                writer.WritePropertyName("payload");
                try
                {
                    SignalRecording.Write(writer, payload, live.Adapter.SignalFields);
                }
                catch (ArgumentException)
                {
                    // Ein Name oder Text, der sich nicht schreiben lässt: dann fehlt diese Zeile.
                    return;
                }
            }

            writer.WriteEndObject();
        }

        try
        {
            var folder = SessionDir(live.Id);
            Directory.CreateDirectory(folder);
            File.AppendAllText(
                Path.Combine(folder, RecordFile), Encoding.UTF8.GetString(buffer.WrittenSpan) + "\n", Utf8NoBom);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // Eine Aufzeichnung, die nicht geht, darf keine Sitzung stören.
        }
    }

    private string SessionDir(string sessionId) => Path.Combine(_options.DataDir, LaunchFile.Folder, sessionId);

    /// <summary>
    /// Regel 6 aus Vertrag 0003: der Ordner von tirnanog.exe steht vorn im PATH der Sitzung, damit ein Hook
    /// überall "tirnanog signal" heißen kann, gleich welche Shell die CLI dafür nimmt.
    /// </summary>
    private void PutSignalProgramOnPath(Dictionary<string, string?> environment)
    {
        var folder = Path.GetDirectoryName(_options.SignalProgram);
        if (string.IsNullOrEmpty(folder))
        {
            return;
        }

        var path = environment.TryGetValue("PATH", out var planned) && planned is not null
            ? planned
            : Environment.GetEnvironmentVariable("PATH");
        if (string.IsNullOrEmpty(path))
        {
            environment["PATH"] = folder;
        }
        else if (!path.StartsWith(folder + Path.PathSeparator, StringComparison.OrdinalIgnoreCase))
        {
            environment["PATH"] = folder + Path.PathSeparator + path;
        }
    }

    /// <summary>Legt ab, was der Adapter für den Start auf der Platte braucht – nur im Ordner der Sitzung.</summary>
    private static void WriteFiles(string sessionDir, IReadOnlyList<LaunchFile> files)
    {
        if (files.Count == 0)
        {
            return;
        }

        var root = Path.GetFullPath(sessionDir);
        foreach (var file in files)
        {
            var target = Path.GetFullPath(Path.Combine(root, file.RelativePath));
            if (Path.IsPathRooted(file.RelativePath)
                || !target.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            {
                throw new IOException($"Die Startdatei {file.RelativePath} läge außerhalb des Ordners der Sitzung.");
            }

            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.WriteAllText(target, file.Content, Utf8NoBom);
        }
    }

    private void DeleteSessionDir(string sessionId)
    {
        try
        {
            var folder = SessionDir(sessionId);
            if (Ulid.IsValid(sessionId) && Directory.Exists(folder))
            {
                Directory.Delete(folder, recursive: true);
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            _log.Write($"Sitzung {sessionId}: Ordner der Sitzung ließ sich nicht entfernen ({e.GetType().Name}).");
        }
    }

    /// <summary>Hört dem Ereignisstrom der CLI zu, sobald ihre erste Sitzung läuft (Vertrag 0003, E2 a).</summary>
    private void ListenToFeed(IHarnessAdapter adapter)
    {
        if (_feedTransport is null || adapter.Feed is not { } feed)
        {
            return;
        }

        lock (_harnessLock)
        {
            if (!_feeds.ContainsKey(adapter.Id))
            {
                _feeds[adapter.Id] = new FeedListener(
                    adapter.Name,
                    feed,
                    _options.HomeDir,
                    _feedTransport,
                    () => _live.Values.Any(l => ReferenceEquals(l.Adapter, adapter)),
                    (harnessSessionId, signal) => ReportFeedSignal(adapter, harnessSessionId, signal),
                    _log);
            }
        }
    }

    private LiveSession RequireLive(string sessionId)
    {
        if (_live.TryGetValue(sessionId, out var live))
        {
            return live;
        }

        throw _ended.ContainsKey(sessionId)
            ? new RpcException(ErrorCodes.StateForbids, "Die Sitzung ist beendet.")
            : UnknownSession(sessionId);
    }

    private void Publish(Session session, bool persist)
    {
        if (persist)
        {
            try
            {
                _store.Save(session);
            }
            catch (Exception e) when (e is IOException or Microsoft.Data.Sqlite.SqliteException or ObjectDisposedException)
            {
                _log.Write($"Sitzung {session.Id}: Ablegen gescheitert ({e.GetType().Name}).");
            }
        }

        OnSessionChanged?.Invoke(session);
    }
}
