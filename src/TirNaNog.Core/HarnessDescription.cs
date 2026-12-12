using System.Text;
using System.Text.Json;

namespace TirNaNog.Core;

/// <summary>
/// Eine CLI ohne eigenen Adapter, wie eine Beschreibung sie nennt (Vertrag 0008, Teil A). Geprüft ist sie,
/// wenn sie aus <see cref="HarnessDescriptionRules.Parse"/> kommt.
/// </summary>
/// <param name="Homepage">Die Seite der CLI, immer https; sonst null.</param>
/// <param name="Program">Name, wie die Shell ihn fände, oder voller Pfad; nie mit Argumenten.</param>
/// <param name="ResumeArguments">Setzt die letzte Unterhaltung im Ordner fort; null: die CLI kann das nicht.</param>
/// <param name="ModelArguments">Der eigene Schalter für ein Modell, mit <c>{model}</c>; null: keiner.</param>
/// <param name="Source">Wie die CLI auf eine Quelle zeigt; null: gar nicht.</param>
/// <param name="KeyVariables">Schlüsselvariablen, die diese CLI über die des Abo-Schutzes hinaus liest.</param>
/// <param name="Skills">Ordner, aus denen sie Skills des Nutzers liest.</param>
/// <param name="UpdateArguments">Der eigene Befehl zum Aktualisieren; null: keiner.</param>
/// <param name="UninstallArguments">Der eigene Befehl zum Entfernen; null: keiner.</param>
public sealed record HarnessDescription(
    string Id,
    string Name,
    string? Homepage,
    string Program,
    IReadOnlyList<string> VersionArguments,
    IReadOnlyList<string> LaunchArguments,
    IReadOnlyList<string>? ResumeArguments,
    IReadOnlyList<string>? ModelArguments,
    DescribedSource? Source,
    IReadOnlyList<string> KeyVariables,
    IReadOnlyList<string> Skills,
    IReadOnlyList<DescribedWay> Install,
    IReadOnlyList<string>? UpdateArguments,
    IReadOnlyList<string>? UninstallArguments);

/// <summary>Wie eine beschriebene CLI auf eine Quelle zeigt.</summary>
/// <param name="Api">Eine der Sprachen aus <see cref="SourceApis"/>.</param>
/// <param name="Environment">Name und Wert; ein Wert kann Platzhalter tragen, <c>{key}</c> nur als ganzer Wert.</param>
public sealed record DescribedSource(
    string Api,
    IReadOnlyList<string> Arguments,
    IReadOnlyDictionary<string, string> Environment);

/// <summary>Ein Installationsweg, wie die Beschreibung ihn nennt; ob er taugt, prüft die Verwaltung (Teil B).</summary>
public sealed record DescribedWay(string Way, string Package);

/// <summary>
/// Was das Lesen einer Beschreibung ergibt. Ist sie ungültig, ist <paramref name="Description"/> null und
/// <paramref name="Problem"/> nennt den Grund; <paramref name="Id"/> und <paramref name="Name"/> stehen
/// trotzdem da, soweit sie zur Form passen, damit die CLI mit ihrem Grund in der Liste stehen kann.
/// </summary>
public sealed record DescriptionReading(HarnessDescription? Description, string? Id, string? Name, string? Problem);

/// <summary>
/// Die Prüfung einer Beschreibung ohne Ein- und Ausgabe (Vertrag 0008, Regeln 1 und 3). Was hier abgelehnt
/// wird, benutzt der Hub nicht: nichts daraus wird gestartet.
/// </summary>
public static class HarnessDescriptionRules
{
    /// <summary>Die einzige Fassung des Formats.</summary>
    public const int Schema = 1;

    /// <summary>Größte Beschreibung in Bytes (UTF-8).</summary>
    public const int MaxBytes = 64 * 1024;

    public const int MaxIdLength = 24;

    public const int MaxNameLength = 40;

    public const int MaxProgramName = 64;

    public const int MaxPathLength = 260;

    /// <summary>
    /// So viele Schlüsselvariablen nennt eine Beschreibung höchstens. CLIs, die viele Anbieter kennen, lesen
    /// je Anbieter eine; fehlte eine in der Liste, bliebe sie in der Umgebung der Sitzung (Vertrag 0008, N86).
    /// </summary>
    public const int MaxKeyVariables = 64;

    public const int MaxSkillFolders = 8;

    public const int MaxWays = 8;

    public const string ModelPlaceholder = "{model}";

    public const string EndpointPlaceholder = "{endpoint}";

    public const string BasePlaceholder = "{base}";

    public const string KeyPlaceholder = "{key}";

    /// <summary>Was an der Stelle von <c>{key}</c> steht, wenn die Quelle keinen Schlüssel hat.</summary>
    public const string NoKey = "tirnanog";

    /// <summary>Kennungen der Adapter im Code; keine Beschreibung kann eine davon tragen (Regel 1).</summary>
    public static IReadOnlyList<string> BuiltInIds { get; } = ["claude", "codex", "opencode", "agy", "generic"];

    private static readonly string[] NoPlaceholders = [];

    private static readonly string[] ModelOnly = [ModelPlaceholder];

    private static readonly string[] SourceArgumentPlaceholders = [ModelPlaceholder, EndpointPlaceholder, BasePlaceholder];

    private static readonly string[] SourceValuePlaceholders =
        [ModelPlaceholder, EndpointPlaceholder, BasePlaceholder, KeyPlaceholder];

    private static readonly JsonDocumentOptions Strict = new() { MaxDepth = 16 };

    /// <summary>Kleinbuchstaben, Ziffern und Bindestrich, 1 bis <see cref="MaxIdLength"/> Zeichen.</summary>
    public static bool IsId(string? id)
    {
        if (id is not { Length: >= 1 and <= MaxIdLength })
        {
            return false;
        }

        foreach (var c in id)
        {
            if (c is not ((>= 'a' and <= 'z') or (>= '0' and <= '9') or '-'))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>
    /// Ein Programmname aus Buchstaben, Ziffern, Punkt, Unterstrich und Bindestrich, oder ein voller Pfad.
    /// Ein Pfad darf Leerzeichen enthalten, aber keine Anführungszeichen und nichts, womit eine Shell etwas
    /// anhängt oder umleitet.
    /// </summary>
    public static bool IsProgram(string? program)
    {
        if (string.IsNullOrEmpty(program))
        {
            return false;
        }

        if (IsFullPath(program))
        {
            return program.Length <= MaxPathLength
                && !char.IsWhiteSpace(program[^1])
                && !program.Any(c => char.IsControl(c) || c is '"' or '\'' or '<' or '>' or '|' or '*' or '?' or '&' or ';' or '`' or '$');
        }

        return program.Length <= MaxProgramName
            && program.All(c => char.IsAsciiLetterOrDigit(c) || c is '.' or '_' or '-')
            && program.Any(char.IsAsciiLetterOrDigit);
    }

    /// <summary>
    /// Liest und prüft eine Beschreibung. Unbekannte Felder werden ignoriert; fehlt ein Feld, das nicht
    /// Pflicht ist, gilt seine Vorgabe (<c>version</c>: <c>--version</c>, alles andere leer oder null).
    /// </summary>
    public static DescriptionReading Parse(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return Invalid("Die Beschreibung ist leer.");
        }

        if (Encoding.UTF8.GetByteCount(text) > MaxBytes)
        {
            return Invalid($"Die Beschreibung ist größer als {MaxBytes / 1024} KiB.");
        }

        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(text, Strict);
        }
        catch (JsonException)
        {
            return Invalid("Die Beschreibung ist kein gültiges JSON.");
        }

        using (document)
        {
            return document.RootElement.ValueKind == JsonValueKind.Object
                ? Read(document.RootElement)
                : Invalid("Die Beschreibung ist kein JSON-Objekt.");
        }
    }

    /// <summary>
    /// Setzt die Platzhalter eines Arguments oder Werts ein. <paramref name="values"/> nennt je Platzhalter
    /// (mit Klammern) seinen Wert; ein Platzhalter ohne Wert bleibt stehen.
    /// </summary>
    public static string Fill(string text, IReadOnlyDictionary<string, string> values)
    {
        if (!text.Contains('{', StringComparison.Ordinal))
        {
            return text;
        }

        var filled = new StringBuilder(text.Length + 32);
        var at = 0;
        foreach (var (start, length) in Placeholders(text))
        {
            filled.Append(text, at, start - at);
            var name = text.Substring(start, length);
            filled.Append(values.TryGetValue(name, out var value) ? value : name);
            at = start + length;
        }

        return filled.Append(text, at, text.Length - at).ToString();
    }

    /// <summary>
    /// Prüft noch einmal, was aus einer Beschreibung gestartet würde: Kennung, Programm und jede
    /// Argumentliste. Eine Beschreibung aus <see cref="Parse"/> besteht das immer; die Prüfung steht für
    /// die, die jemand von Hand zusammensetzt. Liefert den Grund, sonst null.
    /// </summary>
    public static string? StartProblem(HarnessDescription description)
    {
        if (!IsId(description.Id) || BuiltInIds.Contains(description.Id, StringComparer.Ordinal))
        {
            return $"„{Clip(description.Id)}“ ist keine Kennung einer beschriebenen CLI.";
        }

        if (!IsProgram(description.Program))
        {
            return "Das Programm ist kein Name und kein voller Pfad.";
        }

        IReadOnlyList<string>?[] lists =
        [
            description.VersionArguments,
            description.LaunchArguments,
            description.ResumeArguments,
            description.ModelArguments,
            description.Source?.Arguments,
            description.UpdateArguments,
            description.UninstallArguments,
        ];
        foreach (var list in lists)
        {
            if (list is not null && ArgumentProblem(list) is { } problem)
            {
                return problem;
            }
        }

        return VersionProblem(description.VersionArguments);
    }

    /// <summary>
    /// Prüft den Namen eines Modells für eine beschriebene CLI: wie bei jedem Profil, und dazu darf er nicht
    /// wie ein Headless-Unterbefehl heißen. Eine Beschreibung kann das Modell als bloßes Argument nennen,
    /// und dann läse die CLI einen solchen Namen als Befehl.
    /// </summary>
    public static string? ModelProblem(string model)
    {
        if (ProfileRules.ModelProblem(model) is { } problem)
        {
            return problem;
        }

        return SubscriptionGuard.HeadlessCommands.Contains(model, StringComparer.Ordinal)
            ? $"„{model}“ heißt wie ein Befehl, der eine CLI ohne Terminal startet; als Name eines Modells geht das hier nicht."
            : null;
    }

    /// <summary>true, wenn der Text genau der Platzhalter für den Schlüssel ist.</summary>
    public static bool IsKeyValue(string value) => string.Equals(value, KeyPlaceholder, StringComparison.Ordinal);

    private static DescriptionReading Read(JsonElement root)
    {
        var id = Text(root, "id");
        var name = Text(root, "name")?.Trim();
        var shownId = IsId(id) ? id : null;
        var shownName = IsName(name) ? name : null;

        DescriptionReading Fail(string problem) => new(null, shownId, shownName, problem);

        if (!root.TryGetProperty("schema", out var schema)
            || schema.ValueKind != JsonValueKind.Number
            || !schema.TryGetInt32(out var version)
            || version != Schema)
        {
            return Fail($"schema: nur die Fassung {Schema} wird gelesen.");
        }

        if (shownId is null)
        {
            return Fail($"id: Kleinbuchstaben, Ziffern und Bindestrich, 1 bis {MaxIdLength} Zeichen.");
        }

        if (BuiltInIds.Contains(shownId, StringComparer.Ordinal))
        {
            return Fail($"id: „{shownId}“ ist eine eingebaute CLI; eine Beschreibung kann sie nicht ersetzen.");
        }

        if (shownName is null)
        {
            return Fail($"name: 1 bis {MaxNameLength} Zeichen in einer Zeile.");
        }

        if (!Optional(root, "homepage", JsonValueKind.String, out var homepageElement))
        {
            return Fail("homepage: eine Adresse als Text oder null.");
        }

        var homepage = homepageElement?.GetString();
        if (homepage is not null && !IsHomepage(homepage))
        {
            return Fail("homepage: eine https-Adresse ohne Benutzerangabe.");
        }

        var program = Text(root, "program");
        if (!IsProgram(program))
        {
            return Fail("program: ein Programmname aus Buchstaben, Ziffern, Punkt, Unterstrich und Bindestrich "
                + "oder ein voller Pfad, ohne Argumente.");
        }

        if (!Command(root, "version", NoPlaceholders, out var versionArguments, out var problem))
        {
            return Fail(problem);
        }

        if (versionArguments is not null && VersionProblem(versionArguments) is { } versionProblem)
        {
            return Fail($"version.arguments: {versionProblem}");
        }

        if (!Command(root, "launch", NoPlaceholders, out var launch, out problem, allowEmpty: true))
        {
            return Fail(problem);
        }

        if (!Command(root, "resume", NoPlaceholders, out var resume, out problem))
        {
            return Fail(problem);
        }

        if (!Command(root, "model", ModelOnly, out var model, out problem))
        {
            return Fail(problem);
        }

        if (model is not null && !model.Any(a => a.Contains(ModelPlaceholder, StringComparison.Ordinal)))
        {
            return Fail($"model.arguments: ohne {ModelPlaceholder} bekäme die CLI kein Modell genannt.");
        }

        if (!Source(root, out var source, out problem))
        {
            return Fail(problem);
        }

        if (!Strings(root, "keyVariables", MaxKeyVariables, out var keyVariables, out problem))
        {
            return Fail(problem);
        }

        foreach (var variable in keyVariables)
        {
            if (!IsVariableName(variable) || variable.StartsWith(ProfileRules.HubPrefix, StringComparison.OrdinalIgnoreCase))
            {
                return Fail($"keyVariables: „{Clip(variable)}“ ist kein Name einer Variablen, die eine CLI liest.");
            }
        }

        if (!Strings(root, "skills", MaxSkillFolders, out var skills, out problem))
        {
            return Fail(problem);
        }

        foreach (var folder in skills)
        {
            if (!IsSkillFolder(folder))
            {
                return Fail($"skills: „{Clip(folder)}“ ist kein Ordner; erwartet wird ~/… oder ein voller Pfad.");
            }
        }

        if (!Ways(root, out var install, out problem))
        {
            return Fail(problem);
        }

        if (!Command(root, "update", NoPlaceholders, out var update, out problem))
        {
            return Fail(problem);
        }

        if (!Command(root, "uninstall", NoPlaceholders, out var uninstall, out problem))
        {
            return Fail(problem);
        }

        var description = new HarnessDescription(
            shownId,
            shownName,
            homepage,
            program!,
            versionArguments ?? ["--version"],
            launch ?? [],
            resume,
            model,
            source,
            keyVariables,
            skills,
            install,
            update,
            uninstall);
        return new DescriptionReading(description, shownId, shownName, null);
    }

    /// <summary>
    /// Liest <c>{ "arguments": [...] }</c> unter <paramref name="field"/>. Fehlt das Feld oder ist es null,
    /// ist das Ergebnis null und gültig. Eine leere Liste gilt nur für <c>launch</c>: jeder andere Befehl
    /// ohne Argument wäre der bloße Start der CLI.
    /// </summary>
    private static bool Command(
        JsonElement root,
        string field,
        IReadOnlyList<string> placeholders,
        out IReadOnlyList<string>? arguments,
        out string problem,
        bool allowEmpty = false)
    {
        arguments = null;
        problem = string.Empty;
        if (!Optional(root, field, JsonValueKind.Object, out var element))
        {
            problem = $"{field}: ein Objekt mit „arguments“ oder null.";
            return false;
        }

        if (element is not { } body)
        {
            return true;
        }

        return Arguments(body, field + ".arguments", placeholders, allowEmpty, out arguments, out problem);
    }

    private static bool Arguments(
        JsonElement body,
        string field,
        IReadOnlyList<string> placeholders,
        bool allowEmpty,
        out IReadOnlyList<string>? arguments,
        out string problem)
    {
        arguments = null;
        if (!Strings(body, "arguments", ProfileRules.MaxArguments, out var list, out problem, field))
        {
            return false;
        }

        if (list.Count == 0 && !allowEmpty)
        {
            problem = $"{field}: mindestens ein Argument; ohne eines wäre der Befehl der bloße Start der CLI.";
            return false;
        }

        if (ArgumentProblem(list) is { } forbidden)
        {
            problem = $"{field}: {forbidden}";
            return false;
        }

        foreach (var argument in list)
        {
            if (PlaceholderProblem(argument, placeholders) is { } wrong)
            {
                problem = $"{field}: {wrong}";
                return false;
            }
        }

        arguments = list;
        return true;
    }

    private static bool Source(JsonElement root, out DescribedSource? source, out string problem)
    {
        source = null;
        problem = string.Empty;
        if (!Optional(root, "source", JsonValueKind.Object, out var element))
        {
            problem = "source: ein Objekt oder null.";
            return false;
        }

        if (element is not { } body)
        {
            return true;
        }

        var api = Text(body, "api");
        if (api is not (SourceApis.Anthropic or SourceApis.OpenAiChat or SourceApis.OpenAiResponses))
        {
            problem = $"source.api: {SourceApis.Anthropic}, {SourceApis.OpenAiChat} oder {SourceApis.OpenAiResponses}.";
            return false;
        }

        IReadOnlyList<string>? arguments = [];
        if (body.TryGetProperty("arguments", out var given) && given.ValueKind != JsonValueKind.Null
            && !Arguments(body, "source.arguments", SourceArgumentPlaceholders, allowEmpty: true, out arguments, out problem))
        {
            return false;
        }

        var environment = new Dictionary<string, string>(StringComparer.Ordinal);
        if (!Optional(body, "environment", JsonValueKind.Object, out var variables))
        {
            problem = "source.environment: ein Objekt aus Name und Wert oder null.";
            return false;
        }

        if (variables is { } set)
        {
            foreach (var entry in set.EnumerateObject())
            {
                if (EnvironmentProblem(entry) is { } wrong)
                {
                    problem = $"source.environment: {wrong}";
                    return false;
                }

                environment[entry.Name] = entry.Value.GetString()!;
            }

            if (environment.Count > ProfileRules.MaxVariables)
            {
                problem = $"source.environment: mehr als {ProfileRules.MaxVariables} Variablen.";
                return false;
            }
        }

        source = new DescribedSource(api, arguments ?? [], environment);
        return true;
    }

    private static string? EnvironmentProblem(JsonProperty entry)
    {
        var name = entry.Name;
        if (!IsVariableName(name))
        {
            return $"„{Clip(name)}“ ist kein Name einer Variablen.";
        }

        if (name.StartsWith(ProfileRules.HubPrefix, StringComparison.OrdinalIgnoreCase))
        {
            return $"{name} setzt der Hub selbst.";
        }

        if (entry.Value.ValueKind != JsonValueKind.String)
        {
            return $"der Wert von {name} ist kein Text.";
        }

        var value = entry.Value.GetString()!;
        if (value.Length > ProfileRules.MaxTextLength || value.Any(char.IsControl))
        {
            return $"der Wert von {name} ist länger als {ProfileRules.MaxTextLength} Zeichen oder enthält Steuerzeichen.";
        }

        // In einer Beschreibung steht nie ein Schlüssel: wo einer hingehört, steht genau der Platzhalter.
        if (ProfileRules.IsSecretName(name) && !IsKeyValue(value))
        {
            return $"{name} sieht nach Zugangsdaten aus; als Wert geht nur {KeyPlaceholder}.";
        }

        // Der Schlüssel steht nie neben anderem Text: sonst läge er in einem Wert, den niemand als geheim erkennt.
        if (!IsKeyValue(value) && value.Contains(KeyPlaceholder, StringComparison.Ordinal))
        {
            return $"{KeyPlaceholder} steht nur allein als ganzer Wert, bei {name} steht mehr.";
        }

        return PlaceholderProblem(value, SourceValuePlaceholders) is { } wrong ? $"{name}: {wrong}" : null;
    }

    private static bool Ways(JsonElement root, out IReadOnlyList<DescribedWay> ways, out string problem)
    {
        ways = [];
        problem = string.Empty;
        if (!Optional(root, "install", JsonValueKind.Array, out var element))
        {
            problem = "install: eine Liste von Wegen oder null.";
            return false;
        }

        if (element is not { } list)
        {
            return true;
        }

        var read = new List<DescribedWay>();
        foreach (var entry in list.EnumerateArray())
        {
            var way = entry.ValueKind == JsonValueKind.Object ? Text(entry, "way") : null;
            var package = entry.ValueKind == JsonValueKind.Object ? Text(entry, "package") : null;
            if (string.IsNullOrEmpty(way) || way.Length > 16 || !way.All(char.IsAsciiLetterLower)
                || string.IsNullOrEmpty(package) || package.Length > 214
                || package.Any(c => char.IsControl(c) || char.IsWhiteSpace(c)))
            {
                problem = "install: je Eintrag „way“ (Kleinbuchstaben) und „package“ (ein Name ohne Leerraum).";
                return false;
            }

            read.Add(new DescribedWay(way, package));
            if (read.Count > MaxWays)
            {
                problem = $"install: mehr als {MaxWays} Wege.";
                return false;
            }
        }

        ways = read;
        return true;
    }

    /// <summary>
    /// Prüft eine Argumentliste einer Beschreibung: kein Headless-Schalter und kein Headless-Unterbefehl, kein
    /// Anfangstext und kein Schalter, der die Zustimmung des Nutzers überspringt – dieselben Listen wie für
    /// Profile. Anders als dort darf eine Beschreibung ein Modell und eine Konfiguration nennen: dafür ist
    /// sie da. Liefert den Grund für das erste Argument, das nicht geht, sonst null.
    /// </summary>
    public static string? ArgumentProblem(IReadOnlyList<string> arguments)
    {
        for (var i = 0; i < arguments.Count; i++)
        {
            var argument = arguments[i];
            if (string.IsNullOrWhiteSpace(argument))
            {
                return "ein Argument ist leer.";
            }

            if (argument.Length > ProfileRules.MaxTextLength || argument.Any(char.IsControl))
            {
                return $"ein Argument ist länger als {ProfileRules.MaxTextLength} Zeichen oder enthält Steuerzeichen.";
            }

            if (!argument.StartsWith('-'))
            {
                if (SubscriptionGuard.HeadlessCommands.Contains(argument, StringComparer.Ordinal))
                {
                    return $"{argument} startet eine CLI ohne Terminal. Tír na nÓg tippt, es ruft nicht auf.";
                }

                continue;
            }

            var cut = argument.IndexOf('=', StringComparison.Ordinal);
            var name = cut < 0 ? argument : argument[..cut];
            var value = cut >= 0 ? argument[(cut + 1)..] : (i + 1 < arguments.Count ? arguments[i + 1] : null);

            if (SubscriptionGuard.HeadlessSwitches.Contains(name, StringComparer.Ordinal))
            {
                return $"{name} startet eine CLI ohne Terminal. Tír na nÓg tippt, es ruft nicht auf.";
            }

            if (ProfileRules.PromptSwitches.Contains(name, StringComparer.Ordinal))
            {
                return $"{name} gibt einen Anfangstext mit; der ginge ohne Tastendruck als Zug ab.";
            }

            if (name.StartsWith(ProfileRules.DangerousPrefix, StringComparison.Ordinal)
                || ProfileRules.ConsentSwitches.Contains(name, StringComparer.Ordinal))
            {
                return $"{name} überspringt die Zustimmung des Nutzers.";
            }

            if (value is not null && ProfileRules.ConsentValues.Any(c => c.Switch == name && c.Value == value))
            {
                return $"{name} {value} überspringt die Zustimmung des Nutzers.";
            }

            // In einer Beschreibung steht nie ein Schlüssel, auch nicht hinter einem Schalter.
            if (SourceRules.FindSecretArgument([argument]) is { } secret)
            {
                return $"{secret} sieht nach Zugangsdaten aus; in den Argumenten einer Beschreibung steht kein Schlüssel.";
            }
        }

        return null;
    }

    /// <summary>Womit eine Frage nach der Fassung beginnt.</summary>
    public static IReadOnlyList<string> VersionWords { get; } = ["--version", "-version", "-v", "-V", "version"];

    /// <summary>
    /// Prüft die Frage nach der Fassung. Sie läuft ohne Rückfrage, sobald der Hub die CLI kennt, und darf
    /// deshalb nichts anderes sein als diese Frage: sie beginnt mit einem der <see cref="VersionWords"/>,
    /// danach kommen nur Schalter ohne Wert. Ein Unterbefehl oder ein Paketname käme so nie zur Ausführung.
    /// </summary>
    public static string? VersionProblem(IReadOnlyList<string> arguments)
    {
        if (arguments.Count == 0)
        {
            return "Ohne Argument wäre die Frage nach der Fassung ein Start.";
        }

        if (!VersionWords.Contains(arguments[0], StringComparer.Ordinal))
        {
            return $"die Frage nach der Fassung beginnt mit einem von {string.Join(", ", VersionWords)}; "
                + "sie läuft ohne Rückfrage und darf nichts anderes ausführen.";
        }

        foreach (var argument in arguments.Skip(1))
        {
            if (!argument.StartsWith('-') || argument.Contains('=', StringComparison.Ordinal))
            {
                return "nach dem ersten Argument der Frage nach der Fassung gehen nur Schalter ohne Wert.";
            }
        }

        return null;
    }

    /// <summary>Nennt den ersten Platzhalter in <paramref name="text"/>, der an dieser Stelle nicht geht.</summary>
    private static string? PlaceholderProblem(string text, IReadOnlyList<string> allowed)
    {
        foreach (var (start, length) in Placeholders(text))
        {
            var name = text.Substring(start, length);
            if (!SourceValuePlaceholders.Contains(name, StringComparer.Ordinal))
            {
                return $"{name} ist kein Platzhalter.";
            }

            if (!allowed.Contains(name, StringComparer.Ordinal))
            {
                return name == KeyPlaceholder
                    ? $"{name} steht nur in Werten von source.environment, nie in Argumenten: eine Befehlszeile können andere Prozesse lesen."
                    : $"{name} geht an dieser Stelle nicht.";
            }
        }

        return null;
    }

    /// <summary>Jede Folge aus geschweifter Klammer, Kleinbuchstaben und geschweifter Klammer: Anfang und Länge.</summary>
    private static List<(int Start, int Length)> Placeholders(string text)
    {
        var found = new List<(int, int)>();
        var at = 0;
        while (at < text.Length)
        {
            var open = text.IndexOf('{', at);
            if (open < 0)
            {
                break;
            }

            var end = open + 1;
            while (end < text.Length && char.IsAsciiLetterLower(text[end]))
            {
                end++;
            }

            if (end > open + 1 && end < text.Length && text[end] == '}')
            {
                found.Add((open, end - open + 1));
                at = end + 1;
            }
            else
            {
                at = open + 1;
            }
        }

        return found;
    }

    /// <summary>Liest eine Liste von Texten; fehlt sie oder ist sie null, ist sie leer.</summary>
    private static bool Strings(
        JsonElement body,
        string field,
        int most,
        out IReadOnlyList<string> values,
        out string problem,
        string? shown = null)
    {
        values = [];
        problem = string.Empty;
        shown ??= field;
        if (!Optional(body, field, JsonValueKind.Array, out var element))
        {
            problem = $"{shown}: eine Liste von Texten.";
            return false;
        }

        if (element is not { } list)
        {
            return true;
        }

        var read = new List<string>();
        foreach (var entry in list.EnumerateArray())
        {
            if (entry.ValueKind != JsonValueKind.String)
            {
                problem = $"{shown}: eine Liste von Texten.";
                return false;
            }

            read.Add(entry.GetString()!);
            if (read.Count > most)
            {
                problem = $"{shown}: mehr als {most} Einträge.";
                return false;
            }
        }

        values = read;
        return true;
    }

    /// <summary>
    /// Holt ein Feld, das fehlen oder null sein darf. false: es ist da, aber von anderer Art als erwartet.
    /// </summary>
    private static bool Optional(JsonElement body, string field, JsonValueKind kind, out JsonElement? element)
    {
        element = null;
        if (!body.TryGetProperty(field, out var value) || value.ValueKind == JsonValueKind.Null)
        {
            return true;
        }

        if (value.ValueKind != kind)
        {
            return false;
        }

        element = value;
        return true;
    }

    private static string? Text(JsonElement body, string field) =>
        body.TryGetProperty(field, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    private static bool IsName(string? name) =>
        name is { Length: >= 1 and <= MaxNameLength } && !name.Any(char.IsControl);

    private static bool IsHomepage(string address) =>
        address.Length <= 200
        && Uri.TryCreate(address, UriKind.Absolute, out var uri)
        && uri.Scheme == Uri.UriSchemeHttps
        && uri.UserInfo.Length == 0
        && uri.Host.Length > 0;

    /// <summary>Laufwerk mit Trenner, ein Netzpfad oder ein Pfad ab der Wurzel – auf jedem System gleich gelesen.</summary>
    private static bool IsFullPath(string path) =>
        (path.Length >= 3 && char.IsAsciiLetter(path[0]) && path[1] == ':' && path[2] is '\\' or '/')
        || path.StartsWith(@"\\", StringComparison.Ordinal)
        || path.StartsWith('/');

    private static bool IsSkillFolder(string folder) =>
        folder.Length is > 2 and <= MaxPathLength
        && !folder.Any(char.IsControl)
        && (folder.StartsWith("~/", StringComparison.Ordinal)
            || folder.StartsWith(@"~\", StringComparison.Ordinal)
            || IsFullPath(folder));

    private static bool IsVariableName(string name) =>
        name.Length is > 0 and <= 120
        && !char.IsAsciiDigit(name[0])
        && name.All(c => char.IsAsciiLetterOrDigit(c) || c == '_');

    private static DescriptionReading Invalid(string problem) => new(null, null, null, problem);

    private static string Clip(string text) => text.Length <= 40 ? text : text[..40] + "…";
}
