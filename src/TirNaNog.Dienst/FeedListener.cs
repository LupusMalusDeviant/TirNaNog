using System.Net;
using System.Net.Http.Headers;
using System.Text;
using TirNaNog.Adapters;
using TirNaNog.Core;

namespace TirNaNog.Dienst;

/// <summary>Öffnet den Ereignisstrom eines CLI-eigenen Dienstes. Im Test ein Strom aus dem Speicher.</summary>
public interface IFeedTransport
{
    /// <summary>Liefert den offenen Strom; jede Störung ist eine <see cref="IOException"/>.</summary>
    Task<Stream> OpenAsync(FeedEndpoint endpoint, CancellationToken cancellationToken);
}

/// <summary>
/// Der einzige Ort im Programm, der eine HTTP-Verbindung öffnet – und nur zu diesem Rechner: der Zugang
/// eines lokalen Dienstes darf ihn nie verlassen (Vertrag 0001, Geheimnisse). Kein Proxy, keine Umleitung.
/// </summary>
public sealed class HttpFeedTransport : IFeedTransport, IDisposable
{
    private readonly HttpClient _client = new(new SocketsHttpHandler
    {
        UseProxy = false,
        AllowAutoRedirect = false,
        UseCookies = false,
        ConnectTimeout = TimeSpan.FromSeconds(5),
    })
    {
        // Der Strom bleibt offen, solange der Dienst läuft.
        Timeout = Timeout.InfiniteTimeSpan,
    };

    public async Task<Stream> OpenAsync(FeedEndpoint endpoint, CancellationToken cancellationToken)
    {
        if (!FeedListener.IsLocal(endpoint.Events))
        {
            throw new IOException("Der Ereignisstrom liegt nicht auf diesem Rechner.");
        }

        using var request = new HttpRequestMessage(HttpMethod.Get, endpoint.Events);
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("text/event-stream"));
        if (endpoint.Password is not null)
        {
            var basic = Convert.ToBase64String(Encoding.UTF8.GetBytes($"{endpoint.User}:{endpoint.Password}"));
            request.Headers.Authorization = new AuthenticationHeaderValue("Basic", basic);
        }

        try
        {
            var response = await _client
                .SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken)
                .ConfigureAwait(false);
            if (response.StatusCode != HttpStatusCode.OK)
            {
                var status = (int)response.StatusCode;
                response.Dispose();
                throw new IOException($"Der Ereignisstrom antwortet mit {status}.");
            }

            return await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (HttpRequestException e)
        {
            // Nur die Art der Störung: die Meldung könnte die Adresse mit Zugang enthalten.
            throw new IOException($"Der Ereignisstrom ist nicht erreichbar ({e.HttpRequestError}).");
        }
    }

    public void Dispose() => _client.Dispose();
}

/// <summary>
/// Hört den Ereignisstrom einer CLI mit, solange eine ihrer Sitzungen läuft, und reicht jede Meldung an die
/// Sitzung weiter, die sie betrifft. Der Strom ist flüchtig: was während einer Unterbrechung geschieht,
/// fehlt, und der Zuhörer verbindet sich einfach neu.
/// </summary>
internal sealed class FeedListener : IAsyncDisposable
{
    /// <summary>So lange wartet der Zuhörer nach einer Störung oder ohne laufende Sitzung.</summary>
    public static readonly TimeSpan Retry = TimeSpan.FromSeconds(3);

    private const int ChildLimit = 4096;

    private readonly EventFeed _feed;
    private readonly string _registration;
    private readonly IFeedTransport _transport;
    private readonly Func<bool> _wanted;
    private readonly Action<string, Signal> _report;
    private readonly HubLog _log;
    private readonly string _name;
    private readonly TimeSpan _retry;
    private readonly CancellationTokenSource _stop = new();
    private readonly Dictionary<string, string> _parents = new(StringComparer.Ordinal);
    private readonly Task _loop;
    private string? _lastProblem;

    /// <param name="wanted">Läuft gerade eine Sitzung, die diesen Strom braucht?</param>
    /// <param name="report">Bekommt die Kennung der Sitzung bei der CLI und das Signal.</param>
    public FeedListener(
        string name,
        EventFeed feed,
        string homeDir,
        IFeedTransport transport,
        Func<bool> wanted,
        Action<string, Signal> report,
        HubLog log,
        TimeSpan? retry = null)
    {
        _name = name;
        _feed = feed;
        _registration = Path.Combine(homeDir, feed.RegistrationFile);
        _transport = transport;
        _wanted = wanted;
        _report = report;
        _log = log;
        _retry = retry ?? Retry;
        _loop = Task.Run(RunAsync);
    }

    /// <summary>Nur http und nur dieser Rechner.</summary>
    public static bool IsLocal(Uri address) =>
        address.Scheme == Uri.UriSchemeHttp
        && (address.IsLoopback || address.Host.Equals("localhost", StringComparison.OrdinalIgnoreCase));

    public async ValueTask DisposeAsync()
    {
        await _stop.CancelAsync().ConfigureAwait(false);
        try
        {
            await _loop.ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            // Regulärer Halt.
        }

        _stop.Dispose();
    }

    private async Task RunAsync()
    {
        var token = _stop.Token;
        while (!token.IsCancellationRequested)
        {
            try
            {
                if (_wanted())
                {
                    await ListenAsync(token).ConfigureAwait(false);
                }
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested)
            {
                return;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or OperationCanceledException)
            {
                Problem(e.Message);
            }

            try
            {
                await Task.Delay(_retry, token).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                return;
            }
        }
    }

    private async Task ListenAsync(CancellationToken cancellationToken)
    {
        if (!File.Exists(_registration))
        {
            // Der Dienst der CLI war noch nie da; sie legt die Datei an, sobald sie ihn startet.
            return;
        }

        var endpoint = _feed.Locate(await File.ReadAllTextAsync(_registration, cancellationToken).ConfigureAwait(false));
        if (endpoint is null)
        {
            Problem("Die Anmeldedatei nennt keine Adresse.");
            return;
        }

        if (!IsLocal(endpoint.Events))
        {
            Problem("Die Anmeldedatei nennt eine Adresse außerhalb dieses Rechners; dorthin wird nicht verbunden.");
            return;
        }

        var stream = await _transport.OpenAsync(endpoint, cancellationToken).ConfigureAwait(false);
        await using (stream.ConfigureAwait(false))
        {
            if (_lastProblem is not null)
            {
                _log.Write($"Ereignisstrom {_name}: wieder verbunden.");
                _lastProblem = null;
            }

            await foreach (var message in SseReader.ReadAsync(stream, cancellationToken).ConfigureAwait(false))
            {
                if (!_wanted())
                {
                    // Keine Sitzung mehr da: nicht weiter mitlesen, was niemanden hier betrifft.
                    return;
                }

                if (_feed.Read(message) is { } feedEvent)
                {
                    Route(feedEvent);
                }
            }
        }
    }

    private void Route(FeedEvent feedEvent)
    {
        if (feedEvent.ParentSessionId is { } parent && parent != feedEvent.HarnessSessionId)
        {
            if (_parents.Count >= ChildLimit)
            {
                _parents.Clear();
            }

            _parents[feedEvent.HarnessSessionId] = parent;
        }

        if (feedEvent.Signal is null)
        {
            return;
        }

        // Unter-Sitzungen zählen für die Sitzung, die sie gestartet hat (Vertrag 0003, B3).
        var root = feedEvent.HarnessSessionId;
        for (var depth = 0; depth < 16 && _parents.TryGetValue(root, out var up); depth++)
        {
            root = up;
        }

        if (feedEvent.OwnOnly && root != feedEvent.HarnessSessionId)
        {
            return;
        }

        _report(root, feedEvent.Signal);
    }

    /// <summary>Schreibt eine Störung einmal in das Protokoll, nicht bei jedem Versuch.</summary>
    private void Problem(string message)
    {
        if (message != _lastProblem)
        {
            _lastProblem = message;
            _log.Write($"Ereignisstrom {_name}: {message}");
        }
    }
}
