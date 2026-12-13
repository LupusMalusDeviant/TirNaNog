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

/// <summary>
/// Ein Modell-Server auf diesem Rechner (Vertrag 0004, Datentyp ModelSource) oder, bei der Art
/// <c>compatible</c>, ein Endpunkt auf diesem Rechner oder im Netz (Vertrag 0008, Teil C).
/// </summary>
/// <param name="Kind">"ollama", "llama-server", "strata" oder "compatible".</param>
/// <param name="Endpoint">Ohne Pfad. Nur http auf diesem Rechner (Regel 12); bei <c>compatible</c> nach Vertrag 0008, Regel 19.</param>
/// <param name="Program">null: der Hub kann die Quelle nicht starten. Im Netz immer null.</param>
/// <param name="Apis">Was die Quelle spricht; je Art fest hinterlegt (B1), bei <c>compatible</c> vom Nutzer genannt.</param>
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
    DateTimeOffset? CheckedAt)
{
    /// <summary>Der Pfad vor <c>/models</c> und den Aufrufen; nur bei <c>compatible</c>, sonst null.</summary>
    public string? BasePath { get; init; }

    /// <summary>
    /// <see cref="SourceScopes.Machine"/> oder <see cref="SourceScopes.Network"/>; aus der Adresse abgeleitet,
    /// auch beim Laden aus der Ablage (Vertrag 0008, Regel 20).
    /// </summary>
    public string Scope { get; init; } = SourceScopes.Machine;

    /// <summary>
    /// Der Name der Umgebungsvariable mit dem Schlüssel; null: ohne Schlüssel. Den Wert kennt der Hub nicht
    /// (Vertrag 0008, Regel 23).
    /// </summary>
    public string? KeyVariable { get; init; }

    /// <summary>
    /// Woher der Schlüssel beim Start käme (Vertrag 0009): aus dem Schlüsselspeicher, aus der Variable oder
    /// gar nicht. Rechnet der Dienst aus; in der Ablage der Quelle steht es nicht. Nur bei <c>compatible</c>.
    /// </summary>
    public SourceKeyOrigin Key { get; init; } = SourceKeyOrigin.None;

    /// <summary>Wann der Schlüssel zuletzt gespeichert wurde; null, wenn keiner gespeichert ist.</summary>
    public DateTimeOffset? KeySetAt { get; init; }

    /// <summary>
    /// Ein Satz, wenn der Schlüssel gerade nicht zu haben ist: der Speicher ist zu, der gespeicherte Wert ist
    /// nicht lesbar, oder die genannte Variable war beim Start des Dienstes nicht gesetzt. Sonst null. Nie ein Wert.
    /// </summary>
    public string? KeyProblem { get; init; }
}

/// <summary>Wo eine Quelle liegt (Vertrag 0008, Regel 20). Die Namen sind Teil des Protokolls.</summary>
public static class SourceScopes
{
    /// <summary>127.0.0.1, ::1 oder localhost: nur hier fragt der Hub selbst.</summary>
    public const string Machine = "machine";

    /// <summary>Jede andere Adresse: der Hub schickt ihr keine Anfrage.</summary>
    public const string Network = "network";
}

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

    /// <summary>Die Art für einen Endpunkt, der eine der drei Sprachen spricht (Vertrag 0008, Teil C).</summary>
    public const string CompatibleKind = "compatible";

    /// <summary>Der Grundpfad, wenn niemand einen nennt (Vertrag 0008, Teil C).</summary>
    public const string DefaultBasePath = "/v1";

    /// <summary>Was an einer Quelle im Netz statt eines Zustands steht (Vertrag 0008, Regel 20).</summary>
    public const string NetworkDetail = "Im Netz: der Hub fragt nicht.";

    public const int MaxBasePathLength = 100;

    public const int MaxKeyVariableLength = 64;

    /// <summary>
    /// Prüft die Adresse einer Quelle der Art <c>compatible</c> (Vertrag 0008, Regel 19) und bringt sie in
    /// die Form <c>schema://rechner[:port]</c>: https an jede Adresse, http nur an diesen Rechner und an
    /// private Netze; ohne Zugangsdaten, Pfad, Abfrage und Fragment. Einen Namen löst der Hub nicht auf:
    /// mit http geht deshalb nur <c>localhost</c> oder eine Adresse in Ziffern.
    /// </summary>
    public static string? NormalizeCompatibleEndpoint(string? endpoint, out string? problem)
    {
        problem = null;
        if (string.IsNullOrWhiteSpace(endpoint)
            || !Uri.TryCreate(endpoint.Trim(), UriKind.Absolute, out var address))
        {
            problem = "Die Adresse ist keine vollständige URL, etwa https://api.example.com.";
            return null;
        }

        if (address.Scheme != Uri.UriSchemeHttp && address.Scheme != Uri.UriSchemeHttps)
        {
            problem = "Erlaubt sind nur https und, auf diesem Rechner und in privaten Netzen, http.";
            return null;
        }

        if (address.UserInfo.Length > 0)
        {
            problem = "Die Adresse darf keine Zugangsdaten enthalten.";
            return null;
        }

        if (address.AbsolutePath is not ("/" or "") || address.Query.Length > 0 || address.Fragment.Length > 0)
        {
            problem = "Die Adresse nennt nur Rechner und Port; der Pfad steht im Grundpfad.";
            return null;
        }

        var host = HostOf(address);
        if (host is null)
        {
            problem = "Der Name des Rechners besteht aus Buchstaben, Ziffern, Punkt und Bindestrich, oder er ist eine Adresse in Ziffern.";
            return null;
        }

        if (address.Scheme == Uri.UriSchemeHttp && !IsThisMachine(address) && !IsPrivate(address))
        {
            problem = "http geht nur an diesen Rechner und an Adressen privater Netze (etwa 192.168.1.20); sonst https.";
            return null;
        }

        var port = address.IsDefaultPort ? string.Empty : ":" + address.Port.ToString(System.Globalization.CultureInfo.InvariantCulture);
        return $"{address.Scheme}://{host}{port}";
    }

    /// <summary>Wo eine geprüfte Adresse liegt: auf diesem Rechner oder im Netz (Vertrag 0008, Regel 20).</summary>
    public static string ScopeOf(string endpoint) =>
        Uri.TryCreate(endpoint, UriKind.Absolute, out var address) && IsThisMachine(address)
            ? SourceScopes.Machine
            : SourceScopes.Network;

    /// <summary>
    /// Prüft den Grundpfad (Vertrag 0008, Regel 19): beginnt mit <c>/</c>, besteht aus Buchstaben, Ziffern,
    /// <c>/</c>, <c>-</c>, <c>_</c> und <c>.</c>. Ohne Angabe gilt <see cref="DefaultBasePath"/>; ein
    /// Schrägstrich am Ende fällt weg, und <c>/</c> allein heißt: kein Pfad.
    /// </summary>
    public static string? NormalizeBasePath(string? basePath, out string? problem)
    {
        problem = null;
        if (string.IsNullOrWhiteSpace(basePath))
        {
            return DefaultBasePath;
        }

        var path = basePath.Trim();
        if (path.Length > MaxBasePathLength)
        {
            problem = $"Der Grundpfad ist länger als {MaxBasePathLength} Zeichen.";
            return null;
        }

        if (!path.StartsWith('/'))
        {
            problem = "Der Grundpfad beginnt mit einem Schrägstrich, etwa /v1.";
            return null;
        }

        if (path.Any(c => !(char.IsAsciiLetterOrDigit(c) || c is '/' or '-' or '_' or '.')))
        {
            problem = "Der Grundpfad besteht aus Buchstaben, Ziffern, Schrägstrich, Bindestrich, Unterstrich und Punkt.";
            return null;
        }

        if (path.Contains("//", StringComparison.Ordinal) || path.Split('/').Any(part => part is "." or ".."))
        {
            problem = "Der Grundpfad enthält keine leeren Teile und weder „.“ noch „..“.";
            return null;
        }

        return path.Length > 1 ? path.TrimEnd('/') : path;
    }

    /// <summary>Adresse und Grundpfad als eine URL ohne Schrägstrich am Ende.</summary>
    public static string BaseUrl(string address, string basePath) => basePath == "/" ? address : address + basePath;

    /// <summary>Der eine Pfad, den der Dienst an einer <c>compatible</c>-Quelle auf diesem Rechner fragt (Regel 20).</summary>
    public static string ModelsPath(string basePath) => BaseUrl(string.Empty, basePath) + "/models";

    /// <summary>Ist das ein Pfad, wie <see cref="ModelsPath"/> ihn bildet?</summary>
    public static bool IsModelsPath(string path)
    {
        const string Suffix = "/models";
        if (!path.EndsWith(Suffix, StringComparison.Ordinal))
        {
            return false;
        }

        var basePath = path[..^Suffix.Length];
        return basePath.Length == 0 || (NormalizeBasePath(basePath, out _) == basePath && basePath != "/");
    }

    /// <summary>
    /// Ein Name, der als Schlüsselvariable einer Quelle ging, bis er zum Abo-Schutz kam (Vertrag 0003,
    /// Nachtrag vom 2026-12-12). Eine damit gespeicherte Quelle bleibt beim Laden bestehen: fiele sie weg,
    /// würde ihre Kennung frei, und ihr gespeicherter Schlüssel hinge an der nächsten Quelle gleichen Namens.
    /// Neu eintragen oder ändern lässt sich eine Quelle mit diesem Namen nicht.
    /// </summary>
    public static bool KeptKeyVariable(string name) => string.Equals(name, "ANTHROPIC_AUTH_TOKEN", StringComparison.Ordinal);

    /// <summary>
    /// Prüft den Namen der Variable mit dem Schlüssel (Vertrag 0008, Regel 23): Großbuchstaben, Ziffern und
    /// Unterstrich, keine Schlüsselvariable des Abo-Schutzes und keine des Hubs. Liefert den Grund, sonst null.
    /// </summary>
    public static string? KeyVariableProblem(string name)
    {
        if (name.Length is 0 or > MaxKeyVariableLength
            || char.IsAsciiDigit(name[0])
            || name.Any(c => !(c is >= 'A' and <= 'Z' || char.IsAsciiDigit(c) || c == '_')))
        {
            return $"Der Name der Variable besteht aus Großbuchstaben, Ziffern und Unterstrich, beginnt nicht mit einer Ziffer und hat höchstens {MaxKeyVariableLength} Zeichen.";
        }

        if (SubscriptionGuard.KeyVariables.Contains(name, StringComparer.OrdinalIgnoreCase))
        {
            return $"{name} ist eine Schlüsselvariable, die der Hub aus jeder Sitzung entfernt; nimm für diese Quelle einen eigenen Namen.";
        }

        return name.StartsWith("TIRNANOG_", StringComparison.Ordinal)
            ? "Namen mit TIRNANOG_ gehören dem Hub; nimm für diese Quelle einen eigenen Namen."
            : null;
    }

    /// <summary>Prüft die Sprachen, die der Nutzer für eine <c>compatible</c>-Quelle nennt; liefert den Grund, sonst null.</summary>
    public static string? ApisProblem(IReadOnlyList<string> apis)
    {
        string[] known = [SourceApis.Anthropic, SourceApis.OpenAiChat, SourceApis.OpenAiResponses];
        if (apis.Count == 0)
        {
            return $"Die Quelle nennt, was sie spricht: {string.Join(", ", known)}.";
        }

        if (apis.FirstOrDefault(api => !known.Contains(api, StringComparer.Ordinal)) is { } unknown)
        {
            return $"Unbekannte Sprache: {unknown}. Es gibt {string.Join(", ", known)}.";
        }

        return apis.Distinct(StringComparer.Ordinal).Count() == apis.Count ? null : "Jede Sprache steht nur einmal da.";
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

            // Zurück geht nur der Name, nie der Wert.
            var name = argument[..SwitchEnd(argument)];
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

    /// <summary>
    /// Wo der Name eines Schalters endet: am Gleichheitszeichen oder am ersten Leerraum, sonst am Ende des
    /// Arguments. Wer „--password wert“ in eine Zeile schreibt, hat ein Argument mit beidem darin; eine
    /// Meldung nennt nur, was davor steht.
    /// </summary>
    public static int SwitchEnd(string argument)
    {
        var cut = 0;
        while (cut < argument.Length && argument[cut] != '=' && !char.IsWhiteSpace(argument[cut]))
        {
            cut++;
        }

        return cut;
    }

    private static readonly string[] SecretWords = ["token", "secret", "password", "passwd", "key"];

    private static bool IsThisMachine(Uri address) =>
        address.Host is "127.0.0.1" or "[::1]" || address.Host.Equals("localhost", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Der Rechner einer Adresse in der Form, in der sie abgelegt wird: ein Name aus Buchstaben, Ziffern,
    /// Punkt und Bindestrich (ein anderer in seiner ASCII-Form) oder eine Adresse in Ziffern; sonst null.
    /// Damit kann die Adresse ohne Maskierung in eine Startangabe einer CLI.
    /// </summary>
    private static string? HostOf(Uri address)
    {
        switch (address.HostNameType)
        {
            case UriHostNameType.IPv4:
                return address.Host;
            case UriHostNameType.IPv6:
                // Ohne Zonenangabe: sie gälte nur auf dem Rechner, der sie nennt.
                return address.Host.Contains('%', StringComparison.Ordinal) ? null : address.Host;
            case UriHostNameType.Dns:
                var name = address.IdnHost.ToLowerInvariant();
                return name.Length > 0 && name.All(c => c is >= 'a' and <= 'z' || char.IsAsciiDigit(c) || c is '.' or '-')
                    ? name
                    : null;
            default:
                return null;
        }
    }

    /// <summary>Private Netze nach Vertrag 0008, Regel 19; nur Adressen in Ziffern, ein Name wird nicht aufgelöst.</summary>
    private static bool IsPrivate(Uri address)
    {
        // Uri liefert beide Arten in fester Schreibweise; von Hand gelesen, weil der Kern kein Netz kennt.
        var host = address.Host.Trim('[', ']').ToLowerInvariant();
        if (address.HostNameType == UriHostNameType.IPv4)
        {
            return IsPrivateV4(host);
        }

        if (address.HostNameType != UriHostNameType.IPv6)
        {
            return false;
        }

        const string Mapped = "::ffff:";
        if (host.StartsWith(Mapped, StringComparison.Ordinal) && host.Contains('.', StringComparison.Ordinal))
        {
            return IsPrivateV4(host[Mapped.Length..]);
        }

        var first = host.Split(':')[0];
        if (!int.TryParse(first, System.Globalization.NumberStyles.AllowHexSpecifier, System.Globalization.CultureInfo.InvariantCulture, out var group))
        {
            // Beginnt mit "::": die ersten sechzehn Bit sind null.
            return false;
        }

        return (group & 0xFE00) == 0xFC00 || (group & 0xFFC0) == 0xFE80;
    }

    private static bool IsPrivateV4(string host)
    {
        var parts = host.Split('.');
        if (parts.Length != 4
            || !byte.TryParse(parts[0], System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var a)
            || !byte.TryParse(parts[1], System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var b))
        {
            return false;
        }

        return a == 10 || (a == 172 && (b & 0xF0) == 16) || (a == 192 && b == 168) || (a == 100 && (b & 0xC0) == 64);
    }

    /// <summary>Uri ergänzt den Port 80 stillschweigend; hier muss er dastehen.</summary>
    private static bool HasExplicitPort(string endpoint)
    {
        var text = endpoint.Trim();
        var authority = text[(text.IndexOf("//", StringComparison.Ordinal) + 2)..].TrimEnd('/');
        var colon = authority.LastIndexOf(':');
        return colon > authority.LastIndexOf(']') && colon < authority.Length - 1;
    }
}
