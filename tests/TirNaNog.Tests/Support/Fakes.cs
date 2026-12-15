using System.IO.Pipelines;
using System.Text;
using System.Text.Json;
using TirNaNog.Adapters;
using TirNaNog.Core;
using TirNaNog.Pty;

namespace TirNaNog.Tests.Support;

/// <summary>Eine Uhr, die nur läuft, wenn der Test sie stellt.</summary>
public sealed class ManualTime : TimeProvider
{
    private DateTimeOffset _now = new(2026, 12, 9, 10, 0, 0, TimeSpan.Zero);

    public override DateTimeOffset GetUtcNow() => _now;

    public void Advance(TimeSpan by) => _now += by;
}

/// <summary>Ein Pseudo-Terminal ohne Prozess: der Test schreibt die Ausgabe und liest die Eingabe.</summary>
public sealed class FakePty : IPty
{
    private readonly Pipe _output = new();
    private readonly CapturingStream _input = new();
    private readonly TaskCompletionSource<int> _exited = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public FakePty(PtyStart start)
    {
        Start = start;
        Output = _output.Reader.AsStream();
        Size = (start.Cols, start.Rows);
    }

    public PtyStart Start { get; }

    public int ProcessId => 4711;

    public Stream Output { get; }

    public Stream Input => _input;

    public Task<int> Exited => _exited.Task;

    public (int Cols, int Rows) Size { get; private set; }

    public bool Killed { get; private set; }

    /// <summary>Alles, was bisher in das Terminal getippt wurde.</summary>
    public string Typed => _input.Text;

    /// <summary>Jeder einzelne Schreibvorgang in das Terminal, mit der Zeit seit dem Start des Terminals.</summary>
    public IReadOnlyList<(string Text, TimeSpan At)> Writes => _input.Writes;

    public void Resize(int cols, int rows) => Size = (cols, rows);

    public void Kill()
    {
        Killed = true;
        Exit(1);
    }

    /// <summary>Das Programm schreibt etwas auf das Terminal.</summary>
    public async Task WriteAsync(string text)
    {
        await _output.Writer.WriteAsync(Encoding.UTF8.GetBytes(text));
        await _output.Writer.FlushAsync();
    }

    /// <summary>Das Programm beendet sich.</summary>
    public void Exit(int code)
    {
        if (_exited.TrySetResult(code))
        {
            _output.Writer.Complete();
        }
    }

    public ValueTask DisposeAsync()
    {
        Exit(1);
        return ValueTask.CompletedTask;
    }

    private sealed class CapturingStream : Stream
    {
        private readonly Lock _lock = new();
        private readonly MemoryStream _bytes = new();
        private readonly List<(string Text, TimeSpan At)> _writes = [];
        private readonly System.Diagnostics.Stopwatch _clock = System.Diagnostics.Stopwatch.StartNew();

        public IReadOnlyList<(string Text, TimeSpan At)> Writes
        {
            get
            {
                lock (_lock)
                {
                    return [.. _writes];
                }
            }
        }

        public string Text
        {
            get
            {
                lock (_lock)
                {
                    return Encoding.UTF8.GetString(_bytes.ToArray());
                }
            }
        }

        public override bool CanRead => false;

        public override bool CanSeek => false;

        public override bool CanWrite => true;

        public override long Length => throw new NotSupportedException();

        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        public override void Flush()
        {
        }

        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count)
        {
            lock (_lock)
            {
                _bytes.Write(buffer, offset, count);
                _writes.Add((Encoding.UTF8.GetString(buffer, offset, count), _clock.Elapsed));
            }
        }
    }
}

/// <summary>Startet <see cref="FakePty"/> und merkt sich jeden Start; kann einen Start scheitern lassen.</summary>
public sealed class FakePtyFactory : IPtyFactory
{
    private readonly Lock _lock = new();
    private readonly List<FakePty> _started = [];

    /// <summary>Ist das gesetzt, scheitert jeder Start mit dieser Meldung.</summary>
    public string? FailWith { get; set; }

    public IReadOnlyList<FakePty> Started
    {
        get
        {
            lock (_lock)
            {
                return [.. _started];
            }
        }
    }

    public FakePty Last => Started[^1];

    public IPty Start(PtyStart start)
    {
        if (FailWith is not null)
        {
            throw new PtyStartException(FailWith);
        }

        var pty = new FakePty(start);
        lock (_lock)
        {
            _started.Add(pty);
        }

        return pty;
    }
}

/// <summary>Ein Rechner, auf dem genau die genannten Programme installiert und Variablen gesetzt sind.</summary>
public sealed class FakeHost : IHost
{
    public Dictionary<string, string> Programs { get; } = new(StringComparer.OrdinalIgnoreCase);

    public Dictionary<string, string> Versions { get; } = new(StringComparer.OrdinalIgnoreCase);

    public Dictionary<string, string> Variables { get; } = new(StringComparer.OrdinalIgnoreCase);

    public List<(string Path, string Arguments)> Queries { get; } = [];

    public FakeHost Install(string program, string versionOutput)
    {
        var path = $@"C:\fake\{program}.exe";
        Programs[program] = path;
        Versions[path] = versionOutput;
        return this;
    }

    public string? Resolve(string program) => Programs.GetValueOrDefault(program);

    public string? Query(string path, IReadOnlyList<string> arguments, TimeSpan timeout) =>
        Run(path, arguments, timeout)?.Output;

    public CommandResult? Run(string path, IReadOnlyList<string> arguments, TimeSpan timeout)
    {
        lock (Queries)
        {
            Queries.Add((path, string.Join(' ', arguments)));
        }

        OnQuery?.Invoke(path, string.Join(' ', arguments));

        // Erst die Antwort auf genau diesen Aufruf, sonst die auf --version.
        var call = $"{path} {string.Join(' ', arguments)}";
        var output = Answers.TryGetValue(call, out var answer) ? answer : Versions.GetValueOrDefault(path);
        return output is null
            ? null
            : new CommandResult(Unfinished.Contains(call) ? null : output, ExitCodes.GetValueOrDefault(call));
    }

    /// <summary>
    /// Befehle, die enden, deren Ausgabe aber nicht zu Ende ist (ein Kind hält sie offen): es gibt den
    /// Exitcode ohne Ausgabe.
    /// </summary>
    public HashSet<string> Unfinished { get; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Womit ein Befehl endet, nach Pfad und Argumenten; ohne Angabe mit 0.</summary>
    public Dictionary<string, int> ExitCodes { get; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Gerufen bei jedem Befehl, bevor er antwortet: so kann ein Test nachstellen, dass ein Befehl den Rechner
    /// ändert (nach „mcp add" zeigt „mcp list" den Eintrag).
    /// </summary>
    public Action<string, string>? OnQuery { get; set; }

    /// <summary>Was ein Auskunftsbefehl ausgibt, nach Pfad und Argumenten; null: er antwortet nicht.</summary>
    public Dictionary<string, string?> Answers { get; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Legt fest, was das installierte Programm auf diese Argumente ausgibt.</summary>
    public FakeHost Answer(string program, string arguments, string? output)
    {
        Answers[$"{Programs[program]} {arguments}"] = output;
        return this;
    }

    public string? GetVariable(string name) => Variables.GetValueOrDefault(name);
}

/// <summary>
/// Der wirkliche Rechner hinter einem Zaun, für Tests mit echtem Pseudo-Terminal: gefunden werden nur die
/// genannten Programme, kein Auskunftsbefehl läuft, und keine Variable gilt als gesetzt. Der Dienst sieht so
/// weder die CLIs des Rechners, auf dem die Tests laufen, noch dessen Umgebung.
/// </summary>
public sealed class FencedHost(params string[] programs) : IHost
{
    public string? Resolve(string program) =>
        programs.Contains(program, StringComparer.OrdinalIgnoreCase)
            ? CommandLine.Resolve(
                program, Environment.GetEnvironmentVariable("PATH"), Environment.GetEnvironmentVariable("PATHEXT"))
            : null;

    public string? Query(string path, IReadOnlyList<string> arguments, TimeSpan timeout) => null;

    public CommandResult? Run(string path, IReadOnlyList<string> arguments, TimeSpan timeout) => null;

    public string? GetVariable(string name) => null;
}

/// <summary>
/// Ein Adapter mit Signalen für die Tests des Dienstes: der Ereignisname ist der Zustand ("working", "done"),
/// die Nutzlast darf ein "detail" und eine "session" tragen.
/// </summary>
public sealed class SignalAdapter : IHarnessAdapter
{
    public string Id => "signal";

    public string Name => "Signal-CLI";

    public HarnessCapabilities Capabilities { get; } = new(Signals: true, Resume: true, Usage: false);

    /// <summary>Die Deutung der Ausgabe; ohne Zutun des Tests hat der Adapter keine.</summary>
    public IOutputHeuristic? Heuristic { get; set; }

    /// <summary>Die Deutung der Shell: Ausgabe heißt Arbeit, zwei Sekunden Ruhe heißen bereit.</summary>
    public static IOutputHeuristic QuietHeuristic() =>
        new CliAdapter("generic", "PowerShell", "powershell", new FakeHost()).Heuristic!;

    /// <summary>Argumente für den nächsten Start; damit lässt sich ein Headless-Start vortäuschen.</summary>
    public IReadOnlyList<string> Arguments { get; set; } = [];

    /// <summary>Dateien, die der nächste Start vom Dienst ablegen lässt.</summary>
    public IReadOnlyList<LaunchFile> Files { get; set; } = [];

    /// <summary>Kennung, die der Adapter der CLI beim nächsten Start vorgibt.</summary>
    public string? PresetSession { get; set; }

    /// <summary>Baut den Leser für den Terminal-Strom; null: die CLI sendet dort nichts.</summary>
    public Func<IStreamSignals>? Stream { get; set; }

    public EventFeed? Feed { get; set; }

    /// <summary>Die Sprache, in der die Signal-CLI eine Quelle anspricht; ohne Zutun des Tests keine.</summary>
    public string? SourceApi { get; set; }

    /// <summary>false: die Signal-CLI hat keinen Schalter für ein Modell.</summary>
    public bool HasModelSwitch { get; set; } = true;

    public SourceBinding? Bind(SourceInfo source, string model) =>
        SourceApi is not null && source.Apis.Contains(SourceApi)
            ? new SourceBinding(
                ["--quelle", source.Address, "--modell", model],
                new Dictionary<string, string?> { ["SIGNAL_QUELLE"] = source.Kind },
                [])
            : null;

    public IReadOnlyList<string>? ModelArguments(string model) => HasModelSwitch ? ["--modell", model] : null;

    /// <summary>Woher die Signal-CLI ihren Verbrauch nennt; ohne Zutun des Tests nennt sie keinen.</summary>
    public UsageSource? Usage { get; set; }

    /// <summary>Woraus die Signal-CLI Skills liest; ohne Zutun des Tests kennt sie keine.</summary>
    public SkillReads Skills { get; set; }

    public McpBinding? Mcp { get; set; }

    /// <summary>Tasten, die die Signal-CLI vor dem Enter braucht; ohne Zutun des Tests keine.</summary>
    public string? BeforeSubmit { get; set; }

    /// <summary>Was die Signal-CLI zur Verwaltung nennt; ohne Zutun des Tests nichts.</summary>
    public HarnessUpkeep Upkeep { get; set; } = HarnessUpkeep.None("signal");

    /// <summary>Die Anfrage des letzten Starts, wie der Dienst sie gestellt hat.</summary>
    public LaunchRequest? LastRequest { get; private set; }

    public HarnessInfo Detect() => new(Installed: true, "1.0.0", @"C:\fake\signal.exe", VersionChecked: true);

    public LaunchSpec BuildLaunch(LaunchRequest request)
    {
        LastRequest = request;
        return new(
            "signal",
            Arguments,
            new Dictionary<string, string?> { ["TIRNANOG_SESSION"] = request.SessionId, ["TIRNANOG_TOKEN"] = request.Token },
            [],
            Files,
            PresetSession);
    }

    public IStreamSignals? CreateStreamSignals() => Stream?.Invoke();

    public LaunchSpec? BuildResume(Session ended, LaunchRequest request) => ended.HarnessSessionId is null
        ? null
        : BuildLaunch(request) with { Arguments = ["--resume", ended.HarnessSessionId] };

    /// <summary>Was <see cref="Interpret"/> aus einer Nutzlast liest.</summary>
    public IReadOnlyList<string> SignalFields { get; set; } = ["detail", "session"];

    public StateChange? Interpret(Signal signal)
    {
        SessionState? state = signal.Event switch
        {
            "idle" => SessionState.Idle,
            "working" => SessionState.Working,
            "blocked" => SessionState.Blocked,
            "done" => SessionState.Done,
            _ => null,
        };
        if (state is null)
        {
            return null;
        }

        string? detail = null, harnessSession = null;
        if (signal.Payload is { ValueKind: JsonValueKind.Object } payload)
        {
            detail = payload.TryGetProperty("detail", out var d) ? d.GetString() : null;
            harnessSession = payload.TryGetProperty("session", out var s) ? s.GetString() : null;
        }

        return new StateChange(state.Value, detail, harnessSession);
    }
}

/// <summary>
/// Ein Terminal-Strom für die Tests des Dienstes: jede Zeile der Form <c>#zustand</c> in der Ausgabe ist ein
/// Signal mit diesem Namen, alles andere gewöhnliche Ausgabe.
/// </summary>
public sealed class MarkerSignals : IStreamSignals
{
    public IReadOnlyList<Signal> Read(ReadOnlySpan<byte> output)
    {
        var signals = new List<Signal>();
        foreach (var line in Encoding.UTF8.GetString(output).Split('\n', StringSplitOptions.TrimEntries))
        {
            if (line.StartsWith('#'))
            {
                signals.Add(new Signal(line[1..], null));
            }
        }

        return signals;
    }
}

/// <summary>
/// Ein Ereignisstrom aus dem Speicher: der Test schreibt die Meldungen, der Dienst liest sie, als kämen sie
/// vom lokalen Server einer CLI. Merkt sich, wohin der Dienst sich verbinden wollte.
/// </summary>
public sealed class FakeFeedTransport : TirNaNog.Dienst.IFeedTransport
{
    private readonly Pipe _pipe = new();
    private readonly Lock _lock = new();
    private readonly List<FeedEndpoint> _opened = [];

    /// <summary>Ist das gesetzt, scheitert jedes Öffnen mit dieser Meldung.</summary>
    public string? FailWith { get; set; }

    public IReadOnlyList<FeedEndpoint> Opened
    {
        get
        {
            lock (_lock)
            {
                return [.. _opened];
            }
        }
    }

    public Task<Stream> OpenAsync(FeedEndpoint endpoint, CancellationToken cancellationToken)
    {
        lock (_lock)
        {
            _opened.Add(endpoint);
        }

        return FailWith is { } failure
            ? Task.FromException<Stream>(new IOException(failure))
            : Task.FromResult(_pipe.Reader.AsStream(leaveOpen: true));
    }

    /// <summary>Der Server meldet ein Ereignis.</summary>
    public Task SendAsync(string json) => SendRawAsync($"data: {json}\n\n");

    /// <summary>Der Server schreibt genau diese Zeichen in den Strom.</summary>
    public async Task SendRawAsync(string text)
    {
        await _pipe.Writer.WriteAsync(Encoding.UTF8.GetBytes(text));
        await _pipe.Writer.FlushAsync();
    }

    /// <summary>Wartet, bis der Dienst sich verbunden hat.</summary>
    public async Task<FeedEndpoint> WaitForOpenAsync()
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        timeout.CancelAfter(HubFixture.Limit);
        while (Opened.Count == 0)
        {
            await Task.Delay(15, timeout.Token);
        }

        return Opened[0];
    }
}
