using System.Text.Json;
using TirNaNog.Adapters;
using TirNaNog.Core;
using TirNaNog.Dienst;
using TirNaNog.Protocol;

namespace TirNaNog.Tests.Support;

/// <summary>
/// Ein ganzer Dienst für einen Test: eigener Datenordner, eigene Pipe, Pseudo-Terminals und Rechner
/// sind Attrappen. Gesprochen wird über die echte Pipe mit dem echten Client.
/// </summary>
public sealed class HubFixture : IAsyncDisposable
{
    public static readonly TimeSpan Limit = TimeSpan.FromSeconds(10);

    private readonly CancellationTokenSource _stop = new();
    private readonly List<HubClient> _clients = [];
    private Task _running = Task.CompletedTask;

    /// <param name="signals">Der Signal-Adapter, falls der Test ihn vor dem Start des Dienstes einrichten muss.</param>
    /// <param name="feeds">Der Ereignisstrom; ohne ihn hört der Dienst keinem zu.</param>
    /// <param name="recordSignals">Signale aufzeichnen, als wäre TIRNANOG_RECORD_SIGNALS gesetzt.</param>
    /// <param name="probe">Was die Quellen antworten; ein zweiter Dienst im selben Test teilt sie mit dem ersten.</param>
    /// <param name="processes">Die Prozesse der Quellen; sie überleben den Dienst wie die wirklichen (E3 a).</param>
    /// <param name="start">
    /// Ohne das belegt der Dienst nur seine Pipe und nimmt noch nichts an, bis der Test <see cref="Start"/> ruft.
    /// </param>
    /// <param name="git">Ein eigener Zugriff auf git, etwa auf ein Skript an seiner Stelle; sonst das echte git.</param>
    public HubFixture(
        string? dataDir = null,
        FakeHost? host = null,
        string? pipeName = null,
        SignalAdapter? signals = null,
        FakeFeedTransport? feeds = null,
        bool recordSignals = false,
        FakeSourceProbe? probe = null,
        FakeSourceProcesses? processes = null,
        bool start = true,
        Git? git = null)
    {
        OwnsDataDir = dataDir is null;
        DataDir = dataDir ?? Directory.CreateTempSubdirectory("tirnanog-test-").FullName;
        Options = Relocated(DataDir, pipeName ?? NewPipeName(), recordSignals);
        Host = host ?? new FakeHost().Install("claude", "2.1.340 (Claude Code)").Install("powershell", "5.1");
        Signals = signals ?? new SignalAdapter();
        Probe = probe ?? new FakeSourceProbe();
        Processes = processes ?? new FakeSourceProcesses(Time);
        IReadOnlyList<IHarnessAdapter> adapters = [.. AdapterCatalog.Create(Host), Signals];
        Hub = Hub.Open(Options, Ptys, adapters, Time, "0.1.0-test", feeds, new SourceServices(Probe, Processes, Host), git);
        if (start)
        {
            Start();
        }
    }

    /// <summary>Endet, sobald der Dienst nicht mehr läuft, etwa nach hub.shutdown.</summary>
    public Task Stopped => _running;

    /// <summary>Lässt den Dienst Verbindungen annehmen; nur nötig, wenn der Test ohne Start gebaut hat.</summary>
    public void Start() => _running = Task.Run(() => Hub.RunAsync(_stop.Token));

    /// <summary>
    /// Die Optionen eines Dienstes im Test: nichts aus der Umgebung des Rechners, auf dem die Tests laufen.
    /// Benutzerordner, Skills, Katalog und das Programm für die Hooks liegen im Datenordner des Tests, und
    /// aufgezeichnet wird nur, wenn der Test es sagt. Wer einen Dienst im Test öffnet, nimmt diese Optionen;
    /// die Vorgaben von <see cref="HubOptions"/> zeigen auf den wirklichen Rechner.
    /// </summary>
    public static HubOptions Relocated(string dataDir, string pipeName, bool recordSignals = false) =>
        new(dataDir, pipeName)
        {
            SignalProgram = Path.Combine(dataDir, "bin", "tirnanog.exe"),
            HomeDir = Path.Combine(dataDir, "home"),
            SkillSource = Path.Combine(dataDir, "home", ".claude", "skills"),
            SkillTarget = Path.Combine(dataDir, "home", ".agents", "skills"),
            CliCatalog = Path.Combine(dataDir, "clis"),
            RecordSignals = recordSignals,
        };

    /// <summary>Ein Pipe-Name, den es nur in diesem Test gibt.</summary>
    public static string NewPipeName() => "tirnanog-test-" + Guid.NewGuid().ToString("N");

    public string DataDir { get; }

    public bool OwnsDataDir { get; }

    public HubOptions Options { get; }

    public FakeHost Host { get; }

    public FakePtyFactory Ptys { get; } = new();

    public ManualTime Time { get; } = new();

    public SignalAdapter Signals { get; }

    public FakeSourceProbe Probe { get; }

    public FakeSourceProcesses Processes { get; }

    public Hub Hub { get; }

    /// <summary>Alle Mitteilungen, die der zuerst verbundene Client bekommen hat.</summary>
    public NotificationLog Notifications { get; } = new();

    /// <summary>Ein angemeldeter Client; der erste schreibt seine Mitteilungen in <see cref="Notifications"/>.</summary>
    public async Task<HubClient> ConnectAsync(NotificationLog? log = null)
    {
        var target = log ?? Notifications;
        var client = await HubClient.ConnectAsync(
            Options.PipeName, "test", Limit, target.Add, TestContext.Current.CancellationToken);
        _clients.Add(client);
        return client;
    }

    /// <summary>Eine Sitzung mit dem Signal-Adapter in einem Ordner, den es gibt.</summary>
    public Task<Session> CreateAsync(HubClient client, string profileId = "signal-abo") =>
        client.CreateSessionAsync(
            new SessionCreateParams(profileId, DataDir, 80, 24), TestContext.Current.CancellationToken);

    public async ValueTask DisposeAsync()
    {
        foreach (var client in _clients)
        {
            await client.DisposeAsync();
        }

        await _stop.CancelAsync();
        try
        {
            await _running.WaitAsync(Limit);
        }
        catch (HubAcceptFailedException)
        {
            // Der Test hat den Dienst so enden lassen und sieht es an Stopped; aufgeräumt wird trotzdem.
        }

        await Hub.DisposeAsync();
        _stop.Dispose();
        if (OwnsDataDir)
        {
            try
            {
                Directory.Delete(DataDir, recursive: true);
            }
            catch (IOException)
            {
                // SQLite gibt die Datei unter Windows manchmal erst nach dem Test frei; der Ordner ist ein Wegwerfordner.
            }
        }
    }
}

/// <summary>Sammelt Mitteilungen und lässt Tests auf eine bestimmte warten.</summary>
public sealed class NotificationLog
{
    private readonly Lock _lock = new();
    private readonly List<(string Method, JsonElement? Params)> _items = [];

    public void Add(string method, JsonElement? parameters)
    {
        lock (_lock)
        {
            _items.Add((method, parameters));
        }
    }

    public IReadOnlyList<(string Method, JsonElement? Params)> All
    {
        get
        {
            lock (_lock)
            {
                return [.. _items];
            }
        }
    }

    /// <summary>Wartet, bis eine session.changed-Mitteilung die Bedingung erfüllt, und liefert sie.</summary>
    public async Task<Session> WaitForSessionAsync(Func<Session, bool> predicate)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        timeout.CancelAfter(HubFixture.Limit);
        while (true)
        {
            foreach (var (method, parameters) in All)
            {
                if (method == Methods.SessionChanged
                    && parameters?.Deserialize(ProtocolJson.Default.Session) is { } session
                    && predicate(session))
                {
                    return session;
                }
            }

            await Task.Delay(15, timeout.Token);
        }
    }

    /// <summary>Wartet, bis eine source.changed-Mitteilung die Bedingung erfüllt, und liefert sie.</summary>
    public async Task<ModelSource> WaitForSourceAsync(Func<ModelSource, bool> predicate)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        timeout.CancelAfter(HubFixture.Limit);
        while (true)
        {
            foreach (var (method, parameters) in All)
            {
                if (method == Methods.SourceChanged
                    && parameters?.Deserialize(ProtocolJson.Default.ModelSource) is { } source
                    && predicate(source))
                {
                    return source;
                }
            }

            await Task.Delay(15, timeout.Token);
        }
    }

    /// <summary>
    /// Wartet, bis so viele Mitteilungen mit diesem Namen da sind, und liefert alle. Mitteilungen und
    /// Antworten gehen im Dienst getrennte Wege: eine Antwort kann vor der Mitteilung ankommen, die ihr
    /// Aufruf ausgelöst hat.
    /// </summary>
    public async Task<IReadOnlyList<JsonElement>> WaitForCountAsync(string method, int count)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        timeout.CancelAfter(HubFixture.Limit);
        while (true)
        {
            var found = All.Where(n => n.Method == method && n.Params is not null).Select(n => n.Params!.Value).ToList();
            if (found.Count >= count)
            {
                return found;
            }

            await Task.Delay(15, timeout.Token);
        }
    }

    /// <summary>Wartet auf die erste Mitteilung mit diesem Namen.</summary>
    public async Task<JsonElement> WaitForAsync(string method)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        timeout.CancelAfter(HubFixture.Limit);
        while (true)
        {
            foreach (var (name, parameters) in All)
            {
                if (name == method && parameters is { } found)
                {
                    return found;
                }
            }

            await Task.Delay(15, timeout.Token);
        }
    }
}
