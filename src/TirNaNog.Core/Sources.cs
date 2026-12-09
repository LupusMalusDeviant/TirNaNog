using System.Text.Json.Serialization;

namespace TirNaNog.Core;

/// <summary>Zustand einer Modell-Quelle (Vertrag 0004). Die JSON-Namen sind Teil des Protokolls.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<SourceState>))]
public enum SourceState
{
    /// <summary>Noch nicht gefragt.</summary>
    [JsonStringEnumMemberName("unknown")]
    Unknown,

    [JsonStringEnumMemberName("running")]
    Running,

    [JsonStringEnumMemberName("stopped")]
    Stopped,

    [JsonStringEnumMemberName("starting")]
    Starting,

    [JsonStringEnumMemberName("failed")]
    Failed,
}

/// <summary>Ein Modell, das eine Quelle anbietet.</summary>
/// <param name="Loaded">true: liegt gerade im Speicher der Quelle.</param>
/// <param name="Remote">true: die Quelle reicht es ins Netz weiter; gerechnet wird nicht auf diesem Rechner (E4).</param>
/// <param name="SizeBytes">null: die Quelle nennt keine Größe.</param>
public sealed record SourceModel(string Name, bool Loaded, bool Remote, long? SizeBytes);

/// <summary>Ein Modell-Server auf diesem Rechner (Vertrag 0004, Datentyp ModelSource).</summary>
/// <param name="Kind">"ollama", "llama-server" oder "strata".</param>
/// <param name="Endpoint">Nur http, nur dieser Rechner (Regel 12).</param>
/// <param name="Program">null: der Hub kann die Quelle nicht starten.</param>
/// <param name="Apis">Was die Quelle spricht; je Art fest hinterlegt (B1).</param>
/// <param name="ToolCalls">false: die Quelle reicht keine Werkzeugaufrufe durch (B7).</param>
/// <param name="Managed">true: vom Hub gestartet; nur dann darf er sie stoppen (E2 a).</param>
public sealed record ModelSource(
    string Id,
    string Kind,
    string Name,
    string Endpoint,
    string? Program,
    IReadOnlyList<string> Arguments,
    IReadOnlyList<string> Apis,
    bool ToolCalls,
    SourceState State,
    string? StateDetail,
    string? Version,
    bool Managed,
    IReadOnlyList<SourceModel> Models,
    DateTimeOffset? CheckedAt);

/// <summary>Die Sprachen, in denen eine Quelle angesprochen werden kann (Vertrag 0004, B1).</summary>
public static class SourceApis
{
    /// <summary>Anthropic Messages unter <c>/v1/messages</c>.</summary>
    public const string Anthropic = "anthropic";

    /// <summary>OpenAI Chat Completions unter <c>/v1/chat/completions</c>.</summary>
    public const string OpenAiChat = "openai-chat";

    /// <summary>OpenAI Responses unter <c>/v1/responses</c>.</summary>
    public const string OpenAiResponses = "openai-responses";
}

/// <summary>Regeln für Modell-Quellen ohne Ein- und Ausgabe (Vertrag 0004, Regeln 12 bis 14).</summary>
public static class SourceRules
{
    /// <summary>So lange hat eine Quelle für eine Antwort; danach gilt sie als gestoppt (Regel 13).</summary>
    public static readonly TimeSpan AnswerLimit = TimeSpan.FromSeconds(2);

    /// <summary>So oft fragt der Dienst, solange ein Client verbunden ist (Regel 13).</summary>
    public static readonly TimeSpan Interval = TimeSpan.FromSeconds(15);

    /// <summary>So lange darf eine gestartete Quelle stumm bleiben, bevor der Start als gescheitert gilt (Regel 14).</summary>
    public static readonly TimeSpan StartLimit = TimeSpan.FromSeconds(120);

    /// <summary>
    /// Prüft die Adresse einer Quelle und bringt sie in ihre feste Form <c>http://rechner:port</c>. Erlaubt
    /// ist nur http auf 127.0.0.1, ::1 oder localhost, mit ausdrücklichem Port, ohne Pfad, Abfrage und
    /// Zugangsdaten. Liefert null und in <paramref name="problem"/> den Grund, wenn sie nicht taugt.
    /// </summary>
    public static string? NormalizeEndpoint(string? endpoint, out string? problem)
    {
        problem = null;
        if (string.IsNullOrWhiteSpace(endpoint)
            || !Uri.TryCreate(endpoint.Trim(), UriKind.Absolute, out var address))
        {
            problem = "Die Adresse ist keine vollständige URL, etwa http://127.0.0.1:11434.";
            return null;
        }

        if (address.Scheme != Uri.UriSchemeHttp)
        {
            problem = "Erlaubt ist nur http; die Quelle liegt auf diesem Rechner.";
            return null;
        }

        if (!IsThisMachine(address))
        {
            problem = "Erlaubt sind nur 127.0.0.1, ::1 und localhost: eine Quelle liegt auf diesem Rechner.";
            return null;
        }

        if (address.UserInfo.Length > 0)
        {
            problem = "Die Adresse darf keine Zugangsdaten enthalten.";
            return null;
        }

        if (address.AbsolutePath is not ("/" or "") || address.Query.Length > 0 || address.Fragment.Length > 0)
        {
            problem = "Die Adresse nennt nur Rechner und Port, keinen Pfad.";
            return null;
        }

        if (!HasExplicitPort(endpoint))
        {
            problem = "Die Adresse muss den Port nennen, etwa http://127.0.0.1:8080.";
            return null;
        }

        return $"http://{address.Host}:{address.Port.ToString(System.Globalization.CultureInfo.InvariantCulture)}";
    }

    /// <summary>Die Kennung einer Quelle aus ihrem Namen; ohne brauchbare Zeichen die ihrer Art.</summary>
    public static string Slug(string name, string kind) =>
        ProjectRules.Squeeze(name, 40) is { Length: > 0 } slug ? slug : kind;

    /// <summary>Der Port einer geprüften Adresse.</summary>
    public static int Port(string endpoint) => new Uri(endpoint).Port;

    /// <summary>
    /// Argumente, mit denen eine Quelle einen Zugang bekäme: der Hub speichert keine Zugangsdaten und legt
    /// sie deshalb nicht ab. Liefert das erste solche Argument, sonst null.
    /// </summary>
    public static string? FindSecretArgument(IReadOnlyList<string> arguments)
    {
        foreach (var argument in arguments)
        {
            if (!argument.StartsWith('-'))
            {
                continue;
            }

            var name = argument.Split('=', 2)[0];
            var bare = name.TrimStart('-').Replace('_', '-').ToLowerInvariant();
            if (bare.StartsWith("api-key", StringComparison.Ordinal) || bare.StartsWith("apikey", StringComparison.Ordinal))
            {
                return name;
            }

            foreach (var word in SecretWords)
            {
                // "--max-tokens" ist eine Zahl, "--hf-token" ein Zugang: nur das ganze letzte Wort zählt.
                if (bare == word || bare.EndsWith("-" + word, StringComparison.Ordinal))
                {
                    return name;
                }
            }
        }

        return null;
    }

    private static readonly string[] SecretWords = ["token", "secret", "password", "passwd", "key"];

    private static bool IsThisMachine(Uri address) =>
        address.Host is "127.0.0.1" or "[::1]" || address.Host.Equals("localhost", StringComparison.OrdinalIgnoreCase);

    /// <summary>Uri ergänzt den Port 80 stillschweigend; hier muss er dastehen.</summary>
    private static bool HasExplicitPort(string endpoint)
    {
        var text = endpoint.Trim();
        var authority = text[(text.IndexOf("//", StringComparison.Ordinal) + 2)..].TrimEnd('/');
        var colon = authority.LastIndexOf(':');
        return colon > authority.LastIndexOf(']') && colon < authority.Length - 1;
    }
}
