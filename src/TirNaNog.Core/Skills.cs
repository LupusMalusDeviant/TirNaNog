using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace TirNaNog.Core;

/// <summary>Wie ein Skill zwischen Quelle und Ziel steht (Vertrag 0006, Datentypen).</summary>
[JsonConverter(typeof(JsonStringEnumConverter<SkillState>))]
public enum SkillState
{
    /// <summary>In der Quelle, nicht im Ziel.</summary>
    [JsonStringEnumMemberName("missing")]
    Missing,

    /// <summary>Im Ziel, vom Hub gelegt, gleich der Quelle.</summary>
    [JsonStringEnumMemberName("same")]
    Same,

    /// <summary>Im Ziel, vom Hub gelegt; die Quelle ist seither anders.</summary>
    [JsonStringEnumMemberName("changed")]
    Changed,

    /// <summary>Im Ziel, vom Hub gelegt, aber dort von Hand geändert.</summary>
    [JsonStringEnumMemberName("touched")]
    Touched,

    /// <summary>Im Ziel liegt ein Ordner dieses Namens, den der Hub nicht gelegt hat.</summary>
    [JsonStringEnumMemberName("foreign")]
    Foreign,

    /// <summary>Vom Hub gelegt, in der Quelle nicht mehr da oder ausgenommen.</summary>
    [JsonStringEnumMemberName("orphan")]
    Orphan,

    /// <summary>Vom Nutzer ausgenommen.</summary>
    [JsonStringEnumMemberName("excluded")]
    Excluded,

    /// <summary>Taugt nicht; der Grund steht im Eintrag.</summary>
    [JsonStringEnumMemberName("invalid")]
    Invalid,
}

/// <summary>Was ein freigegebener Abgleich mit einem Skill täte (Vertrag 0006, Regel 5).</summary>
[JsonConverter(typeof(JsonStringEnumConverter<SkillAction>))]
public enum SkillAction
{
    [JsonStringEnumMemberName("copy")]
    Copy,

    [JsonStringEnumMemberName("update")]
    Update,

    [JsonStringEnumMemberName("remove")]
    Remove,

    [JsonStringEnumMemberName("none")]
    None,

    /// <summary>Der Hub schreibt hier nicht mit (Regel 8).</summary>
    [JsonStringEnumMemberName("conflict")]
    Conflict,
}

/// <summary>Woraus eine CLI die Skills des Nutzers liest (Vertrag 0006, Befund).</summary>
[JsonConverter(typeof(JsonStringEnumConverter<SkillReads>))]
public enum SkillReads
{
    /// <summary>Kennt keine Skills.</summary>
    [JsonStringEnumMemberName("none")]
    None,

    /// <summary>Aus der führenden Quelle selbst.</summary>
    [JsonStringEnumMemberName("source")]
    Source,

    /// <summary>Aus dem Zielordner des Abgleichs.</summary>
    [JsonStringEnumMemberName("target")]
    Target,

    [JsonStringEnumMemberName("both")]
    Both,
}

/// <summary>Ein Skill im Bericht des Abgleichs.</summary>
/// <param name="Files">Dateien in der Quelle; bei einem Skill, den es nur im Ziel gibt, die dortigen.</param>
/// <param name="Hints">Woran der Skill hängt, das es nur in Claude Code gibt (<see cref="SkillRules.Hints"/>).</param>
/// <param name="Problem">Warum er nicht taugt oder beim Schreiben gescheitert ist.</param>
/// <param name="Excluded">
/// Der Nutzer hat ihn ausgenommen. Das gilt auch, solange er noch im Ziel liegt und deshalb als
/// <see cref="SkillState.Orphan"/> oder <see cref="SkillState.Touched"/> dasteht.
/// </param>
public sealed record SkillEntry(
    string Name,
    SkillState State,
    SkillAction Action,
    int Files,
    long Bytes,
    IReadOnlyList<string> Hints,
    string? Problem = null,
    bool Excluded = false);

public sealed record SkillReader(string HarnessId, SkillReads Reads);

/// <summary>Der Stand des Skill-Abgleichs (Vertrag 0006, Datentyp SkillReport).</summary>
/// <param name="PlanId">Prüfsumme über alles, was ein skills.apply jetzt schriebe; sie ist die Freigabe.</param>
public sealed record SkillReport(
    string Source,
    string Target,
    string PlanId,
    IReadOnlyList<SkillEntry> Entries,
    IReadOnlyList<SkillReader> Readers,
    string? Problem = null);

/// <summary>Ein Skill, den der Hub ins Ziel gelegt hat.</summary>
public sealed record SkillLaid(string Hash, int Files, DateTimeOffset LaidAt);

/// <summary>Das Verzeichnis der gelegten Skills im Zielordner (Vertrag 0006, Regel 3).</summary>
public sealed record SkillManifest(int Version, IReadOnlyDictionary<string, SkillLaid> Skills)
{
    public const int Current = 1;

    public static SkillManifest Empty { get; } = new(Current, new Dictionary<string, SkillLaid>(StringComparer.Ordinal));
}

/// <summary>Der Kopf einer SKILL.md.</summary>
public sealed record SkillHead(string? Name, string? Description, IReadOnlyList<string> Keys);

/// <summary>Was der Dienst von einem Skill-Ordner gelesen hat.</summary>
/// <param name="Hash">Prüfsumme des Inhalts; null, wenn der Ordner nicht ganz lesbar war.</param>
/// <param name="SkillFile">Der Text der SKILL.md; null, wenn sie fehlt oder zu groß ist.</param>
/// <param name="HasLink">Im Ordner liegt ein Verweis (Symlink, Junction).</param>
public sealed record SkillScan(string? Hash, int Files, long Bytes, string? SkillFile, long SkillFileBytes, bool HasLink);

/// <summary>Regeln des Skill-Abgleichs ohne Ein- und Ausgabe (Vertrag 0006, Regeln 1 bis 13).</summary>
public static partial class SkillRules
{
    /// <summary>Die Datei, die einen Ordner zum Skill macht.</summary>
    public const string SkillFileName = "SKILL.md";

    /// <summary>Das Verzeichnis der gelegten Skills im Zielordner.</summary>
    public const string ManifestName = ".tirnanog-skills.json";

    /// <summary>Vorsilbe des Ordners, in den ein Skill kopiert wird, bevor er an seinen Platz kommt.</summary>
    public const string StagingPrefix = ".tirnanog-neu-";

    /// <summary>Vorsilbe des Ordners, in den der alte Stand weicht, bis der neue an seinem Platz liegt.</summary>
    public const string RetiredPrefix = ".tirnanog-alt-";

    public const int MaxNameLength = 64;

    public const int MaxFiles = 2000;

    public const long MaxBytes = 50L * 1024 * 1024;

    public const long MaxSkillFileBytes = 1024 * 1024;

    public const string HintTools = "claude-tools";

    public const string HintFrontmatter = "claude-frontmatter";

    public const string HintPaths = "claude-paths";

    public const string HintSettings = "claude-settings";

    public const string HintSlashCommands = "slash-commands";

    public const string HintMcpToolNames = "mcp-tool-names";

    private static readonly string[] ClaudeTools =
    [
        "AskUserQuestion", "TodoWrite", "ExitPlanMode", "EnterPlanMode", "subagent_type", "Skill tool", "Agent tool",
        "Task tool", "Explore agent",
    ];

    private static readonly string[] ClaudeKeys =
    [
        "allowed-tools", "argument-hint", "disable-model-invocation", "user-invocable", "context", "agent", "hooks",
        "model", "effort", "paths", "when_to_use",
    ];

    private static readonly string[] ClaudeHome =
    [
        "~/.claude", @"~\.claude", "$HOME/.claude", @"%USERPROFILE%\.claude", "%USERPROFILE%/.claude",
        @"$env:USERPROFILE\.claude", "$env:USERPROFILE/.claude",
    ];

    private static readonly string[] ClaudeSettings =
    [
        ".claude/hooks", ".claude/settings", ".claude/commands", ".claude/agents", @".claude\hooks", @".claude\settings",
        @".claude\commands", @".claude\agents",
    ];

    /// <summary>
    /// Befehle, die Claude Code selbst mitbringt und die kaum etwas anderes heißen. Was auch ein Pfad einer
    /// Webseite sein kann („/login", „/mcp", „/status"), steht absichtlich nicht hier.
    /// </summary>
    private static readonly string[] ClaudeCommands =
    [
        "compact", "clear", "hooks", "permissions", "agents", "skills", "plugin", "plugins", "loop", "resume", "memory",
        "code-review", "security-review", "fewer-permission-prompts",
    ];

    /// <summary>Ein Ordnername, den der Hub als Skill anfasst (Regel 11).</summary>
    public static bool ValidName(string? name) =>
        name is { Length: > 0 and <= MaxNameLength }
        && name[0] != '.'
        && name.All(c => c is (>= 'a' and <= 'z') or (>= '0' and <= '9') or '-' or '_' or '.');

    /// <summary>Der Kopf einer SKILL.md: die Schlüssel zwischen den beiden Zeilen aus drei Strichen; null, wenn er fehlt.</summary>
    public static SkillHead? Head(string? skillFile)
    {
        if (skillFile is null)
        {
            return null;
        }

        var lines = skillFile.TrimStart('﻿').Split('\n');
        if (lines.Length == 0 || lines[0].TrimEnd('\r', ' ') != "---")
        {
            return null;
        }

        string? name = null;
        string? description = null;
        var keys = new List<string>();
        for (var i = 1; i < lines.Length; i++)
        {
            var line = lines[i].TrimEnd('\r');
            if (line.TrimEnd() == "---")
            {
                return new SkillHead(name, description, keys);
            }

            // Nur Schlüssel der obersten Ebene; eingerückte Zeilen gehören zum Wert darüber.
            var colon = line.IndexOf(':', StringComparison.Ordinal);
            if (colon <= 0 || char.IsWhiteSpace(line[0]) || line[0] == '#')
            {
                continue;
            }

            var key = line[..colon].Trim();
            var value = line[(colon + 1)..].Trim().Trim('"', '\'').Trim();
            keys.Add(key);

            // Ein Wert über mehrere Zeilen (">", "|") steht darunter; dass er da ist, reicht hier.
            if (key == "name")
            {
                name = value.Length == 0 ? null : value;
            }
            else if (key == "description")
            {
                description = value.Length == 0 ? null : value;
            }
        }

        // Der Kopf ist nie zugegangen.
        return null;
    }

    /// <summary>
    /// Woran ein Skill hängt, das es nur in Claude Code gibt: Textsuche nach einer festen Liste, kein Urteil
    /// (Regel 12). Die Reihenfolge ist fest.
    /// </summary>
    /// <param name="skillNames">
    /// Die Namen der Skills der Quelle: nur „/name" eines Skills oder eines Befehls von Claude Code gilt als
    /// Schrägstrich-Befehl. Ohne das träfe die Suche Pfade von Webseiten und Schalter fremder Programme.
    /// </param>
    public static IReadOnlyList<string> Hints(string? skillFile, IReadOnlyCollection<string>? skillNames = null)
    {
        if (string.IsNullOrEmpty(skillFile))
        {
            return [];
        }

        var hints = new List<string>();
        if (ClaudeTools.Any(tool => skillFile.Contains(tool, StringComparison.Ordinal)))
        {
            hints.Add(HintTools);
        }

        if (Head(skillFile) is { } head && head.Keys.Any(key => ClaudeKeys.Contains(key, StringComparer.Ordinal)))
        {
            hints.Add(HintFrontmatter);
        }

        if (ClaudeHome.Any(path => skillFile.Contains(path, StringComparison.OrdinalIgnoreCase)))
        {
            hints.Add(HintPaths);
        }

        if (ClaudeSettings.Any(mark => skillFile.Contains(mark, StringComparison.OrdinalIgnoreCase))
            || SettingsFile().IsMatch(skillFile))
        {
            hints.Add(HintSettings);
        }

        if (SlashCommand().Matches(skillFile).Select(match => match.Value[1..])
            .Any(name => ClaudeCommands.Contains(name, StringComparer.Ordinal) || skillNames?.Contains(name) == true))
        {
            hints.Add(HintSlashCommands);
        }

        if (McpToolName().IsMatch(skillFile))
        {
            hints.Add(HintMcpToolNames);
        }

        return hints;
    }

    /// <summary>Warum ein Ordner der Quelle nicht als Skill taugt; null, wenn er taugt (Regel 11).</summary>
    public static string? Invalid(string name, SkillScan scan)
    {
        if (!ValidName(name))
        {
            return "Der Ordnername taugt nicht: erlaubt sind Kleinbuchstaben, Ziffern, „-“, „_“ und „.“, höchstens 64 Zeichen.";
        }

        if (scan.HasLink)
        {
            return "Enthält einen Verweis (Symlink oder Junction); Verweisen folgt der Hub nicht.";
        }

        if (scan.SkillFileBytes > MaxSkillFileBytes)
        {
            return "SKILL.md ist größer als 1 MiB.";
        }

        if (scan.Files > MaxFiles)
        {
            return $"Mehr als {MaxFiles} Dateien.";
        }

        if (scan.Bytes > MaxBytes)
        {
            return "Größer als 50 MiB.";
        }

        if (scan.Hash is null || scan.SkillFile is null)
        {
            return "Der Ordner ließ sich nicht ganz lesen.";
        }

        if (Head(scan.SkillFile) is not { } head)
        {
            return "SKILL.md hat keinen Kopf zwischen zwei Zeilen aus „---“.";
        }

        return head.Keys.Contains("name", StringComparer.Ordinal) && head.Keys.Contains("description", StringComparer.Ordinal)
            ? null
            : "Im Kopf der SKILL.md fehlt „name“ oder „description“.";
    }

    /// <summary>
    /// Zustand und Aktion eines Skills aus drei Prüfsummen (Regel 5); null, wenn es zu ihm nichts zu sagen
    /// gibt: er ist weder in der Quelle noch vom Hub gelegt.
    /// </summary>
    /// <param name="source">Prüfsumme in der Quelle; null, wenn er dort nicht ist.</param>
    /// <param name="target">Prüfsumme im Ziel; null, wenn dort kein Ordner dieses Namens liegt.</param>
    /// <param name="laid">Prüfsumme, mit der der Hub ihn gelegt hat; null, wenn er das nicht hat.</param>
    public static (SkillState State, SkillAction Action)? Decide(
        string? source, string? target, string? laid, bool excluded = false, bool invalid = false)
    {
        if (source is not null && invalid)
        {
            return (SkillState.Invalid, SkillAction.Conflict);
        }

        if (source is null || excluded)
        {
            // Nicht mehr gewollt: was der Hub gelegt hat, räumt er weg – aber nur unverändert.
            if (laid is not null && target is not null)
            {
                return target == laid ? (SkillState.Orphan, SkillAction.Remove) : (SkillState.Touched, SkillAction.Conflict);
            }

            return excluded && source is not null ? (SkillState.Excluded, SkillAction.None) : null;
        }

        if (target is null)
        {
            return (SkillState.Missing, SkillAction.Copy);
        }

        if (laid is null)
        {
            return (SkillState.Foreign, SkillAction.Conflict);
        }

        if (target == source)
        {
            return (SkillState.Same, SkillAction.None);
        }

        return target == laid ? (SkillState.Changed, SkillAction.Update) : (SkillState.Touched, SkillAction.Conflict);
    }

    /// <summary>
    /// Prüfsumme eines Skills über die sortierten Pfade seiner Dateien und deren Inhalt (Regel 4). Pfade
    /// zählen mit „/“, damit dieselben Dateien auf jedem System dieselbe Summe ergeben.
    /// </summary>
    public static string TreeHash(IEnumerable<(string RelativePath, string FileHash)> files)
    {
        var text = new StringBuilder();
        foreach (var (path, hash) in files
            .Select(f => (Path: f.RelativePath.Replace('\\', '/'), f.FileHash))
            .OrderBy(f => f.Path, StringComparer.Ordinal))
        {
            text.Append(path).Append('\0').Append(hash).Append('\n');
        }

        return Sha256(text.ToString());
    }

    /// <summary>Die Prüfsumme eines Plans: was mit welchem Skill geschähe, und auf welchem Stand von Quelle und Ziel.</summary>
    public static string PlanId(IEnumerable<(string Name, SkillAction Action, string? Source, string? Target)> steps)
    {
        var text = new StringBuilder();
        foreach (var step in steps.OrderBy(s => s.Name, StringComparer.Ordinal))
        {
            text.Append(step.Name).Append('\t').Append(step.Action).Append('\t')
                .Append(step.Source ?? "-").Append('\t').Append(step.Target ?? "-").Append('\n');
        }

        return Sha256(text.ToString())[..16];
    }

    public static string Sha256(string text) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text)));

    /// <summary>Wie die Befehlszeile und die Oberfläche einen Zustand nennen.</summary>
    public static string Label(SkillState state) => state switch
    {
        SkillState.Missing => "fehlt im Ziel",
        SkillState.Same => "gleich",
        SkillState.Changed => "Quelle geändert",
        SkillState.Touched => "im Ziel geändert",
        SkillState.Foreign => "fremder Ordner im Ziel",
        SkillState.Orphan => "nicht mehr gewollt",
        SkillState.Excluded => "ausgenommen",
        _ => "taugt nicht",
    };

    public static string Label(SkillAction action) => action switch
    {
        SkillAction.Copy => "kopieren",
        SkillAction.Update => "erneuern",
        SkillAction.Remove => "entfernen",
        SkillAction.Conflict => "Konflikt",
        _ => "-",
    };

    /// <summary>Wie ein Hinweis in Worten heißt.</summary>
    public static string Label(string hint) => hint switch
    {
        HintTools => "Werkzeuge von Claude Code",
        HintFrontmatter => "Kopf-Schlüssel von Claude Code",
        HintPaths => "Pfad unter ~/.claude",
        HintSettings => "Einstellungen von Claude Code",
        HintSlashCommands => "Schrägstrich-Befehl",
        HintMcpToolNames => "MCP-Werkzeugnamen",
        _ => hint,
    };

    /// <summary>„settings.json" für sich: nicht „appsettings.json" und nicht die Datei eines anderen Ordners.</summary>
    [GeneratedRegex(@"(?<![A-Za-z0-9_./\\-])settings(\.local)?\.json", RegexOptions.IgnoreCase)]
    private static partial Regex SettingsFile();

    /// <summary>Ein Wort mit Schrägstrich davor wie „/review": allein stehend, kein Pfad.</summary>
    [GeneratedRegex("(?<=^|[\\s`(„\"])/[a-z][a-z0-9-]{2,}(?=[\\s`.,;:)“\"]|$)", RegexOptions.Multiline)]
    private static partial Regex SlashCommand();

    [GeneratedRegex("mcp__[A-Za-z0-9_-]+__")]
    private static partial Regex McpToolName();
}
