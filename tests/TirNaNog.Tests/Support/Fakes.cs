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

    public string? Query(string path, IReadOnlyList<string> arguments, TimeSpan timeout)
    {
        lock (Queries)
        {
            Queries.Add((path, string.Join(' ', arguments)));
        }

        return Versions.GetValueOrDefault(path);
    }

    public string? GetVariable(string name) => Variables.GetValueOrDefault(name);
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

    public IOutputHeuristic? Heuristic => null;

    /// <summary>Argumente für den nächsten Start; damit lässt sich ein Headless-Start vortäuschen.</summary>
    public IReadOnlyList<string> Arguments { get; set; } = [];

    public HarnessInfo Detect() => new(Installed: true, "1.0.0", @"C:\fake\signal.exe", VersionChecked: true);

    public LaunchSpec BuildLaunch(LaunchRequest request) => new(
        "signal",
        Arguments,
        new Dictionary<string, string?> { ["TIRNANOG_SESSION"] = request.SessionId, ["TIRNANOG_TOKEN"] = request.Token },
        []);

    public LaunchSpec? BuildResume(Session ended, LaunchRequest request) => ended.HarnessSessionId is null
        ? null
        : BuildLaunch(request) with { Arguments = ["--resume", ended.HarnessSessionId] };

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
