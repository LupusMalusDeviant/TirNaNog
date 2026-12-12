using TirNaNog.Core;

namespace TirNaNog.App.Model;

/// <summary>Eine CLI im MCP-Teil der Ansicht „Abgleich".</summary>
/// <param name="Others">Die anderen Einträge der CLI, die der Hub nicht anfasst; „–", wenn es keine gibt.</param>
/// <param name="Note">Was man zum Stand wissen sollte; „–", wenn nichts.</param>
/// <param name="Command">
/// Die Befehlszeile, die den Eintrag anlegt: die der Hub nach Rückfrage ausführt, oder – wenn
/// <paramref name="ByHand"/> – die der Nutzer selbst ausführt und deshalb kopieren kann. Null, wenn nichts zu tun ist.
/// </param>
/// <param name="ApplyText">Die Aufschrift des Knopfes, der den Befehl ausführen lässt; null, wenn der Hub ihn nicht ausführt.</param>
public sealed record McpLine(
    string HarnessId,
    string Name,
    string State,
    SkillTone Tone,
    string Others,
    string Note,
    string? Command,
    bool ByHand,
    string? ApplyText,
    bool CanRemove)
{
    /// <summary>Wie ein Vorleseprogramm die Zeile nennt.</summary>
    public string Spoken => Note == "–" ? $"{Name}, {State}" : $"{Name}, {State}, {Note}";
}

/// <summary>Eine Rückfrage vor einem Befehl an eine CLI und der Aufruf, der bei Ja folgt (Vertrag 0006, Regeln 19 und 20).</summary>
/// <param name="Remove">true: <c>mcp.remove</c>; false: <c>mcp.apply</c> mit <paramref name="Replace"/>.</param>
/// <param name="Command">Die Befehlszeile, die <paramref name="Text"/> zeigt; der Aufruf nennt sie, und der Dienst führt nur sie aus.</param>
/// <param name="Entry">Der Eintrag, den <paramref name="Text"/> zum Entfernen nennt; der Aufruf nennt ihn ebenso.</param>
public sealed record McpAsk(
    string Title,
    string Text,
    string HarnessId,
    bool Replace,
    bool Remove,
    IReadOnlyList<string>? Command = null,
    McpTarget? Entry = null);

/// <summary>
/// Was die Ansicht „Abgleich" vom MCP-Eintrag zeigt: je CLI Stand, andere Einträge, Hinweis und die Befehlszeile,
/// die ihn anlegt. Ohne Oberfläche und ohne Dienst, damit es sich prüfen lässt.
/// </summary>
public sealed class McpBoard
{
    private IReadOnlyDictionary<string, string> _names = new Dictionary<string, string>();

    /// <summary>Der Bericht, wie der Dienst ihn zuletzt gegeben hat; null, solange keiner da ist.</summary>
    public McpReport? Report { get; private set; }

    /// <summary>Ohne festgelegten Eintrag gibt es nichts zu lesen.</summary>
    public bool CanCheck => Report?.Target is not null;

    /// <param name="names">Wie die CLIs heißen, nach Kennung; fehlt eine, steht ihre Kennung da.</param>
    public void Replace(McpReport? report, IReadOnlyDictionary<string, string>? names = null)
    {
        Report = report;
        _names = names ?? _names;
    }

    public void Clear() => Report = null;

    /// <summary>Der Eintrag in einer Zeile, oder wie man ihn festlegt.</summary>
    public string TargetText() => Report switch
    {
        null => string.Empty,
        { Target: null } => "Noch kein Eintrag festgelegt. In der Befehlszeile: tirnanog mcp set <url>",
        { Target: { } target } => $"Eintrag {target.Name}  →  {target.Url}"
            + (target.TokenVariable is { } variable ? $"  ·  Token aus der Variable {variable}" : "  ·  ohne Token"),
    };

    /// <summary>Wie viele CLIs wie stehen, etwa „2 eingetragen · 1 fehlt".</summary>
    public string Summary()
    {
        var entries = Entries().Where(entry => entry.State != McpState.Unsupported).ToList();
        if (Report?.Target is null || entries.Count == 0)
        {
            return string.Empty;
        }

        return string.Join(" · ", entries
            .GroupBy(entry => entry.State)
            .OrderBy(group => group.Key)
            .Select(group => $"{group.Count()} {McpRules.Label(group.Key)}"));
    }

    /// <summary>Eine Zeile je CLI, die MCP kennt; die Shell steht nicht dabei.</summary>
    public IReadOnlyList<McpLine> Lines() =>
        [.. Entries().Where(entry => entry.State != McpState.Unsupported).Select(Line)];

    /// <summary>Die Auswahl bleibt, solange ihre Zeile zu sehen ist; sonst gilt die erste.</summary>
    public string? Selection(string? harnessId)
    {
        var lines = Lines();
        return lines.Any(line => line.HarnessId == harnessId) ? harnessId : lines.Count == 0 ? null : lines[0].HarnessId;
    }

    /// <summary>Die Rückfrage vor dem Eintragen; null, wenn der Hub für diese CLI nichts ausführt.</summary>
    public McpAsk? AskApply(string harnessId)
    {
        if (Report?.Target is not { } target
            || Entries().FirstOrDefault(entry => entry.HarnessId == harnessId) is not { Command: { } command } entry)
        {
            return null;
        }

        var name = Name(harnessId);
        var what = entry.State switch
        {
            McpState.Differs => $"In {name} gibt es schon einen Eintrag „{target.Name}“ mit einer anderen Adresse. Er wird ersetzt.\n\n",
            McpState.Unknown => $"Der Stand von {name} ist nicht lesbar. Gibt es dort schon einen Eintrag „{target.Name}“, wird er ersetzt.\n\n",
            _ => string.Empty,
        };
        return new McpAsk(
            entry.State == McpState.Differs ? "MCP-Eintrag ersetzen" : "MCP-Eintrag anlegen",
            $"Diesen Befehl von {name} ausführen?\n\n{McpRules.Line(command)}\n\n{what}"
            + "Der Hub führt genau diese Zeile aus, ohne Terminal und ohne den Token zu kennen. Andere Einträge bleiben.",
            harnessId,
            Replace: entry.State is McpState.Differs or McpState.Unknown,
            Remove: false,
            Command: command);
    }

    /// <summary>Die Rückfrage vor dem Entfernen; null, wenn der Eintrag dort nicht steht.</summary>
    public McpAsk? AskRemove(string harnessId)
    {
        if (Report?.Target is not { } target
            || Entries().FirstOrDefault(entry => entry.HarnessId == harnessId) is not { State: McpState.Present })
        {
            return null;
        }

        return new McpAsk(
            "MCP-Eintrag entfernen",
            $"Den Eintrag „{target.Name}“ aus {Name(harnessId)} entfernen?\n\n"
            + "Der Hub ruft dafür den eigenen Befehl der CLI. Andere Einträge bleiben.",
            harnessId,
            Replace: false,
            Remove: true,
            Entry: target);
    }

    private McpLine Line(McpEntry entry) => new(
        entry.HarnessId,
        Name(entry.HarnessId),
        McpRules.Label(entry.State),
        entry.State switch
        {
            McpState.Present => entry.Problem is null ? SkillTone.Done : SkillTone.Blocked,
            McpState.Absent => SkillTone.Working,
            McpState.Differs => SkillTone.Blocked,
            _ => SkillTone.Idle,
        },
        entry.Others.Count == 0 ? "–" : string.Join(", ", entry.Others),
        entry.Problem ?? "–",
        entry.Manual ?? (entry.Command is { } command ? McpRules.Line(command) : null),
        ByHand: entry.Manual is not null,
        // Bei „unbekannt“ liest die Ansicht vor der Rückfrage neu; was dann gilt, sagt die Rückfrage.
        entry.Command is null ? null : entry.State == McpState.Differs ? "Ersetzen …" : "Eintragen …",
        CanRemove: entry.State == McpState.Present);

    private string Name(string harnessId) => _names.GetValueOrDefault(harnessId, harnessId);

    private IReadOnlyList<McpEntry> Entries() => Report?.Entries ?? [];
}
