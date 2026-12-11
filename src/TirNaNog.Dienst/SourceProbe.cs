using System.Text;
using TirNaNog.Adapters;
using TirNaNog.Core;

namespace TirNaNog.Dienst;

/// <summary>Fragt eine Modell-Quelle lesend nach ihrem Stand.</summary>
public interface ISourceProbe
{
    /// <summary>
    /// Holt einen Pfad der Quelle. Liefert null, wenn sie in der Frist aus Regel 13 nicht antwortet.
    /// </summary>
    /// <exception cref="InvalidOperationException">Adresse oder Pfad sind nicht erlaubt; gefragt wurde nichts.</exception>
    Task<SourceAnswer?> GetAsync(string endpoint, string path, CancellationToken cancellationToken);
}

/// <summary>
/// Neben dem Ereignisstrom der einzige Ort, der eine HTTP-Verbindung öffnet (Vertrag 0004, Regeln 12 und
/// 13): nur <c>GET</c>, nur die Pfade, die eine Quellen-Art nennt, nur an eine Adresse dieses Rechners. Hier
/// geht nie ein Modell-Aufruf hinaus: der Hub ruft kein Modell auf, auch kein lokales.
/// </summary>
public sealed class HttpSourceProbe : ISourceProbe, IDisposable
{
    /// <summary>Mehr liest der Dienst von einer Antwort nicht; eine Modell-Liste ist weit kleiner.</summary>
    public const int MaxBody = 4 * 1024 * 1024;

    private readonly HttpClient _client = new(new SocketsHttpHandler
    {
        UseProxy = false,
        AllowAutoRedirect = false,
        UseCookies = false,
        ConnectTimeout = SourceRules.AnswerLimit,
    })
    {
        // Die Frist setzt jede Abfrage selbst; sie gilt für die ganze Antwort, nicht nur für ihren Kopf.
        Timeout = Timeout.InfiniteTimeSpan,
    };

    public async Task<SourceAnswer?> GetAsync(string endpoint, string path, CancellationToken cancellationToken)
    {
        // Vertrag 0008, Regel 20: gefragt wird nur auf diesem Rechner. Die Adresse einer compatible-Quelle
        // darf dort auch https sein oder ohne Port stehen – aber nur für ihren einen Pfad, die Modell-Liste;
        // alles andere bleibt bei Regel 12.
        var address = SourceRules.NormalizeEndpoint(endpoint, out var problem);
        if (address is null
            && SourceRules.IsModelsPath(path)
            && SourceRules.NormalizeCompatibleEndpoint(endpoint, out _) is { } compatible
            && SourceRules.ScopeOf(compatible) == SourceScopes.Machine)
        {
            address = compatible;
        }

        if (address is null)
        {
            throw new InvalidOperationException($"Die Quelle wird nicht gefragt: {problem}");
        }

        if (!SourceCatalog.Paths.Contains(path, StringComparer.Ordinal) && !SourceRules.IsModelsPath(path))
        {
            throw new InvalidOperationException($"Die Quelle wird nicht gefragt: der Pfad {path} steht nicht in Regel 13.");
        }

        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        limit.CancelAfter(SourceRules.AnswerLimit);
        using var request = new HttpRequestMessage(HttpMethod.Get, new Uri(address + path));
        try
        {
            using var response = await _client
                .SendAsync(request, HttpCompletionOption.ResponseHeadersRead, limit.Token)
                .ConfigureAwait(false);
            var stream = await response.Content.ReadAsStreamAsync(limit.Token).ConfigureAwait(false);
            await using (stream.ConfigureAwait(false))
            {
                var buffer = new byte[16 * 1024];
                using var body = new MemoryStream();
                while (body.Length < MaxBody)
                {
                    var read = await stream.ReadAsync(buffer, limit.Token).ConfigureAwait(false);
                    if (read == 0)
                    {
                        break;
                    }

                    body.Write(buffer, 0, (int)Math.Min(read, MaxBody - body.Length));
                }

                return new SourceAnswer((int)response.StatusCode, Encoding.UTF8.GetString(body.GetBuffer(), 0, (int)body.Length));
            }
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            // Die Frist ist um: die Quelle gilt als stumm.
            return null;
        }
        catch (Exception e) when (e is HttpRequestException or IOException)
        {
            return null;
        }
    }

    public void Dispose() => _client.Dispose();
}

/// <summary>Ohne Zugang zum Netz: jede Quelle bleibt stumm. Für einen Dienst ohne Quellen.</summary>
public sealed class SilentSourceProbe : ISourceProbe
{
    public Task<SourceAnswer?> GetAsync(string endpoint, string path, CancellationToken cancellationToken) =>
        Task.FromResult<SourceAnswer?>(null);
}
