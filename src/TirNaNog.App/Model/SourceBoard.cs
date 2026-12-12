using System.Globalization;
using TirNaNog.Core;
using TirNaNog.Protocol;

namespace TirNaNog.App.Model;

/// <summary>
/// Was die Oberfläche über die Modell-Quellen weiß: der Stand aus source.list, fortgeschrieben mit jeder
/// Mitteilung des Dienstes. Gehört dem Fenster und wird nur von dessen Thread benutzt.
/// </summary>
public sealed class SourceBoard
{
    private readonly Dictionary<string, ModelSource> _sources = new(StringComparer.Ordinal);

    public int Count => _sources.Count;

    /// <summary>Die Quellen nach Namen; die Liste springt nicht, wenn sich ein Zustand ändert.</summary>
    public IReadOnlyList<ModelSource> Ordered() =>
    [
        .. _sources.Values
            .OrderBy(s => s.Name, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(s => s.Id, StringComparer.Ordinal),
    ];

    public ModelSource? Find(string? sourceId) =>
        sourceId is not null && _sources.TryGetValue(sourceId, out var source) ? source : null;

    /// <summary>Der Stand aus source.list ersetzt alles Bisherige.</summary>
    public void Replace(IEnumerable<ModelSource> sources)
    {
        _sources.Clear();
        foreach (var source in sources)
        {
            _sources[source.Id] = source;
        }
    }

    /// <summary>
    /// source.changed: neu oder geändert. Die Mitteilung kommt nur, wenn sich für einen Client etwas geändert
    /// hat; der Zeitpunkt der letzten Abfrage zählt nicht und wird deshalb nie von einem älteren überschrieben.
    /// </summary>
    public void Apply(ModelSource source)
    {
        if (_sources.TryGetValue(source.Id, out var known) && known.CheckedAt > source.CheckedAt)
        {
            source = source with { CheckedAt = known.CheckedAt };
        }

        _sources[source.Id] = source;
    }

    /// <summary>source.removed.</summary>
    public void Remove(string sourceId) => _sources.Remove(sourceId);

    /// <summary>Welche Quelle nach einer Änderung gezeigt wird: die bisherige, solange es sie gibt; sonst die erste.</summary>
    public string? Selection(string? current)
    {
        if (Find(current) is not null)
        {
            return current;
        }

        var ordered = Ordered();
        return ordered.Count > 0 ? ordered[0].Id : null;
    }
}

/// <summary>Eine Art von Quelle in der Auswahl beim Eintragen.</summary>
/// <param name="DefaultEndpoint">Die Adresse, auf der diese Art üblicherweise lauscht; leer, wenn es keine übliche gibt.</param>
public sealed record SourceKindChoice(string Id, string Name, string Note, string DefaultEndpoint)
{
    /// <summary>Wie ein Vorleseprogramm die Zeile nennt.</summary>
    public string Spoken => $"{Name}, {Note}";
}

/// <summary>Eine Zeile der Tabelle der Modelle einer Quelle.</summary>
/// <param name="Where">„auf diesem Rechner" oder „über … im Netz" (E4).</param>
/// <param name="Memory">„geladen" oder ein Strich.</param>
/// <param name="Size">Etwa „18,6 GB"; ein Strich, wenn die Quelle keine Größe nennt oder nur weiterreicht.</param>
public sealed record ModelLine(string Name, string Where, bool Remote, string Memory, bool Loaded, string Size)
{
    /// <summary>Wie ein Vorleseprogramm die Zeile nennt.</summary>
    public string Spoken => Loaded ? $"{Name}, {Where}, geladen" : $"{Name}, {Where}";
}

/// <summary>Eine Zeile unter „Nutzbar mit": eine CLI und warum sie mit der Quelle kann oder nicht.</summary>
public sealed record UseLine(string Cli, string Text, bool Usable)
{
    /// <summary>Wie ein Vorleseprogramm die Zeile nennt.</summary>
    public string Spoken => $"{Cli}: {Text}";
}

/// <summary>Was sich an einer Quelle gerade tun lässt, und in einem Satz, warum etwas davon gesperrt ist.</summary>
/// <param name="CanChangeStart">Adresse, Programm und Argumente lassen sich ändern (N18: nicht, solange der Hub sie gestartet hat).</param>
public sealed record SourceActions(bool CanStart, bool CanStop, bool CanRemove, bool CanChangeStart, string? Why);

/// <summary>Was der Dialog zum Eintragen oder Bearbeiten einer Quelle liefert.</summary>
/// <param name="Program">null: kein Programm; der Hub zeigt die Quelle dann nur an.</param>
/// <param name="BasePath">Nur bei „kompatibel": der Pfad vor den Aufrufen; null oder leer: <c>/v1</c>.</param>
/// <param name="KeyVariable">Nur bei „kompatibel": der Name der Variable mit dem Schlüssel; null: ohne Schlüssel.</param>
/// <param name="Apis">Nur bei „kompatibel": was die Quelle spricht.</param>
/// <param name="ToolCalls">Nur bei „kompatibel": die Quelle reicht Werkzeugaufrufe durch.</param>
public sealed record SourceDraft(
    string Kind,
    string Name,
    string Endpoint,
    string? Program,
    IReadOnlyList<string> Arguments,
    string? BasePath = null,
    string? KeyVariable = null,
    IReadOnlyList<string>? Apis = null,
    bool ToolCalls = true)
{
    public bool Compatible => Kind == SourceRules.CompatibleKind;
}

/// <summary>Wie die Oberfläche Modell-Quellen nennt. An einer Stelle, damit es überall gleich heißt.</summary>
public static class SourceText
{
    /// <summary>
    /// Die drei Arten aus Vertrag 0004 und „kompatibel" aus Vertrag 0008, Teil C. Die Oberfläche kennt die
    /// Adapter nicht (Vertrag 0001) und führt die Namen deshalb selbst; ein Test hält sie mit dem Katalog
    /// des Dienstes gleich.
    /// </summary>
    public static IReadOnlyList<SourceKindChoice> Kinds { get; } =
    [
        new("ollama", "Ollama", "mehrere Modelle, lokal oder über Ollama im Netz; Programm ollama.exe, Argument serve", "http://127.0.0.1:11434"),
        new("llama-server", "llama-server", "ein Modell je Server; Programm llama-server.exe, Argumente etwa -m, die Modelldatei, --port, 8080", "http://127.0.0.1:8080"),
        new("strata", "Strata", "reicht keine Werkzeugaufrufe durch; nutzbar mit Claude Code und OpenCode", string.Empty),
        new(SourceRules.CompatibleKind, "Kompatibel", "ein Server auf diesem Rechner oder im Netz, der eine der drei Sprachen spricht, etwa Open WebUI oder Mammouth; im Netz fragt der Hub ihn nie selbst", string.Empty),
    ];

    /// <summary>Die Sprachen in der Reihenfolge, in der die Oberfläche sie zeigt.</summary>
    public static IReadOnlyList<string> Apis { get; } = [SourceApis.Anthropic, SourceApis.OpenAiChat, SourceApis.OpenAiResponses];

    /// <summary>Was der Hub an einer Quelle im Netz nicht tut, an den Knöpfen zum Starten und Stoppen.</summary>
    public const string NetworkControl = "Eine Quelle im Netz startet und stoppt der Hub nicht.";

    /// <summary>true: die Quelle liegt im Netz; der Hub schickt ihr keine Anfrage (Vertrag 0008, Regel 20).</summary>
    public static bool IsNetwork(ModelSource source) => source.Scope == SourceScopes.Network;

    /// <summary>
    /// Welche Sprache jede CLI braucht (Vertrag 0004, Bindung je CLI, Befund B1 bis B6). AGY lässt sich an
    /// keine lokale Quelle binden.
    /// </summary>
    private static readonly (string Cli, string? Api)[] Clis =
    [
        ("Claude Code", SourceApis.Anthropic),
        ("Codex", SourceApis.OpenAiResponses),
        ("OpenCode", SourceApis.OpenAiChat),
        ("AGY", null),
    ];

    /// <summary>Der Name einer Art; eine unbekannte heißt, wie der Dienst sie nennt.</summary>
    public static string KindName(string kind) => Kinds.FirstOrDefault(k => k.Id == kind)?.Name ?? kind;

    public static Tone ToneOf(SourceState state) => state switch
    {
        SourceState.Running => Tone.Done,
        SourceState.Starting => Tone.Working,
        SourceState.Failed => Tone.Failed,
        _ => Tone.Idle,
    };

    public static string State(SourceState state) => state switch
    {
        SourceState.Running => "läuft",
        SourceState.Starting => "startet",
        SourceState.Stopped => "gestoppt",
        SourceState.Failed => "gescheitert",
        _ => "noch nicht gefragt",
    };

    /// <summary>
    /// Der Zustand einer Quelle. Eine im Netz fragt der Hub nie: sie heißt „im Netz", nicht „noch nicht
    /// gefragt", als käme die Antwort noch.
    /// </summary>
    public static string State(ModelSource source) => IsNetwork(source) ? "im Netz" : State(source.State);

    /// <summary>Art und Fassung, etwa „Ollama 0.40.13"; ohne Fassung nur die Art.</summary>
    public static string KindAndVersion(ModelSource source) =>
        string.IsNullOrWhiteSpace(source.Version) ? KindName(source.Kind) : $"{KindName(source.Kind)} {source.Version}";

    /// <summary>„kein Modell", „1 Modell", „3 Modelle".</summary>
    public static string ModelCount(int count) => count switch
    {
        <= 0 => "kein Modell",
        1 => "1 Modell",
        _ => string.Create(CultureInfo.InvariantCulture, $"{count} Modelle"),
    };

    /// <summary>Die Zeile unter dem Namen in der Liste: Art, Fassung, Zahl der Modelle, Einschränkung.</summary>
    public static string ListLine(ModelSource source)
    {
        var parts = new List<string> { KindAndVersion(source) };
        if (source.State == SourceState.Running)
        {
            parts.Add(ModelCount(source.Models.Count));
        }

        if (!source.ToolCalls)
        {
            parts.Add("ohne Werkzeugaufrufe");
        }

        return string.Join(" · ", parts);
    }

    /// <summary>Eine Größe, wie man sie sagt: „18,6 GB", „640 MB"; ein Strich ohne Angabe.</summary>
    public static string Size(long? bytes)
    {
        const double Mega = 1_000_000;
        const double Giga = 1_000_000_000;
        return bytes switch
        {
            null or <= 0 => "–",
            < 1_000_000 => "unter 1 MB",
            < 1_000_000_000 => string.Create(CultureInfo.InvariantCulture, $"{Math.Round(bytes.Value / Mega)} MB"),
            _ => (bytes.Value / Giga).ToString("0.0", CultureInfo.InvariantCulture).Replace('.', ',') + " GB",
        };
    }

    /// <summary>Die Tabelle der Modelle: erst die auf diesem Rechner, dann die weitergereichten, je nach Namen.</summary>
    public static IReadOnlyList<ModelLine> Models(ModelSource source) =>
    [
        .. source.Models
            .OrderBy(m => m.Remote)
            .ThenBy(m => m.Name, StringComparer.OrdinalIgnoreCase)
            .Select(m => new ModelLine(
                m.Name,
                m.Remote ? $"über {KindName(source.Kind)} im Netz" : "auf diesem Rechner",
                m.Remote,
                m.Loaded && !m.Remote ? "geladen" : "–",
                m.Loaded && !m.Remote,

                // Ein weitergereichtes Modell liegt nicht hier; was die Quelle dazu als Größe nennt, ist nur der Verweis.
                m.Remote ? "–" : Size(m.SizeBytes))),
    ];

    /// <summary>Warum die Tabelle der Modelle leer ist; null, wenn sie Zeilen hat.</summary>
    public static string? NoModels(ModelSource source) =>
        source.Models.Count > 0 ? null
        : IsNetwork(source) ? "Im Netz fragt der Hub nicht nach Modellen. Den Namen des Modells trägst du im Profil ein."
        : source.State == SourceState.Running && source.Kind == SourceRules.CompatibleKind
            ? "Die Quelle antwortet und nennt dem Hub kein Modell. Den Namen des Modells trägst du im Profil ein."
        : source.State == SourceState.Running ? "Die Quelle läuft und nennt kein Modell."
        : "Modelle nennt die Quelle erst, wenn sie läuft.";

    /// <summary>
    /// Welche CLI mit der Quelle kann, und woran es bei den anderen liegt. Claude Code hängt
    /// <c>/v1/messages</c> selbst an: der Grundpfad einer „kompatiblen" Quelle muss dafür auf <c>/v1</c> enden
    /// (Vertrag 0008, N61).
    /// </summary>
    public static IReadOnlyList<UseLine> UsableWith(ModelSource source) =>
    [
        .. Clis.Select(cli => cli.Api is not { } api
            ? new UseLine(cli.Cli, IsNetwork(source) ? "lässt sich an keine Quelle binden" : "lässt sich an keine lokale Quelle binden", Usable: false)
            : !source.Apis.Contains(api)
                ? new UseLine(cli.Cli, $"braucht {ApiName(api)}; das spricht diese Quelle nicht", Usable: false)
            : BasePathBlock(source, api) is { } block ? new UseLine(cli.Cli, block, Usable: false)
            : new UseLine(cli.Cli, $"spricht {ApiName(api)}", Usable: true)),
    ];

    /// <summary>
    /// Warum eine CLI, die Anthropic Messages spricht, mit dem Grundpfad dieser Quelle nicht kann; sonst null.
    /// Die Bindung hängt <c>/v1/messages</c> selbst an die Adresse (Vertrag 0008, N61).
    /// </summary>
    public static string? BasePathBlock(ModelSource source, string api) =>
        api == SourceApis.Anthropic && source.BasePath is { } basePath
        && !basePath.EndsWith(SourceRules.DefaultBasePath, StringComparison.Ordinal)
            ? $"hängt /v1/messages selbst an: der Grundpfad muss auf /v1 enden, er ist {basePath}"
            : null;

    /// <summary>
    /// Der Abschnitt „Verbindung" einer „kompatiblen" Quelle: wohin die Aufrufe gehen, was sie spricht und
    /// welche Variable den Schlüssel trägt. Leer bei den anderen Arten. Den Wert des Schlüssels kennt der Hub
    /// nicht und zeigt ihn nie (Vertrag 0008, Regel 23).
    /// </summary>
    public static IReadOnlyList<FactLine> Connection(ModelSource source)
    {
        if (source.Kind != SourceRules.CompatibleKind)
        {
            return [];
        }

        var basePath = source.BasePath ?? SourceRules.DefaultBasePath;
        return
        [
            new FactLine("Liegt", IsNetwork(source)
                ? "im Netz: der Hub schickt dieser Quelle keine Anfrage; ob sie antwortet, zeigt erst die Sitzung"
                : "auf diesem Rechner: der Hub fragt nur ihre Liste der Modelle, ohne Schlüssel"),
            new FactLine("Aufrufe an", SourceRules.BaseUrl(source.Endpoint, basePath), Mono: true),
            new FactLine("Sprachen", source.Apis.Count == 0 ? "keine genannt" : string.Join(", ", source.Apis.Select(ApiName))),
            new FactLine("Schlüssel", source.KeyVariable is { } variable
                ? $"aus der Variable {variable}; ihren Wert setzt du selbst, bevor der Dienst startet, und der Hub speichert ihn nicht"
                : "keiner: die Quelle wird ohne Schlüssel angesprochen"),
        ];
    }

    public static string ApiName(string api) => api switch
    {
        SourceApis.Anthropic => "Anthropic Messages",
        SourceApis.OpenAiChat => "OpenAI Chat",
        SourceApis.OpenAiResponses => "OpenAI Responses",
        _ => api,
    };

    /// <summary>Was sich tun lässt (Vertrag 0004, E2 a und N18 bis N20), mit dem Grund für das Gesperrte.</summary>
    public static SourceActions Actions(ModelSource source)
    {
        if (IsNetwork(source))
        {
            return new SourceActions(CanStart: false, CanStop: false, CanRemove: true, CanChangeStart: true, NetworkControl);
        }

        var busy = source.State is SourceState.Running or SourceState.Starting;
        var why = source.Managed
            ? "Der Hub hat diese Quelle gestartet: Adresse, Programm und Argumente ändern oder die Quelle entfernen geht erst nach dem Stoppen."
            : busy ? "Stoppen geht nur bei Quellen, die der Hub gestartet hat."
            : source.Program is null ? "Kein Programm eingetragen: der Hub zeigt die Quelle, kann sie aber nicht starten."
            : null;
        return new SourceActions(
            CanStart: source.Program is not null && !busy,
            CanStop: source.Managed,
            CanRemove: !source.Managed,
            CanChangeStart: !source.Managed,
            why);
    }

    /// <summary>Wann der Dienst die Quelle zuletzt gefragt hat, wie man es sagt.</summary>
    public static string Asked(DateTimeOffset? checkedAt, DateTimeOffset now)
    {
        if (checkedAt is not { } at)
        {
            return "Noch nicht gefragt.";
        }

        var elapsed = now - at;
        if (elapsed < TimeSpan.FromSeconds(2))
        {
            return "Zuletzt gefragt gerade eben.";
        }

        return elapsed < TimeSpan.FromMinutes(1)
            ? string.Create(CultureInfo.InvariantCulture, $"Zuletzt gefragt vor {(int)elapsed.TotalSeconds} s.")
            : $"Zuletzt gefragt vor {Labels.Elapsed(elapsed)}.";
    }

    /// <summary>Die Argumente aus dem Eingabefeld: eines je Zeile, damit ein Argument Leerzeichen tragen darf.</summary>
    public static IReadOnlyList<string> ParseArguments(string? text) =>
    [
        .. (text ?? string.Empty)
            .Split('\n')
            .Select(line => line.Trim())
            .Where(line => line.Length > 0),
    ];

    public static string ArgumentsText(IReadOnlyList<string> arguments) => string.Join(Environment.NewLine, arguments);

    /// <summary>Programm und Argumente in einer Zeile, zum Lesen; Argumente mit Leerzeichen in Anführungszeichen.</summary>
    public static string? CommandLine(ModelSource source) =>
        source.Program is not { } program
            ? null
            : string.Join(' ', new[] { program }.Concat(source.Arguments).Select(part => part.Contains(' ') ? $"\"{part}\"" : part));

    /// <summary>
    /// Was an einer Eingabe nicht taugt, bevor sie zum Dienst geht; null, wenn sie hinausdarf. Der Dienst
    /// prüft alles noch einmal und dazu, was nur er wissen kann (ob es das Programm gibt, ob die Adresse frei ist).
    /// </summary>
    public static string? Problem(SourceDraft draft)
    {
        if (string.IsNullOrWhiteSpace(draft.Name))
        {
            return "Der Name fehlt.";
        }

        if (draft.Compatible)
        {
            if (CompatibleProblem(draft) is { } wrong)
            {
                return wrong;
            }
        }
        else if (SourceRules.NormalizeEndpoint(draft.Endpoint, out var problem) is null)
        {
            return problem;
        }

        if (draft.Program is null && draft.Arguments.Count > 0)
        {
            return "Argumente ohne Programm: entweder das Programm nennen oder die Argumente leeren.";
        }

        return SourceRules.FindSecretArgument(draft.Arguments) is { } secret
            ? $"Das Argument {secret} trägt einen Zugang; der Hub speichert keine Zugangsdaten."
            : null;
    }

    /// <summary>Was an den Angaben einer „kompatiblen" Quelle nicht taugt (Vertrag 0008, Regeln 19 und 23).</summary>
    private static string? CompatibleProblem(SourceDraft draft)
    {
        if (SourceRules.NormalizeCompatibleEndpoint(draft.Endpoint, out var problem) is not { } endpoint)
        {
            return problem;
        }

        if (SourceRules.NormalizeBasePath(draft.BasePath, out problem) is null)
        {
            return problem;
        }

        if (SourceRules.ApisProblem(draft.Apis ?? []) is not null)
        {
            return "Wähle mindestens eine Sprache: der Hub rät nicht, was die Quelle spricht.";
        }

        if (draft.KeyVariable is { } variable && SourceRules.KeyVariableProblem(variable) is { } wrong)
        {
            return wrong;
        }

        return SourceRules.ScopeOf(endpoint) == SourceScopes.Network && (draft.Program is not null || draft.Arguments.Count > 0)
            ? "Eine Quelle im Netz hat kein Programm: der Hub startet sie nicht."
            : null;
    }

    /// <summary>source.add aus der Eingabe. Die Felder von „kompatibel" gehen nur bei dieser Art mit.</summary>
    public static SourceAddParams Create(SourceDraft draft) => draft.Compatible
        ? new SourceAddParams(
            draft.Kind,
            draft.Name,
            draft.Endpoint,
            draft.Program,
            draft.Arguments,
            string.IsNullOrWhiteSpace(draft.BasePath) ? null : draft.BasePath,
            draft.KeyVariable,
            draft.Apis ?? [],
            draft.ToolCalls)
        : new SourceAddParams(draft.Kind, draft.Name, draft.Endpoint, draft.Program, draft.Arguments);

    /// <summary>
    /// source.update: nur was sich geändert hat. Solange der Hub die Quelle gestartet hat, nimmt er an
    /// Adresse, Programm und Argumenten nichts an (N18), und ein Name allein muss trotzdem gehen. Ein leeres
    /// Programm heißt „entfernen" (N17), eine leere Schlüsselvariable „ohne Schlüssel".
    /// </summary>
    public static SourceUpdateParams Changes(ModelSource source, SourceDraft draft)
    {
        var changes = new SourceUpdateParams(
            source.Id,
            Name: draft.Name == source.Name ? null : draft.Name,
            Endpoint: draft.Endpoint == source.Endpoint ? null : draft.Endpoint,
            Program: draft.Program == source.Program ? null : draft.Program ?? string.Empty,
            Arguments: draft.Arguments.SequenceEqual(source.Arguments) ? null : draft.Arguments);
        if (!draft.Compatible)
        {
            return changes;
        }

        var basePath = string.IsNullOrWhiteSpace(draft.BasePath) ? SourceRules.DefaultBasePath : draft.BasePath;
        var apis = draft.Apis ?? [];
        return changes with
        {
            BasePath = basePath == (source.BasePath ?? SourceRules.DefaultBasePath) ? null : basePath,
            KeyVariable = draft.KeyVariable == source.KeyVariable ? null : draft.KeyVariable ?? string.Empty,
            Apis = apis.Count == source.Apis.Count && apis.All(source.Apis.Contains) ? null : apis,
            ToolCalls = draft.ToolCalls == source.ToolCalls ? null : draft.ToolCalls,
        };
    }
}
