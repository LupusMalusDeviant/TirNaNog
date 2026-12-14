using System.Collections.Concurrent;
using System.IO.Pipes;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using System.Threading.Channels;
using TirNaNog.Core;
using TirNaNog.Protocol;

namespace TirNaNog.Dienst;

/// <summary>Auf dieser Pipe läuft schon ein Dienst.</summary>
public sealed class HubAlreadyRunningException : Exception
{
    public HubAlreadyRunningException()
        : this("Der Dienst läuft bereits.")
    {
    }

    public HubAlreadyRunningException(string message)
        : base(message)
    {
    }

    public HubAlreadyRunningException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}

/// <summary>
/// Der Dienst nimmt keine Verbindungen mehr an und endet deshalb: das Annehmen ist mehrmals in Folge
/// gescheitert (Vertrag 0002, zweiter Nachtrag vom 2026-12-13).
/// </summary>
public sealed class HubAcceptFailedException : Exception
{
    public HubAcceptFailedException()
        : this("Das Annehmen von Verbindungen ist gescheitert.")
    {
    }

    public HubAcceptFailedException(string message)
        : base(message)
    {
    }

    public HubAcceptFailedException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}

/// <summary>
/// Der Steuerkanal des Dienstes (Vertrag 0002): nimmt Verbindungen auf der Named Pipe an, bildet jede
/// Methode auf die Sitzungsverwaltung ab und schickt Mitteilungen an alle angemeldeten Clients.
/// </summary>
public sealed class HubServer : IAsyncDisposable
{
    /// <summary>
    /// ERROR_NO_DATA als HRESULT („Die Pipe wird gerade geschlossen“): so meldet Windows beim Warten auf eine
    /// Verbindung einen Client, der schon verbunden hatte und wieder gegangen ist.
    /// </summary>
    private const int ClientAlreadyGone = unchecked((int)0x800700E8);

    /// <summary>So oft in Folge darf das Annehmen scheitern; beim letzten Mal endet der Dienst.</summary>
    public const int AcceptAttempts = 5;

    /// <summary>So viele gescheiterte Versuche stehen je Lauf im Protokoll; das Ende des Dienstes steht dort immer.</summary>
    public const int AcceptLogLines = 10;

    /// <summary>Die Pause nach einem gescheiterten Versuch: ein Fehler, der sofort wiederkommt, dreht den Dienst nicht heiß.</summary>
    public static readonly TimeSpan AcceptPause = TimeSpan.FromMilliseconds(200);

    private readonly HubOptions _options;
    private readonly SessionManager _sessions;
    private readonly ProjectManager _projects;
    private readonly SourceManager _sources;
    private readonly SecretManager _secrets;
    private readonly ProfileManager _profiles;
    private readonly UsageManager _usage;
    private readonly SkillSync _skills;
    private readonly McpSync _mcp;
    private readonly HarnessDirectory _harnesses;
    private readonly HarnessMaintenance _maintenance;
    private readonly HubLog _log;
    private readonly string _version;
    private readonly DateTimeOffset _startedAt;
    private readonly ConcurrentDictionary<Client, byte> _clients = new();
    private readonly CancellationTokenSource _shutdown = new();
    private NamedPipeServerStream _listener;
    private bool _discardLogged;
    private int _acceptFailuresLogged;

    /// <param name="listener">Die mit <see cref="Claim"/> belegte Pipe; sie gehört von nun an dem Server.</param>
    public HubServer(
        HubOptions options,
        SessionManager sessions,
        ProjectManager projects,
        SourceManager sources,
        SecretManager secrets,
        ProfileManager profiles,
        UsageManager usage,
        SkillSync skills,
        McpSync mcp,
        HarnessDirectory harnesses,
        HarnessMaintenance maintenance,
        HubLog log,
        string version,
        TimeProvider time,
        NamedPipeServerStream listener)
    {
        _listener = listener;
        NextListener = () => CreateListener(options.PipeName, first: false);
        _options = options;
        _sessions = sessions;
        _projects = projects;
        _sources = sources;
        _secrets = secrets;
        _profiles = profiles;
        _usage = usage;
        _skills = skills;
        _mcp = mcp;
        _harnesses = harnesses;
        _maintenance = maintenance;
        _log = log;
        _version = version;
        _startedAt = time.GetUtcNow();
        _sessions.OnSessionChanged = session =>
        {
            Broadcast(Methods.SessionChanged, RpcConnection.ToElement(session, ProtocolJson.Default.Session));
            _projects.Observe(session);
        };
        _projects.OnProjectChanged = project =>
            Broadcast(Methods.ProjectChanged, RpcConnection.ToElement(project, ProtocolJson.Default.Project));
        _projects.OnProjectRemoved = id => Broadcast(
            Methods.ProjectRemoved,
            RpcConnection.ToElement(new ProjectRemovedNotice(id), ProtocolJson.Default.ProjectRemovedNotice));
        _sources.OnSourceChanged = source =>
        {
            Broadcast(Methods.SourceChanged, RpcConnection.ToElement(source, ProtocolJson.Default.ModelSource));

            // Mit dem Zustand einer Quelle ändert sich, welche Profile startbar sind.
            _profiles.SourceChanged(source);
        };
        _profiles.OnProfileChanged = profile =>
            Broadcast(Methods.ProfileChanged, RpcConnection.ToElement(profile, ProtocolJson.Default.Profile));
        _profiles.OnProfileRemoved = id => Broadcast(
            Methods.ProfileRemoved,
            RpcConnection.ToElement(new ProfileRemovedNotice(id), ProtocolJson.Default.ProfileRemovedNotice));
        // Vertrag 0009: die Mitteilung trägt den Stand des Schlüsselspeichers, nie einen Schlüssel oder ein Passwort.
        _secrets.OnSecretsChanged = status =>
            Broadcast(Methods.SecretsChanged, RpcConnection.ToElement(status, ProtocolJson.Default.SecretStoreStatus));
        _sources.OnSourceRemoved = id => Broadcast(
            Methods.SourceRemoved,
            RpcConnection.ToElement(new SourceRemovedNotice(id), ProtocolJson.Default.SourceRemovedNotice));
        _sessions.OnSessionRemoved = id => Broadcast(
            Methods.SessionRemoved,
            RpcConnection.ToElement(new SessionRemovedNotice(id), ProtocolJson.Default.SessionRemovedNotice));
        _usage.OnUsageChanged = report =>
            Broadcast(Methods.UsageChanged, RpcConnection.ToElement(report, ProtocolJson.Default.UsageReport));
        _skills.OnChanged = report =>
            Broadcast(Methods.SkillsChanged, RpcConnection.ToElement(report, ProtocolJson.Default.SkillReport));
        _mcp.OnChanged = report =>
            Broadcast(Methods.McpChanged, RpcConnection.ToElement(report, ProtocolJson.Default.McpReport));
        _harnesses.OnChanged = harness =>
            Broadcast(Methods.HarnessChanged, RpcConnection.ToElement(harness, ProtocolJson.Default.Harness));
        _harnesses.OnRemoved = id => Broadcast(
            Methods.HarnessRemoved,
            RpcConnection.ToElement(new HarnessRemovedNotice(id), ProtocolJson.Default.HarnessRemovedNotice));
        _sessions.OnNotice = notice =>
            Broadcast(Methods.HubNotice, RpcConnection.ToElement(notice, ProtocolJson.Default.HubNotice));
    }

    /// <summary>
    /// Belegt die Pipe als Erster. Gibt es sie schon, läuft ein anderer Dienst:
    /// <see cref="HubAlreadyRunningException"/>. Das geschieht vor allem anderen, damit ein zweiter Start
    /// weder Ablage noch Protokoll des laufenden Dienstes anfasst.
    /// </summary>
    public static NamedPipeServerStream Claim(string pipeName)
    {
        try
        {
            return CreateListener(pipeName, first: true);
        }
        catch (Exception e) when (e is UnauthorizedAccessException or IOException)
        {
            throw new HubAlreadyRunningException($"Auf {pipeName} läuft bereits ein Dienst.", e);
        }
    }

    /// <summary>
    /// Nimmt Verbindungen an und tickt einmal je Sekunde, bis abgebrochen wird oder ein Client mit
    /// hub.shutdown das Ende verlangt.
    /// </summary>
    public async Task RunAsync(CancellationToken cancellationToken)
    {
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, _shutdown.Token);
        cancellationToken = stop.Token;
        _log.Write($"Dienst {_version} gestartet, Pipe {_options.PipeName}.");
        var ticker = TickAsync(cancellationToken);
        try
        {
            await AcceptAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            // Regulärer Halt.
        }
        finally
        {
            // Erst abbrechen, dann auf den Takt warten: er endet nur mit dem Abbruch. Verlässt die Annahme
            // ihre Schleife mit einem Fehler, bliebe der Dienst sonst hier stehen – am Leben, taub, und ohne
            // dass es irgendwo stünde.
            await stop.CancelAsync().ConfigureAwait(false);
            await ticker.ConfigureAwait(false);
            _log.Write("Dienst beendet.");
        }
    }

    /// <summary>
    /// Legt den nächsten Zuhörer an. Im Betrieb bleibt das, wie es ist; ein Test setzt es, um nachzustellen,
    /// dass das Annehmen scheitert – am Warten (ein Zuhörer, der nicht mehr taugt) oder schon am Anlegen.
    /// </summary>
    public Func<NamedPipeServerStream> NextListener { get; set; }

    /// <summary>
    /// Nimmt Verbindungen an, bis abgebrochen wird. Scheitert das an etwas, das der Dienst nicht kennt, nimmt
    /// er mit einem neuen Zuhörer weiter an: seine Sitzungen überleben einen einzelnen Fehler. Erst nach
    /// <see cref="AcceptAttempts"/> Fehlschlägen in Folge – ohne eine Verbindung dazwischen, die er bedient –
    /// endet er, mit <see cref="HubAcceptFailedException"/> (Vertrag 0002, zweiter Nachtrag vom 2026-12-13).
    /// </summary>
    private async Task AcceptAsync(CancellationToken cancellationToken)
    {
        // Ob sich auf _listener warten lässt; sonst ist er verbraucht und vor dem nächsten Warten zu ersetzen.
        var fresh = true;

        // Eine verbrauchte Instanz, die noch dem Server gehört: sie schließt erst, wenn die neue steht.
        NamedPipeServerStream? spent = null;

        // Gesetzt, solange eine bediente Verbindung die einzige Instanz ist, die dem Server sicher bleibt: der
        // nächste Zuhörer ließ sich nicht anlegen. Ihre Instanz schließt erst, wenn wieder einer steht – auch
        // wenn ihr Client vorher geht. Sonst stünde die Pipe leer, ein zweiter Dienst könnte sie nehmen, und
        // dieser stiege beim nächsten Versuch dazu (Vertrag 0002, zweiter Nachtrag vom 2026-12-14).
        TaskCompletionSource? held = null;
        var failures = 0;
        while (!cancellationToken.IsCancellationRequested)
        {
            try
            {
                if (!fresh)
                {
                    // Erst der neue Zuhörer, dann das Schließen: die Pipe ist nie unbesetzt.
                    _listener = NextListener();
                    fresh = true;
                    held?.TrySetResult();
                    held = null;
                    var old = spent;
                    spent = null;
                    if (old is not null)
                    {
                        await old.DisposeAsync().ConfigureAwait(false);
                    }
                }

                var pipe = _listener;
                fresh = false;
                spent = pipe;
                try
                {
                    await pipe.WaitForConnectionAsync(cancellationToken).ConfigureAwait(false);
                }
                catch (IOException e) when (e.HResult == ClientAlreadyGone)
                {
                    // Ein Client hat verbunden und ist gegangen, bevor der Dienst auf dieser Instanz wartete –
                    // vor dem ersten Warten nach dem Start oder zwischen zwei Verbindungen. Die Instanz ist
                    // damit verbraucht; der Dienst läuft weiter.
                    if (!_discardLogged)
                    {
                        // Einmal je Lauf: ein Client, der das in einer Schleife tut, füllt das Protokoll nicht.
                        _discardLogged = true;
                        _log.Write("Verbindung verworfen: ein Client ging, bevor der Dienst auf ihn wartete. "
                            + "Weitere solche Verbindungen stehen in diesem Lauf nicht mehr hier.");
                    }

                    continue;
                }

                // Die Verbindung gehört von hier an dem, der sie bedient.
                spent = null;
                failures = 0;
                var keep = Task.CompletedTask;
                try
                {
                    // Der nächste Zuhörer steht, bevor diese Verbindung bedient wird: geht ihr Client sofort
                    // wieder, ist die Pipe trotzdem nie unbesetzt.
                    _listener = NextListener();
                    fresh = true;
                }
                catch
                {
                    // Kein Zuhörer: dann hält die Instanz dieser Verbindung die Pipe, bis wieder einer steht.
                    held = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                    keep = held.Task;
                    throw;
                }
                finally
                {
                    // Bedient wird sie auch dann, wenn sich der nächste Zuhörer nicht anlegen ließ.
                    _ = ServeAsync(pipe, keep, cancellationToken);
                }
            }
            catch (Exception e) when (!cancellationToken.IsCancellationRequested)
            {
                // Das Warten oder das Anlegen des Zuhörers ist an etwas anderem gescheitert. Ins Protokoll
                // geht die Art des Fehlers, nicht sein Text.
                failures++;
                var kind = $"{e.GetType().Name}, 0x{e.HResult:X8}";
                if (failures >= AcceptAttempts)
                {
                    // Der Dienst endet: dann hält er auch keine Instanz mehr zurück.
                    held?.TrySetResult();
                    _log.Write($"Annehmen gescheitert ({kind}), zum {failures}. Mal in Folge: der Dienst endet.");
                    throw new HubAcceptFailedException(
                        $"Das Annehmen von Verbindungen ist {failures}-mal in Folge gescheitert, zuletzt mit {kind}.", e);
                }

                if (_acceptFailuresLogged < AcceptLogLines)
                {
                    _acceptFailuresLogged++;
                    _log.Write($"Annehmen gescheitert ({kind}), zum {failures}. Mal in Folge: der Dienst legt einen "
                        + "neuen Zuhörer an und nimmt weiter an."
                        + (_acceptFailuresLogged == AcceptLogLines
                            ? " Weitere solche Fehler stehen in diesem Lauf nicht mehr hier."
                            : string.Empty));
                }

                await Task.Delay(AcceptPause, cancellationToken).ConfigureAwait(false);
            }
        }
    }

    public async ValueTask DisposeAsync()
    {
        await _listener.DisposeAsync().ConfigureAwait(false);

        foreach (var client in _clients.Keys)
        {
            await client.DisposeAsync().ConfigureAwait(false);
        }

        _shutdown.Dispose();
    }

    private static JsonElement Result<T>(T value, JsonTypeInfo<T> type) => RpcConnection.ToElement(value, type);

    private static JsonElement Done() => Result(new Empty(), ProtocolJson.Default.Empty);

    /// <summary>
    /// Vor dem Start mit einem Profil, das eine Quelle nennt: deren Stand darf nicht älter sein als der Takt
    /// aus Vertrag 0004, Regel 13. Ohne verbundene Oberfläche fragt der Dienst sonst nicht, und ein Start
    /// von der Befehlszeile scheiterte an „noch nicht gefragt“.
    /// </summary>
    private async Task FreshSourceAsync(string profileId, CancellationToken cancellationToken)
    {
        if (_profiles.SourceOf(profileId) is not null)
        {
            await _sources.ListAsync(cancellationToken).ConfigureAwait(false);
        }
    }

    private static NamedPipeServerStream CreateListener(string pipeName, bool first) =>
        LocalPipe.Create(pipeName, NamedPipeServerStream.MaxAllowedServerInstances, first);

    private async Task TickAsync(CancellationToken cancellationToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(1));
        try
        {
            while (await timer.WaitForNextTickAsync(cancellationToken).ConfigureAwait(false))
            {
                _sessions.Tick();
                var connected = _clients.Keys.Any(c => c.Greeted);
                _ = _projects.Tick(connected);
                _ = _sources.Tick(connected);
                _ = _usage.Tick(_sessions.List(includeEnded: false));
            }
        }
        catch (OperationCanceledException)
        {
            // Regulärer Halt.
        }
    }

    /// <param name="pipe">Die Instanz der Pipe, an der der Client hängt.</param>
    /// <param name="keep">
    /// Bis diese Aufgabe endet, bleibt die Instanz offen, auch wenn der Client gegangen ist: sie hält dann den
    /// Namen der Pipe für den Dienst. Im gewöhnlichen Fall ist sie schon zu Ende.
    /// </param>
    /// <param name="cancellationToken">Endet der Dienst, endet auch das Warten auf <paramref name="keep"/>.</param>
    private async Task ServeAsync(NamedPipeServerStream pipe, Task keep, CancellationToken cancellationToken)
    {
        var client = new Client();
        client.Connection = new RpcConnection(pipe, (method, parameters, ct) => AnswerAsync(client, method, parameters, ct));
        _clients[client] = 0;
        var outbound = client.PumpAsync(cancellationToken);
        try
        {
            await client.Connection.RunAsync(cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _clients.TryRemove(client, out _);
            _sessions.DetachAll(client);
            client.Outbound.Writer.TryComplete();
            await outbound.ConfigureAwait(false);
            try
            {
                await keep.WaitAsync(cancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                // Der Dienst endet.
            }

            await client.DisposeAsync().ConfigureAwait(false);
        }
    }

    private void Broadcast(string method, JsonElement payload)
    {
        foreach (var client in _clients.Keys)
        {
            if (client.Greeted)
            {
                client.Outbound.Writer.TryWrite((method, payload));
            }
        }
    }

    /// <summary>
    /// Jeder Aufruf bekommt eine Antwort. Scheitert er an etwas, das kein Fehler des Protokolls ist – etwa an
    /// der Ablage –, wartete der Aufrufer sonst, bis seine Verbindung endet. Die Meldung des Fehlers geht
    /// weder an ihn noch ins Protokoll des Dienstes, nur seine Art: sie kann nennen, was dort nicht hingehört.
    /// </summary>
    private async Task<JsonElement> AnswerAsync(Client client, string method, JsonElement? parameters, CancellationToken cancellationToken)
    {
        try
        {
            return await HandleAsync(client, method, parameters, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception e) when (e is not (RpcException or OperationCanceledException))
        {
            _log.Write($"Aufruf {method} gescheitert: {e.GetType().Name}.");
            throw new RpcException(
                ErrorCodes.InternalError,
                $"Der Dienst konnte {method} nicht ausführen (innerer Fehler: {e.GetType().Name}). Sieh den Stand noch einmal an.");
        }
    }

    private async Task<JsonElement> HandleAsync(Client client, string method, JsonElement? parameters, CancellationToken cancellationToken)
    {
        if (method == Methods.HubHello)
        {
            return Hello(client, RpcConnection.ReadParams(parameters, ProtocolJson.Default.HelloParams));
        }

        if (!client.Greeted)
        {
            throw new RpcException(ErrorCodes.InvalidRequest, "Die erste Nachricht einer Verbindung ist hub.hello.");
        }

        switch (method)
        {
            case Methods.HubShutdown:
                {
                    var running = _sessions.List(includeEnded: false).Count;
                    _log.Write($"Ende verlangt (hub.shutdown), {running} Sitzung(en) laufen.");

                    // Erst die Antwort, dann das Ende: der Aufrufer soll erfahren, was mit ihm endet.
                    _ = Task.Run(
                        async () =>
                        {
                            await Task.Delay(200, CancellationToken.None).ConfigureAwait(false);
                            try
                            {
                                await _shutdown.CancelAsync().ConfigureAwait(false);
                            }
                            catch (ObjectDisposedException)
                            {
                                // Der Dienst ist schon auf anderem Weg beendet worden.
                            }
                        },
                        CancellationToken.None);
                    return Result(new ShutdownResult(running), ProtocolJson.Default.ShutdownResult);
                }

            case Methods.HarnessList:
                return Result(_harnesses.List(), ProtocolJson.Default.IReadOnlyListHarness);

            case Methods.HarnessDescribe:
                {
                    var describe = RpcConnection.ReadParams(parameters, ProtocolJson.Default.HarnessDescribeParams);
                    Require(describe.Description, "description");

                    // Nach dem Aufnehmen liest der Dienst die CLIs neu; das fragt jede nach ihrer Fassung.
                    return Result(
                        await Task.Run(() => _harnesses.Describe(describe.Description), CancellationToken.None).ConfigureAwait(false),
                        ProtocolJson.Default.Harness);
                }

            case Methods.HarnessForget:
                {
                    var forget = RpcConnection.ReadParams(parameters, ProtocolJson.Default.HarnessIdParams);
                    Require(forget.HarnessId, "harnessId");
                    await Task.Run(() => _harnesses.Forget(forget.HarnessId), CancellationToken.None).ConfigureAwait(false);
                    return Done();
                }

            case Methods.HarnessSetEnabled:
                {
                    var toggle = RpcConnection.ReadParams(parameters, ProtocolJson.Default.HarnessSetEnabledParams);
                    Require(toggle.HarnessId, "harnessId");

                    // Nach dem Anschalten liest der Dienst die CLIs neu; das fragt jede nach ihrer Fassung.
                    return Result(
                        await Task.Run(() => _harnesses.SetEnabled(toggle.HarnessId, toggle.Enabled), CancellationToken.None)
                            .ConfigureAwait(false),
                        ProtocolJson.Default.Harness);
                }

            case Methods.HarnessSetWay:
                {
                    var named = RpcConnection.ReadParams(parameters, ProtocolJson.Default.HarnessSetWayParams);
                    Require(named.HarnessId, "harnessId");
                    return Result(
                        await Task.Run(() => _maintenance.SetWay(named.HarnessId, named.Way), CancellationToken.None)
                            .ConfigureAwait(false),
                        ProtocolJson.Default.Harness);
                }

            case Methods.HarnessCheck:
                {
                    var check = RpcConnection.ReadParams(parameters, ProtocolJson.Default.HarnessIdParams);
                    Require(check.HarnessId, "harnessId");

                    // Die Auskunft des Paketverwalters darf bis zu 20 Sekunden dauern (Vertrag 0008, Regel 17).
                    return Result(
                        await Task.Run(() => _maintenance.Check(check.HarnessId), CancellationToken.None).ConfigureAwait(false),
                        ProtocolJson.Default.Harness);
                }

            case Methods.HarnessPlan:
                {
                    var plan = RpcConnection.ReadParams(parameters, ProtocolJson.Default.HarnessPlanParams);
                    Require(plan.HarnessId, "harnessId");
                    return Result(
                        await Task.Run(() => _maintenance.Plan(plan), CancellationToken.None).ConfigureAwait(false),
                        ProtocolJson.Default.MaintenancePlan);
                }

            case Methods.HarnessRun:
                {
                    var run = RpcConnection.ReadParams(parameters, ProtocolJson.Default.HarnessRunParams);
                    Require(run.HarnessId, "harnessId");
                    Require(run.Way, "way");
                    if (run.Command is not { Count: > 0 })
                    {
                        // Ohne die gezeigte Befehlszeile gibt es keine Freigabe (Regel 8).
                        throw new RpcException(ErrorCodes.InvalidParams, "Parameter fehlt: command");
                    }

                    return Result(
                        await Task.Run(() => _maintenance.Run(run), CancellationToken.None).ConfigureAwait(false),
                        ProtocolJson.Default.Session);
                }

            case Methods.ProfileList:
                // Ob ein Profil startbar ist, hängt am Stand seiner Quelle; der soll nicht veraltet sein.
                await _sources.ListAsync(cancellationToken).ConfigureAwait(false);
                return Result(_sessions.ListProfiles(), ProtocolJson.Default.IReadOnlyListProfile);

            case Methods.ProfileCreate:
                {
                    var create = RpcConnection.ReadParams(parameters, ProtocolJson.Default.ProfileCreateParams);
                    await _sources.ListAsync(cancellationToken).ConfigureAwait(false);
                    return Result(_profiles.Create(create), ProtocolJson.Default.Profile);
                }

            case Methods.ProfileUpdate:
                {
                    var update = RpcConnection.ReadParams(parameters, ProtocolJson.Default.ProfileUpdateParams);
                    Require(update.ProfileId, "profileId");
                    await _sources.ListAsync(cancellationToken).ConfigureAwait(false);
                    return Result(_profiles.Update(update), ProtocolJson.Default.Profile);
                }

            case Methods.ProfileRemove:
                {
                    var remove = RpcConnection.ReadParams(parameters, ProtocolJson.Default.ProfileIdParams);
                    Require(remove.ProfileId, "profileId");
                    _profiles.Remove(remove.ProfileId);
                    return Done();
                }

            case Methods.SessionList:
                {
                    var includeEnded = parameters is { ValueKind: JsonValueKind.Object }
                        && RpcConnection.ReadParams(parameters, ProtocolJson.Default.SessionListParams).IncludeEnded == true;
                    return Result(_sessions.List(includeEnded), ProtocolJson.Default.IReadOnlyListSession);
                }

            case Methods.SessionGet:
                return SessionResult(_sessions.Get(SessionId(parameters)));

            case Methods.SessionCreate:
                {
                    var create = RpcConnection.ReadParams(parameters, ProtocolJson.Default.SessionCreateParams);
                    Require(create.ProfileId, "profileId");

                    // Den Ordner bestimmt sonst das Projekt oder der Worktree (Vertrag 0004).
                    if (string.IsNullOrWhiteSpace(create.ProjectId))
                    {
                        Require(create.Cwd, "cwd");
                    }

                    await FreshSourceAsync(create.ProfileId, cancellationToken).ConfigureAwait(false);
                    return SessionResult(_sessions.Create(create));
                }

            case Methods.ProjectList:
                return Result(_projects.List(), ProtocolJson.Default.IReadOnlyListProject);

            case Methods.ProjectAdd:
                {
                    var add = RpcConnection.ReadParams(parameters, ProtocolJson.Default.ProjectAddParams);
                    Require(add.Path, "path");
                    return Result(_projects.Add(add), ProtocolJson.Default.Project);
                }

            case Methods.ProjectUpdate:
                {
                    var update = RpcConnection.ReadParams(parameters, ProtocolJson.Default.ProjectUpdateParams);
                    Require(update.ProjectId, "projectId");
                    return Result(_projects.Update(update), ProtocolJson.Default.Project);
                }

            case Methods.ProjectRemove:
                {
                    var projectId = ProjectId(parameters);
                    _projects.Remove(projectId);
                    _sessions.ClearProject(projectId);
                    return Done();
                }

            case Methods.WorktreeList:
                return Result(_projects.Worktrees(ProjectId(parameters)), ProtocolJson.Default.IReadOnlyListWorktree);

            case Methods.WorktreeCreate:
                {
                    var create = RpcConnection.ReadParams(parameters, ProtocolJson.Default.WorktreeCreateParams);
                    Require(create.ProjectId, "projectId");
                    return Result(_projects.CreateWorktree(create), ProtocolJson.Default.Worktree);
                }

            case Methods.WorktreeRemove:
                {
                    var remove = RpcConnection.ReadParams(parameters, ProtocolJson.Default.WorktreeRemoveParams);
                    Require(remove.ProjectId, "projectId");
                    Require(remove.Path, "path");
                    _projects.RemoveWorktree(remove);
                    return Done();
                }

            case Methods.SourceList:
                return Result(
                    await _sources.ListAsync(cancellationToken).ConfigureAwait(false),
                    ProtocolJson.Default.IReadOnlyListModelSource);

            case Methods.SourceAdd:
                {
                    var add = RpcConnection.ReadParams(parameters, ProtocolJson.Default.SourceAddParams);
                    Require(add.Kind, "kind");
                    Require(add.Name, "name");
                    Require(add.Endpoint, "endpoint");
                    return Result(_sources.Add(add), ProtocolJson.Default.ModelSource);
                }

            case Methods.SourceUpdate:
                {
                    var update = RpcConnection.ReadParams(parameters, ProtocolJson.Default.SourceUpdateParams);
                    Require(update.SourceId, "sourceId");
                    return Result(_sources.Update(update), ProtocolJson.Default.ModelSource);
                }

            case Methods.SourceRemove:
                _sources.Remove(SourceId(parameters));
                return Done();

            case Methods.SourceRefresh:
                {
                    // Ohne Parameter: alle Quellen.
                    var sourceId = parameters is null
                        ? null
                        : RpcConnection.ReadParams(parameters, ProtocolJson.Default.SourceRefreshParams).SourceId;
                    return Result(
                        await _sources.RefreshAsync(sourceId, cancellationToken).ConfigureAwait(false),
                        ProtocolJson.Default.IReadOnlyListModelSource);
                }

            case Methods.SourceStart:
                return Result(
                    await _sources.StartAsync(SourceId(parameters), cancellationToken).ConfigureAwait(false),
                    ProtocolJson.Default.ModelSource);

            case Methods.SourceStop:
                return Result(_sources.Stop(SourceId(parameters)), ProtocolJson.Default.ModelSource);

            // Vertrag 0009. Schlüssel und Passwort liest der Dienst hier von Hand aus den Parametern
            // (SecretText) und schreibt sie in kein Protokoll.
            case Methods.SourceSetKey:
                {
                    var sourceId = SecretText(parameters, "sourceId");
                    Require(sourceId, "sourceId");
                    return Result(_secrets.SetKey(sourceId, SecretText(parameters, "key")), ProtocolJson.Default.ModelSource);
                }

            case Methods.SourceClearKey:
                return Result(_secrets.ClearKey(SourceId(parameters)), ProtocolJson.Default.ModelSource);

            case Methods.SecretsStatus:
                return Result(_secrets.Status(), ProtocolJson.Default.SecretStoreStatus);

            case Methods.SecretsSetPassword:
                return Result(
                    _secrets.SetPassword(SecretText(parameters, "password"), OptionalSecretText(parameters, "current")),
                    ProtocolJson.Default.SecretStoreStatus);

            case Methods.SecretsUnlock:
                return Result(_secrets.Unlock(SecretText(parameters, "password")), ProtocolJson.Default.SecretStoreStatus);

            case Methods.SecretsLock:
                return Result(_secrets.Lock(), ProtocolJson.Default.SecretStoreStatus);

            case Methods.SecretsReset:
                {
                    var confirm = parameters is { ValueKind: JsonValueKind.Object } reset
                        && reset.TryGetProperty("confirm", out var flag)
                        && flag.ValueKind == JsonValueKind.True;
                    return Result(_secrets.Reset(confirm), ProtocolJson.Default.SecretStoreStatus);
                }

            case Methods.UsageList:
                // Auch der erste Aufruf nach dem Start sieht, was in den Dateien der CLIs steht.
                await _usage.StartAsync().WaitAsync(cancellationToken).ConfigureAwait(false);
                return Result(_usage.List(), ProtocolJson.Default.IReadOnlyListUsageReport);

            case Methods.UsageRefresh:
                {
                    // Ohne Parameter: alle CLIs.
                    var harnessId = parameters is null
                        ? null
                        : RpcConnection.ReadParams(parameters, ProtocolJson.Default.UsageRefreshParams).HarnessId;
                    return Result(
                        await _usage.RefreshAsync(harnessId, cancellationToken).ConfigureAwait(false),
                        ProtocolJson.Default.IReadOnlyListUsageReport);
                }

            // Der Abgleich liest und schreibt Dateien; das hält den Steuerkanal nicht auf.
            case Methods.SkillsStatus:
                return Result(
                    await Task.Run(_skills.Status, cancellationToken).ConfigureAwait(false), ProtocolJson.Default.SkillReport);

            case Methods.SkillsApply:
                {
                    var apply = RpcConnection.ReadParams(parameters, ProtocolJson.Default.SkillsApplyParams);
                    Require(apply.PlanId, "planId");

                    // Ohne das Abbruchzeichen: ein begonnenes Schreiben läuft zu Ende, auch wenn der Client geht.
                    return Result(
                        await Task.Run(() => _skills.Apply(apply.PlanId, apply.Only, apply.Force), CancellationToken.None)
                            .ConfigureAwait(false),
                        ProtocolJson.Default.SkillReport);
                }

            case Methods.SkillsExclude:
                {
                    var exclude = RpcConnection.ReadParams(parameters, ProtocolJson.Default.SkillsExcludeParams);
                    Require(exclude.Name, "name");
                    return Result(
                        await Task.Run(() => _skills.Exclude(exclude.Name, exclude.Excluded), cancellationToken).ConfigureAwait(false),
                        ProtocolJson.Default.SkillReport);
                }

            case Methods.McpGet:
                return Result(_mcp.Get(), ProtocolJson.Default.McpReport);

            // Die Befehle der CLIs dürfen bis zu ihrer Frist brauchen; das hält den Steuerkanal nicht auf.
            case Methods.McpCheck:
                {
                    // Ohne Parameter: alle CLIs.
                    var harnessId = parameters is null
                        ? null
                        : RpcConnection.ReadParams(parameters, ProtocolJson.Default.McpCheckParams).HarnessId;
                    return Result(
                        await Task.Run(() => _mcp.Check(harnessId), cancellationToken).ConfigureAwait(false),
                        ProtocolJson.Default.McpReport);
                }

            case Methods.McpSet:
                {
                    var target = RpcConnection.ReadParams(parameters, ProtocolJson.Default.McpTarget);
                    Require(target.Name, "name");
                    Require(target.Url, "url");
                    return Result(_mcp.Set(target), ProtocolJson.Default.McpReport);
                }

            case Methods.McpApply:
                {
                    var apply = RpcConnection.ReadParams(parameters, ProtocolJson.Default.McpApplyParams);
                    Require(apply.HarnessId, "harnessId");

                    // Ohne das Abbruchzeichen: ein begonnener Befehl läuft zu Ende, auch wenn der Client geht.
                    return Result(
                        await Task.Run(() => _mcp.Apply(apply.HarnessId, apply.Replace == true, apply.Command), CancellationToken.None)
                            .ConfigureAwait(false),
                        ProtocolJson.Default.McpReport);
                }

            case Methods.McpRemove:
                {
                    var remove = RpcConnection.ReadParams(parameters, ProtocolJson.Default.McpRemoveParams);
                    Require(remove.HarnessId, "harnessId");
                    return Result(
                        await Task.Run(() => _mcp.Remove(remove.HarnessId, remove.Name, remove.Url), CancellationToken.None)
                            .ConfigureAwait(false),
                        ProtocolJson.Default.McpReport);
                }

            case Methods.SessionAttach:
                {
                    var attach = RpcConnection.ReadParams(parameters, ProtocolJson.Default.SessionAttachParams);
                    Require(attach.SessionId, "sessionId");
                    return Result(_sessions.Attach(attach, client), ProtocolJson.Default.SessionAttachResult);
                }

            case Methods.SessionDetach:
                _sessions.Detach(SessionId(parameters), client);
                return Done();

            case Methods.SessionResize:
                {
                    var resize = RpcConnection.ReadParams(parameters, ProtocolJson.Default.SessionResizeParams);
                    Require(resize.SessionId, "sessionId");
                    _sessions.Resize(resize);
                    return Done();
                }

            case Methods.SessionSendText:
                {
                    var send = RpcConnection.ReadParams(parameters, ProtocolJson.Default.SessionSendTextParams);
                    Require(send.SessionId, "sessionId");
                    if (send.Text is null)
                    {
                        throw new RpcException(ErrorCodes.InvalidParams, "Parameter fehlt: text");
                    }

                    await _sessions.SendTextAsync(send).ConfigureAwait(false);
                    return Done();
                }

            case Methods.SessionMarkSeen:
                return SessionResult(_sessions.MarkSeen(SessionId(parameters)));

            case Methods.SessionStop:
                {
                    var stop = RpcConnection.ReadParams(parameters, ProtocolJson.Default.SessionStopParams);
                    Require(stop.SessionId, "sessionId");
                    return SessionResult(await _sessions.StopAsync(stop).ConfigureAwait(false));
                }

            case Methods.SessionResume:
                {
                    var resume = RpcConnection.ReadParams(parameters, ProtocolJson.Default.SessionResumeParams);
                    Require(resume.SessionId, "sessionId");
                    await FreshSourceAsync(_sessions.Get(resume.SessionId).ProfileId, cancellationToken).ConfigureAwait(false);
                    return SessionResult(_sessions.Resume(resume));
                }

            case Methods.SessionRemove:
                _sessions.Remove(SessionId(parameters));
                return Done();

            case Methods.SessionClearGate:
                {
                    var clear = RpcConnection.ReadParams(parameters, ProtocolJson.Default.SessionClearGateParams);
                    Require(clear.SessionId, "sessionId");
                    Require(clear.Gate, "gate");
                    return SessionResult(_sessions.ClearGate(clear.SessionId, clear.Gate));
                }

            case Methods.SignalReport:
                {
                    var signal = RpcConnection.ReadParams(parameters, ProtocolJson.Default.SignalReportParams);
                    Require(signal.SessionId, "sessionId");
                    Require(signal.Token, "token");
                    Require(signal.Event, "event");
                    _sessions.ReportSignal(signal);
                    return Done();
                }

            default:
                throw new RpcException(ErrorCodes.MethodNotFound, $"Unbekannte Methode: {method}");
        }
    }

    private JsonElement Hello(Client client, HelloParams hello)
    {
        if (hello.Protocol != ProtocolVersion.Current)
        {
            // Nach der Antwort schließt der Dienst die Verbindung (Vertrag 0002).
            client.CloseSoon();
            throw new RpcException(
                ErrorCodes.ProtocolMismatch,
                $"Protokollfassung passt nicht: Client {hello.Protocol}, Dienst {ProtocolVersion.Current}.",
                Result(new MismatchData(hello.Protocol, ProtocolVersion.Current), ProtocolJson.Default.MismatchData));
        }

        client.Greeted = true;
        return Result(
            new HelloResult(_version, ProtocolVersion.Current, Environment.ProcessId, _startedAt),
            ProtocolJson.Default.HelloResult);
    }

    private static JsonElement SessionResult(Session session) => Result(session, ProtocolJson.Default.Session);

    private static string SessionId(JsonElement? parameters)
    {
        var id = RpcConnection.ReadParams(parameters, ProtocolJson.Default.SessionIdParams).SessionId;
        Require(id, "sessionId");
        return id;
    }

    private static string ProjectId(JsonElement? parameters)
    {
        var id = RpcConnection.ReadParams(parameters, ProtocolJson.Default.ProjectIdParams).ProjectId;
        Require(id, "projectId");
        return id;
    }

    private static string SourceId(JsonElement? parameters)
    {
        var id = RpcConnection.ReadParams(parameters, ProtocolJson.Default.SourceIdParams).SourceId;
        Require(id, "sourceId");
        return id;
    }

    /// <summary>
    /// Ein Text mit einem Geheimnis aus den Parametern (Vertrag 0009). Von Hand gelesen statt über den
    /// Deserialisierer: so kann keine Fehlermeldung etwas vom Inhalt tragen.
    /// </summary>
    private static string SecretText(JsonElement? parameters, string name) =>
        OptionalSecretText(parameters, name) ?? throw new RpcException(ErrorCodes.InvalidParams, $"Parameter fehlt: {name}");

    private static string? OptionalSecretText(JsonElement? parameters, string name) =>
        parameters is { ValueKind: JsonValueKind.Object } element
        && element.TryGetProperty(name, out var value)
        && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;

    private static void Require(string? value, string name)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            throw new RpcException(ErrorCodes.InvalidParams, $"Parameter fehlt: {name}");
        }
    }

    /// <summary>Eine Verbindung mit ihrer Warteschlange für Mitteilungen; die Reihenfolge bleibt erhalten.</summary>
    private sealed class Client : IAsyncDisposable
    {
        public RpcConnection Connection { get; set; } = null!;

        public Channel<(string Method, JsonElement Payload)> Outbound { get; } =
            Channel.CreateUnbounded<(string, JsonElement)>(new UnboundedChannelOptions { SingleReader = true });

        public volatile bool Greeted;

        public async Task PumpAsync(CancellationToken cancellationToken)
        {
            try
            {
                await foreach (var (method, payload) in Outbound.Reader.ReadAllAsync(cancellationToken).ConfigureAwait(false))
                {
                    await Connection.NotifyAsync(method, payload, ProtocolJson.Default.JsonElement, cancellationToken)
                        .ConfigureAwait(false);
                }
            }
            catch (Exception e) when (e is IOException or OperationCanceledException or ObjectDisposedException)
            {
                // Der Client ist weg; seine Mitteilungen verfallen.
            }
        }

        /// <summary>Schließt die Verbindung kurz nach der laufenden Antwort.</summary>
        public void CloseSoon() => _ = Task.Run(async () =>
        {
            await Task.Delay(200).ConfigureAwait(false);
            await DisposeAsync().ConfigureAwait(false);
        });

        public ValueTask DisposeAsync() => Connection.DisposeAsync();
    }
}
