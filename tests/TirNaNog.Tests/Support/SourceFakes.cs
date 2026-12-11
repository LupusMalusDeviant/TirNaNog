using System.Net;
using System.Net.Sockets;
using System.Text;
using TirNaNog.Adapters;
using TirNaNog.Dienst;

namespace TirNaNog.Tests.Support;

/// <summary>Quellen, die genau das antworten, was der Test ihnen vorgibt; ohne Vorgabe bleiben sie stumm.</summary>
public sealed class FakeSourceProbe : ISourceProbe
{
    /// <summary>Die gekürzte Antwort eines wirklichen Ollama 0.40.13 auf /api/tags: ein Modell hier, eines im Netz.</summary>
    public const string OllamaTags =
        """
        {"models":[
          {"name":"qwen3-coder:30b","model":"qwen3-coder:30b","modified_at":"2026-10-11T09:12:44.1+02:00","size":18556700000,
           "digest":"06c1097efce0","details":{"format":"gguf","family":"qwen3","parameter_size":"30.5B","quantization_level":"Q4_K_M"},
           "capabilities":["completion","tools"]},
          {"name":"kimi-k3:cloud","model":"kimi-k3:cloud","remote_model":"kimi-k3","remote_host":"https://ollama.com",
           "modified_at":"2026-11-02T18:40:08.9+01:00","size":308,"digest":"630e737485bd",
           "details":{"parent_model":"","format":"","family":"","families":null,"parameter_size":"2.81T"},
           "capabilities":["vision","thinking","completion","tools"]}
        ]}
        """;

    private readonly Lock _lock = new();
    private readonly Dictionary<string, SourceAnswer> _answers = new(StringComparer.Ordinal);
    private readonly List<(string Endpoint, string Path)> _calls = [];

    /// <summary>Jede Abfrage, in der Reihenfolge, in der der Dienst sie gestellt hat.</summary>
    public IReadOnlyList<(string Endpoint, string Path)> Calls
    {
        get
        {
            lock (_lock)
            {
                return [.. _calls];
            }
        }
    }

    public FakeSourceProbe Answer(string endpoint, string path, int status, string body)
    {
        lock (_lock)
        {
            _answers[endpoint + path] = new SourceAnswer(status, body);
        }

        return this;
    }

    /// <summary>Ein laufendes Ollama: Fassung, die Modelle aus <see cref="OllamaTags"/>, geladen ist das genannte.</summary>
    public FakeSourceProbe Ollama(string endpoint, string? loaded = null) =>
        Answer(endpoint, "/api/version", 200, """{"version":"0.40.13"}""")
            .Answer(endpoint, "/api/tags", 200, OllamaTags)
            .Answer(endpoint, "/api/ps", 200, loaded is null ? """{"models":[]}""" : $$"""{"models":[{"name":"{{loaded}}"}]}""");

    /// <summary>Die Quelle antwortet nicht mehr.</summary>
    public FakeSourceProbe Silence(string endpoint)
    {
        lock (_lock)
        {
            foreach (var key in _answers.Keys.Where(k => k.StartsWith(endpoint, StringComparison.Ordinal)).ToList())
            {
                _answers.Remove(key);
            }
        }

        return this;
    }

    public Task<SourceAnswer?> GetAsync(string endpoint, string path, CancellationToken cancellationToken)
    {
        lock (_lock)
        {
            _calls.Add((endpoint, path));
            return Task.FromResult(_answers.GetValueOrDefault(endpoint + path));
        }
    }
}

/// <summary>Prozesse, die es nur im Test gibt: starten, laufen, enden auf Zuruf.</summary>
public sealed class FakeSourceProcesses(TimeProvider time) : ISourceProcesses
{
    private readonly Lock _lock = new();
    private readonly HashSet<int> _alive = [];
    private int _next = 4000;

    /// <summary>Was gestartet wurde, in der Reihenfolge der Starts.</summary>
    public List<(int Pid, string Program, IReadOnlyList<string> Arguments, string LogFile)> Started { get; } = [];

    /// <summary>Welche Prozesse der Dienst beendet hat.</summary>
    public List<int> Terminated { get; } = [];

    /// <summary>Wer auf welchem Port lauscht.</summary>
    public Dictionary<int, string> Ports { get; } = [];

    /// <summary>Gesetzt: der nächste Start scheitert mit dieser Meldung.</summary>
    public string? FailWith { get; set; }

    /// <summary>Was das gestartete Programm in seine Protokolldatei schreibt.</summary>
    public string? Output { get; set; }

    public SourceProcess Start(string program, IReadOnlyList<string> arguments, string logFile)
    {
        if (FailWith is { } message)
        {
            throw new IOException(message);
        }

        lock (_lock)
        {
            var pid = _next++;
            _alive.Add(pid);
            Started.Add((pid, program, arguments, logFile));
            if (Output is not null)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(logFile)!);
                File.AppendAllText(logFile, Output);
            }

            return new SourceProcess(pid, time.GetUtcNow());
        }
    }

    public bool IsAlive(SourceProcess process)
    {
        lock (_lock)
        {
            return _alive.Contains(process.Pid);
        }
    }

    public void Terminate(SourceProcess process)
    {
        lock (_lock)
        {
            _alive.Remove(process.Pid);
            Terminated.Add(process.Pid);
        }
    }

    public string? PortOwner(int port)
    {
        lock (_lock)
        {
            return Ports.GetValueOrDefault(port);
        }
    }

    /// <summary>Der Prozess geht von selbst, etwa nach einem Fehler beim Laden.</summary>
    public void Exit(int pid)
    {
        lock (_lock)
        {
            _alive.Remove(pid);
        }
    }
}

/// <summary>
/// Ein Server auf diesem Rechner, der nur für den Test da ist: merkt sich jede Anfragezeile und antwortet
/// je Pfad mit dem, was der Test vorgibt. Spricht gerade genug HTTP für eine einzelne Abfrage.
/// </summary>
public sealed class LoopbackServer : IAsyncDisposable
{
    private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
    private readonly CancellationTokenSource _stop = new();
    private readonly Dictionary<string, (int Status, string Body, TimeSpan Delay)> _answers = new(StringComparer.Ordinal);
    private readonly List<string> _requests = [];
    private readonly List<string> _heads = [];
    private readonly Task _loop;

    public LoopbackServer()
    {
        _listener.Start();
        Port = ((IPEndPoint)_listener.LocalEndpoint).Port;
        _loop = Task.Run(AcceptAsync);
    }

    public int Port { get; }

    public string Endpoint => $"http://127.0.0.1:{Port}";

    /// <summary>Die erste Zeile jeder Anfrage, etwa "GET /api/version HTTP/1.1".</summary>
    public IReadOnlyList<string> Requests
    {
        get
        {
            lock (_requests)
            {
                return [.. _requests];
            }
        }
    }

    /// <summary>Jede Anfrage mit ihren Kopfzeilen, wie sie ankam.</summary>
    public IReadOnlyList<string> Heads
    {
        get
        {
            lock (_requests)
            {
                return [.. _heads];
            }
        }
    }

    public LoopbackServer Answer(string path, int status, string body, TimeSpan delay = default)
    {
        lock (_answers)
        {
            _answers[path] = (status, body, delay);
        }

        return this;
    }

    public async ValueTask DisposeAsync()
    {
        await _stop.CancelAsync();
        _listener.Stop();
        try
        {
            await _loop;
        }
        catch (Exception e) when (e is OperationCanceledException or SocketException or ObjectDisposedException)
        {
            // Regulärer Halt.
        }

        _stop.Dispose();
    }

    private async Task AcceptAsync()
    {
        while (!_stop.IsCancellationRequested)
        {
            var client = await _listener.AcceptTcpClientAsync(_stop.Token);
            _ = ServeAsync(client);
        }
    }

    private async Task ServeAsync(TcpClient client)
    {
        try
        {
            using (client)
            {
                var stream = client.GetStream();
                var buffer = new byte[8192];
                var text = new StringBuilder();
                while (!text.ToString().Contains("\r\n\r\n", StringComparison.Ordinal))
                {
                    var read = await stream.ReadAsync(buffer, _stop.Token);
                    if (read == 0)
                    {
                        return;
                    }

                    text.Append(Encoding.ASCII.GetString(buffer, 0, read));
                }

                var line = text.ToString().Split("\r\n")[0];
                lock (_requests)
                {
                    _requests.Add(line);
                    _heads.Add(text.ToString());
                }

                (int Status, string Body, TimeSpan Delay) answer;
                lock (_answers)
                {
                    answer = _answers.GetValueOrDefault(line.Split(' ')[1], (404, "nicht gefunden", TimeSpan.Zero));
                }

                await Task.Delay(answer.Delay, _stop.Token);
                var body = Encoding.UTF8.GetBytes(answer.Body);
                var head = $"HTTP/1.1 {answer.Status} X\r\nContent-Type: application/json\r\nContent-Length: {body.Length}\r\nConnection: close\r\n\r\n";
                await stream.WriteAsync(Encoding.ASCII.GetBytes(head), _stop.Token);
                await stream.WriteAsync(body, _stop.Token);
            }
        }
        catch (Exception e) when (e is IOException or OperationCanceledException or SocketException)
        {
            // Der Client hat aufgelegt oder der Test ist zu Ende.
        }
    }
}
