using System.Text.Json;
using TirNaNog.Core;

namespace TirNaNog.Adapters;

/// <summary>Was eine Quelle auf eine Abfrage geantwortet hat: der HTTP-Status und der Text.</summary>
public sealed record SourceAnswer(int Status, string Body);

/// <summary>Was die Antworten einer Quelle über sie sagen.</summary>
/// <param name="Alive">Die Quelle hat überhaupt geantwortet.</param>
/// <param name="Ready">Sie nimmt Anfragen an.</param>
/// <param name="Loading">Sie ist noch nicht bereit, wird es aber von selbst: etwa beim Laden des Modells.</param>
/// <param name="Detail">Warum sie nicht bereit ist; sonst null.</param>
public sealed record SourceReading(
    bool Alive, bool Ready, bool Loading, string? Detail, string? Version, IReadOnlyList<SourceModel> Models)
{
    public static SourceReading Silent { get; } = new(false, false, false, null, null, []);
}

/// <summary>
/// Beschreibt eine Art von Modell-Quelle (Vertrag 0004, Regel 13 und B1): welche Pfade der Dienst lesend
/// fragt und was die Antworten bedeuten. Fragt selbst nichts.
/// </summary>
public abstract class SourceKind
{
    /// <summary>"ollama", "llama-server", "strata".</summary>
    public abstract string Id { get; }

    /// <summary>Name für die Anzeige.</summary>
    public abstract string Name { get; }

    /// <summary>Was diese Art spricht (B1).</summary>
    public abstract IReadOnlyList<string> Apis { get; }

    /// <summary>false: die Art reicht keine Werkzeugaufrufe durch (B7).</summary>
    public virtual bool ToolCalls => true;

    /// <summary>
    /// true: was die Quelle spricht und ob sie Werkzeugaufrufe durchreicht, nennt der Nutzer; <see cref="Apis"/>
    /// und <see cref="ToolCalls"/> sind dann nur die Vorgabe (Vertrag 0008, Teil C).
    /// </summary>
    public virtual bool Declared => false;

    /// <summary>Die Pfade aus Regel 13; der erste entscheidet, ob die Quelle lebt.</summary>
    public abstract IReadOnlyList<string> Paths { get; }

    /// <summary>Die Pfade für eine bestimmte Quelle; hängen sie am Grundpfad, stehen sie nicht in <see cref="Paths"/>.</summary>
    public virtual IReadOnlyList<string> PathsOf(string? basePath) => Paths;

    /// <summary>Deutet die Antworten je Pfad; ein Pfad ohne Antwort fehlt im Verzeichnis.</summary>
    public abstract SourceReading Read(IReadOnlyDictionary<string, SourceAnswer> answers);

    /// <summary>Liest eine Antwort als JSON-Objekt; null, wenn sie fehlt, kein 200 ist oder kein Objekt enthält.</summary>
    protected static JsonDocument? Parse(IReadOnlyDictionary<string, SourceAnswer> answers, string path)
    {
        if (!answers.TryGetValue(path, out var answer) || answer.Status != 200)
        {
            return null;
        }

        try
        {
            var document = JsonDocument.Parse(answer.Body);
            if (document.RootElement.ValueKind == JsonValueKind.Object)
            {
                return document;
            }

            document.Dispose();
            return null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    protected static string? Text(JsonElement element, string name) =>
        element.ValueKind == JsonValueKind.Object
        && element.TryGetProperty(name, out var value)
        && value.ValueKind == JsonValueKind.String
        && value.GetString() is { Length: > 0 } text
            ? text
            : null;

    protected static long? Number(JsonElement element, string name) =>
        element.ValueKind == JsonValueKind.Object
        && element.TryGetProperty(name, out var value)
        && value.ValueKind == JsonValueKind.Number
        && value.TryGetInt64(out var number)
            ? number
            : null;

    protected static IEnumerable<JsonElement> Items(JsonElement root, string name) =>
        root.TryGetProperty(name, out var list) && list.ValueKind == JsonValueKind.Array
            ? list.EnumerateArray()
            : [];

    /// <summary>Die Liste im Format von OpenAI: <c>{ "data": [ { "id": "…" } ] }</c>.</summary>
    protected static List<SourceModel> OpenAiModels(
        IReadOnlyDictionary<string, SourceAnswer> answers, string path, bool loaded)
    {
        var models = new List<SourceModel>();
        using var document = Parse(answers, path);
        if (document is null)
        {
            return models;
        }

        foreach (var item in Items(document.RootElement, "data"))
        {
            if (Text(item, "id") is { } id && models.TrueForAll(m => m.Name != id))
            {
                var size = item.ValueKind == JsonValueKind.Object && item.TryGetProperty("meta", out var meta)
                    ? Number(meta, "size")
                    : null;
                models.Add(new SourceModel(id, loaded, Remote: false, size));
            }
        }

        return models;
    }
}

/// <summary>Die Arten von Quellen, die der Hub kennt.</summary>
public static class SourceCatalog
{
    public static IReadOnlyList<SourceKind> All { get; } =
        [new OllamaSource(), new LlamaServerSource(), new StrataSource(), new CompatibleSource()];

    /// <summary>
    /// Jeder feste Pfad, den der Dienst an einer Quelle fragen darf (Regel 13). Dazu kommt bei
    /// <c>compatible</c> der eine Pfad aus <see cref="SourceRules.ModelsPath"/>.
    /// </summary>
    public static IReadOnlyList<string> Paths { get; } = [.. All.SelectMany(kind => kind.Paths).Distinct(StringComparer.Ordinal)];

    public static SourceKind? Find(string kind) => All.FirstOrDefault(k => k.Id == kind);
}

/// <summary>Ollama: Fassung, alle Modelle und die geladenen.</summary>
public sealed class OllamaSource : SourceKind
{
    public const string KindId = "ollama";

    /// <summary>Wo Ollama ohne eigene Einstellung lauscht.</summary>
    public const string DefaultEndpoint = "http://127.0.0.1:11434";

    private const string VersionPath = "/api/version";
    private const string TagsPath = "/api/tags";
    private const string LoadedPath = "/api/ps";

    public override string Id => KindId;

    public override string Name => "Ollama";

    public override IReadOnlyList<string> Apis { get; } =
        [SourceApis.Anthropic, SourceApis.OpenAiChat, SourceApis.OpenAiResponses];

    public override IReadOnlyList<string> Paths { get; } = [VersionPath, TagsPath, LoadedPath];

    public override SourceReading Read(IReadOnlyDictionary<string, SourceAnswer> answers)
    {
        if (!answers.ContainsKey(VersionPath))
        {
            return SourceReading.Silent;
        }

        using var version = Parse(answers, VersionPath);
        if (version is null)
        {
            // Auf dem Port antwortet etwas, aber nicht Ollama.
            return new SourceReading(true, false, false, "antwortet nicht wie Ollama", null, []);
        }

        var loaded = new HashSet<string>(StringComparer.Ordinal);
        using (var running = Parse(answers, LoadedPath))
        {
            if (running is not null)
            {
                foreach (var item in Items(running.RootElement, "models"))
                {
                    if (Text(item, "name") is { } name)
                    {
                        loaded.Add(name);
                    }
                }
            }
        }

        var models = new List<SourceModel>();
        using (var tags = Parse(answers, TagsPath))
        {
            if (tags is not null)
            {
                foreach (var item in Items(tags.RootElement, "models"))
                {
                    if (Text(item, "name") is { } name)
                    {
                        // Ein Modell mit remote_host rechnet bei diesem Anbieter, nicht hier (E4).
                        var remote = Text(item, "remote_host") is not null || Text(item, "remote_model") is not null;
                        models.Add(new SourceModel(name, loaded.Contains(name), remote, Number(item, "size")));
                    }
                }
            }
        }

        return new SourceReading(true, true, false, null, Text(version.RootElement, "version"), models);
    }
}

/// <summary>llama-server aus llama.cpp: ein Prozess, ein geladenes Modell.</summary>
public sealed class LlamaServerSource : SourceKind
{
    public const string KindId = "llama-server";

    private const string HealthPath = "/health";
    private const string ModelsPath = "/v1/models";

    public override string Id => KindId;

    public override string Name => "llama-server";

    public override IReadOnlyList<string> Apis { get; } =
        [SourceApis.Anthropic, SourceApis.OpenAiChat, SourceApis.OpenAiResponses];

    public override IReadOnlyList<string> Paths { get; } = [HealthPath, ModelsPath];

    public override SourceReading Read(IReadOnlyDictionary<string, SourceAnswer> answers)
    {
        if (!answers.TryGetValue(HealthPath, out var health))
        {
            return SourceReading.Silent;
        }

        return health.Status switch
        {
            200 => new SourceReading(true, true, false, null, null, OpenAiModels(answers, ModelsPath, loaded: true)),

            // So antwortet der Server, solange er die Modell-Datei liest.
            503 => new SourceReading(true, false, true, "lädt das Modell", null, []),
            _ => new SourceReading(true, false, false, $"antwortet auf {HealthPath} mit {health.Status}", null, []),
        };
    }
}

/// <summary>Strata: spricht Anthropic und OpenAI Chat, reicht heute aber keine Werkzeugaufrufe durch (B7).</summary>
public sealed class StrataSource : SourceKind
{
    public const string KindId = "strata";

    private const string ModelsPath = "/v1/models";

    public override string Id => KindId;

    public override string Name => "Strata";

    public override IReadOnlyList<string> Apis { get; } = [SourceApis.Anthropic, SourceApis.OpenAiChat];

    public override bool ToolCalls => false;

    public override IReadOnlyList<string> Paths { get; } = [ModelsPath];

    public override SourceReading Read(IReadOnlyDictionary<string, SourceAnswer> answers)
    {
        if (!answers.TryGetValue(ModelsPath, out var models))
        {
            return SourceReading.Silent;
        }

        return models.Status == 200
            ? new SourceReading(true, true, false, null, null, OpenAiModels(answers, ModelsPath, loaded: false))
            : new SourceReading(true, false, false, $"antwortet auf {ModelsPath} mit {models.Status}", null, []);
    }
}

/// <summary>
/// Ein Endpunkt, der eine der drei Sprachen spricht (Vertrag 0008, Teil C): auf diesem Rechner oder im Netz.
/// Was er spricht, nennt der Nutzer. Gefragt wird er nur auf diesem Rechner, an <c>&lt;Grundpfad&gt;/models</c>
/// und ohne Schlüssel; jede HTTP-Antwort heißt, dass er läuft (Regel 20).
/// </summary>
public sealed class CompatibleSource : SourceKind
{
    public const string KindId = SourceRules.CompatibleKind;

    public override string Id => KindId;

    public override string Name => "Kompatibel";

    /// <summary>Die Vorgabe, wenn der Nutzer nichts nennt: keine; er muss es sagen.</summary>
    public override IReadOnlyList<string> Apis { get; } = [];

    public override bool Declared => true;

    /// <summary>Kein fester Pfad: er hängt am Grundpfad der Quelle.</summary>
    public override IReadOnlyList<string> Paths { get; } = [];

    public override IReadOnlyList<string> PathsOf(string? basePath) =>
        [SourceRules.ModelsPath(basePath ?? SourceRules.DefaultBasePath)];

    public override SourceReading Read(IReadOnlyDictionary<string, SourceAnswer> answers)
    {
        if (answers.Count == 0)
        {
            return SourceReading.Silent;
        }

        // Auch 401 oder 403 heißen: dort läuft etwas. Eine Liste gibt es nur mit 200.
        var path = answers.Keys.First();
        return new SourceReading(true, true, false, null, null, OpenAiModels(answers, path, loaded: false));
    }
}
