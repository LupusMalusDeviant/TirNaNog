using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;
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

    private const string ServiceEndedDetail = "Dienst beendet";

    private static readonly TimeSpan HarnessCacheFor = TimeSpan.FromSeconds(60);

    /// <summary>Manche CLIs werten Text und Enter in einem Zug als Einfügen und schicken dann nicht ab.</summary>
    private static readonly TimeSpan SubmitDelay = TimeSpan.FromMilliseconds(80);

    private readonly HubOptions _options;
    private readonly IPtyFactory _ptyFactory;
    private readonly IReadOnlyList<IHarnessAdapter> _adapters;
    private readonly ISessionStore _store;
    private readonly TimeProvider _time;
    private readonly HubLog _log;
    private readonly ConcurrentDictionary<string, LiveSession> _live = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, Session> _ended = new(StringComparer.Ordinal);
    private readonly Lock _harnessLock = new();
    private IReadOnlyList<(IHarnessAdapter Adapter, HarnessInfo Info)>? _harnesses;
    private DateTimeOffset _harnessesAt;

    public SessionManager(
        HubOptions options,
        IPtyFactory ptyFactory,
        IReadOnlyList<IHarnessAdapter> adapters,
        ISessionStore store,
        TimeProvider time,
        HubLog log)
    {
        _options = options;
        _ptyFactory = ptyFactory;
        _adapters = adapters;
        _store = store;
        _time = time;
        _log = log;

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

    /// <summary>Wird bei jeder Änderung einer Sitzung gerufen, auch beim Anlegen.</summary>
    public Action<Session>? OnSessionChanged { get; set; }

    public Action<string>? OnSessionRemoved { get; set; }

    public Action<HubNotice>? OnNotice { get; set; }

    public IReadOnlyList<Harness> ListHarnesses() =>
        [.. Detect().Select(h => new Harness(
            h.Adapter.Id, h.Adapter.Name, h.Info.Installed, h.Info.Version, h.Info.Path, h.Adapter.Capabilities))];

    public IReadOnlyList<Profile> ListProfiles() =>
        [.. Detect().Select(h => AdapterCatalog.ProfileFor(h.Adapter, h.Info))];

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
        var (adapter, info) = FindProfile(parameters.ProfileId, out var profile);
        var title = string.IsNullOrWhiteSpace(parameters.Title)
            ? $"{profile.Name} · {Path.GetFileName(Path.TrimEndingDirectorySeparator(parameters.Cwd))}"
            : parameters.Title.Trim();
        return Launch(
            adapter, info, profile, parameters.Cwd, title, parameters.ProjectId, parameters.Cols, parameters.Rows,
            adapter.BuildLaunch);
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

        var (adapter, info) = FindProfile(ended.ProfileId, out var profile);
        return Launch(
            adapter, info, profile, ended.Cwd, ended.Title, ended.ProjectId, parameters.Cols, parameters.Rows,
            request => adapter.BuildResume(ended, request)
                ?? throw new RpcException(ErrorCodes.StateForbids, $"{adapter.Name} kann diese Sitzung nicht fortsetzen."));
    }

    public SessionAttachResult Attach(SessionAttachParams parameters, object owner)
    {
        CheckSize(parameters.Cols, parameters.Rows);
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
        if (parameters.Text.Length > 0)
        {
            await live.WriteInputAsync(Encoding.UTF8.GetBytes(parameters.Text)).ConfigureAwait(false);
        }

        if (parameters.Submit)
        {
            await Task.Delay(SubmitDelay).ConfigureAwait(false);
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

        _store.Delete(sessionId);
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

        var change = live.Adapter.Interpret(new Signal(parameters.Event, parameters.Payload));
        var now = _time.GetUtcNow();
        Session? snapshot = null;
        lock (live.Gate)
        {
            live.SignalSeen = true;
            if (change is null)
            {
                if (live.LoggedEvents.Add(parameters.Event))
                {
                    _log.Write($"Sitzung {live.Id}: Signal '{parameters.Event}' ohne Bedeutung für {live.Adapter.Id}.");
                }

                return;
            }

            var result = live.Tracker.Apply(change, StateSource.Signal, now);
            if (result == ApplyResult.Rejected)
            {
                _log.Write($"Sitzung {live.Id}: Übergang {live.Tracker.State} -> {change.State} verworfen.");
            }
            else if (result is ApplyResult.Changed or ApplyResult.Refreshed)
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
        foreach (var live in _live.Values)
        {
            live.Pty.Kill();
        }

        foreach (var live in _live.Values)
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
                var infos = new HarnessInfo[_adapters.Count];
                Parallel.For(0, _adapters.Count, i => infos[i] = _adapters[i].Detect());
                _harnesses = [.. _adapters.Select((adapter, i) => (adapter, infos[i]))];
                _harnessesAt = now;
            }

            return _harnesses;
        }
    }

    private (IHarnessAdapter Adapter, HarnessInfo Info) FindProfile(string profileId, out Profile profile)
    {
        foreach (var (adapter, info) in Detect())
        {
            var candidate = AdapterCatalog.ProfileFor(adapter, info);
            if (candidate.Id != profileId)
            {
                continue;
            }

            if (!candidate.Startable)
            {
                throw NotStartable(candidate.Reason ?? "Profil nicht startbar.");
            }

            profile = candidate;
            return (adapter, info);
        }

        throw NotStartable($"Profil unbekannt: {profileId}");
    }

    private static RpcException NotStartable(string reason) => new(
        ErrorCodes.ProfileNotStartable,
        reason,
        RpcConnection.ToElement(new ReasonData(reason), ProtocolJson.Default.ReasonData));

    private Session Launch(
        IHarnessAdapter adapter,
        HarnessInfo info,
        Profile profile,
        string cwd,
        string title,
        string? projectId,
        int cols,
        int rows,
        Func<LaunchRequest, LaunchSpec> build)
    {
        CheckSize(cols, rows);
        if (string.IsNullOrWhiteSpace(cwd) || !Directory.Exists(cwd))
        {
            throw new RpcException(ErrorCodes.FolderMissing, $"Ordner fehlt oder ist nicht lesbar: {cwd}");
        }

        var now = _time.GetUtcNow();
        var id = Ulid.New(now);
        var token = Convert.ToHexString(RandomNumberGenerator.GetBytes(16));
        var spec = build(new LaunchRequest(id, token, cwd, profile, _options.DataDir, cols, rows));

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

        IPty pty;
        try
        {
            pty = _ptyFactory.Start(new PtyStart(spec.Program, spec.Arguments, environment, cwd, cols, rows));
        }
        catch (PtyStartException e)
        {
            throw new RpcException(
                ErrorCodes.LaunchFailed,
                $"Start von {adapter.Name} gescheitert.",
                RpcConnection.ToElement(new DetailData(e.Message), ProtocolJson.Default.DetailData));
        }

        var live = new LiveSession(id, title, profile, adapter, projectId, cwd, token, pty, cols, rows, now);
        Session snapshot;
        lock (live.Gate)
        {
            snapshot = live.Snapshot();
        }

        _live[id] = live;
        Publish(snapshot, persist: true);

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
            var result = ApplyHeuristic(live, output, sinceLastOutput, now);
            stateChanged = result is ApplyResult.Changed or ApplyResult.Refreshed;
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
            live.Tracker.Apply(
                code == 0 ? new StateChange(SessionState.Exited) : new StateChange(SessionState.Failed, $"Exit-Code {code}"),
                StateSource.Process,
                now);
            live.EndedAt = now;
            live.ExitCode = code;
            live.LastActivityAt = now;
            foreach (var channel in live.Channels)
            {
                channel.Complete();
            }

            snapshot = live.Snapshot();
        }

        // Erst in die Liste der beendeten, dann aus der der laufenden: die Sitzung ist nie unauffindbar.
        _ended[live.Id] = snapshot;
        _live.TryRemove(live.Id, out _);
        Publish(snapshot, persist: true);
        live.Pty.DisposeAsync().AsTask().GetAwaiter().GetResult();
        live.Ended.TrySetResult(snapshot);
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
