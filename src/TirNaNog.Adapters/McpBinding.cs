using System.Text.Json;
using System.Text.RegularExpressions;
using TirNaNog.Core;

namespace TirNaNog.Adapters;

/// <summary>
/// Wie eine CLI ihre MCP-Einträge führt (Vertrag 0006, Befund und Regeln 16 bis 21): die Befehlszeilen zum
/// Lesen, Eintragen und Entfernen und die Deutung der Leseausgabe – Text hinein, Einträge heraus. Die Bindung
/// führt nichts aus; das tut der Dienst, und nur nach Freigabe.
/// </summary>
public abstract class McpBinding
{
    /// <summary>Der Name des Programms, wie er in einer gezeigten Befehlszeile steht.</summary>
    public abstract string Program { get; }

    /// <summary>
    /// Warum der Hub den Stand dieser CLI nicht liest (Regel 18); null, wenn er ihn liest.
    /// </summary>
    public virtual string? Unreadable => null;

    /// <summary>Die Lesebefehle für den Eintrag dieses Namens, in der Reihenfolge, in der sie laufen.</summary>
    public abstract IReadOnlyList<IReadOnlyList<string>> ReadCommands(string name);

    /// <summary>
    /// Deutet die Ausgaben der Lesebefehle (in deren Reihenfolge; null: der Befehl ist gescheitert). Liefert
    /// von jedem Eintrag nur Name, Adresse ohne Abfrage und ob er an ist (Regel 21); null, wenn sich die
    /// Ausgabe nicht deuten lässt.
    /// </summary>
    public abstract IReadOnlyList<McpSeen>? Interpret(string name, IReadOnlyList<string?> outputs);

    /// <summary>Die Argumente zum Eintragen, und ob der Nutzer sie selbst ausführen muss (Regel 16).</summary>
    public abstract McpAdd Add(McpTarget target);

    /// <summary>
    /// true: der Eintragsbefehl ersetzt einen vorhandenen Eintrag gleichen Namens. false: er lehnt ab, und
    /// zum Ersetzen muss der alte erst entfernt werden.
    /// </summary>
    public virtual bool AddReplaces => true;

    /// <summary>Die Argumente zum Entfernen; null, wenn die CLI keinen Befehl dafür hat.</summary>
    public abstract IReadOnlyList<string>? Remove(string name);

    /// <summary>Was der Nutzer von Hand tun muss, wenn es keinen Befehl zum Entfernen gibt (Regel 20).</summary>
    public virtual string? RemoveByHand(string name) => null;

    /// <summary>Der Kopf mit dem Platzhalter, wenn die CLI den Token nur wörtlich nimmt.</summary>
    protected static string LiteralBearer => $"Bearer {McpRules.TokenPlaceholder}";
}

/// <param name="ByHand">
/// true: in der Befehlszeile stünde der Token wörtlich. Sie trägt an seiner Stelle
/// <see cref="McpRules.TokenPlaceholder"/>, und ausführen muss sie der Nutzer.
/// </param>
public sealed record McpAdd(IReadOnlyList<string> Arguments, bool ByHand);

/// <summary>
/// Claude Code. Geprüft am 2026-12-10 gegen eine umgelegte Konfiguration (<c>CLAUDE_CONFIG_DIR</c>):
/// <c>mcp get &lt;name&gt;</c> nennt Typ und Adresse und verbindet sich dabei mit genau diesem Server; fehlt der
/// Name, zählt die Meldung die vorhandenen Namen auf, ohne sich zu verbinden. Die Ausgabe zeigt Kopfzeilen im
/// Klartext – davon bleibt hier nichts. <c>${VAR}</c> in einer Kopfzeile ersetzt Claude Code beim Verbinden.
/// </summary>
public sealed partial class ClaudeMcp : McpBinding
{
    /// <summary>Ein Name, den es nicht gibt: auf die Frage danach zählt Claude Code die vorhandenen auf.</summary>
    public const string Nobody = "tirnanog-kein-eintrag";

    public override string Program => "claude";

    public override bool AddReplaces => false;

    public override IReadOnlyList<IReadOnlyList<string>> ReadCommands(string name) =>
        [["mcp", "get", name], ["mcp", "get", Nobody]];

    public override IReadOnlyList<McpSeen>? Interpret(string name, IReadOnlyList<string?> outputs)
    {
        if (outputs.Count == 0 || outputs[0] is not { } first)
        {
            return null;
        }

        if (Names(first, name) is { } without)
        {
            return [.. without.Where(other => other != name).Select(other => new McpSeen(other, null))];
        }

        if (!first.TrimStart().StartsWith(name + ":", StringComparison.Ordinal))
        {
            return null;
        }

        var url = UrlLine().Match(first) is { Success: true } match ? McpRules.Shown(match.Groups["url"].Value) : null;
        var others = outputs.Count > 1 && outputs[1] is { } second ? Names(second, Nobody) ?? [] : [];
        return [new McpSeen(name, url), .. others.Where(other => other != name).Select(other => new McpSeen(other, null))];
    }

    public override McpAdd Add(McpTarget target)
    {
        List<string> arguments = ["mcp", "add", "--transport", "http", "--scope", "user", target.Name, target.Url];
        if (target.TokenVariable is { } variable)
        {
            arguments.Add("--header");
            arguments.Add($"Authorization: Bearer ${{{variable}}}");
        }

        return new McpAdd(arguments, ByHand: false);
    }

    public override IReadOnlyList<string>? Remove(string name) => ["mcp", "remove", name, "--scope", "user"];

    /// <summary>Die Namen aus der Meldung „No MCP server named …“; null, wenn der Text keine solche ist.</summary>
    private static List<string>? Names(string output, string asked)
    {
        var match = MissingLine().Match(output);
        if (!match.Success || match.Groups["name"].Value != asked)
        {
            return null;
        }

        return [.. match.Groups["list"].Value.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)];
    }

    [GeneratedRegex("""No MCP server named "(?<name>[^"]*)"\.?(?:[ \t]*Configured servers:(?<list>[^\r\n]*))?""")]
    private static partial Regex MissingLine();

    [GeneratedRegex(@"^\s*URL:\s*(?<url>\S+)\s*$", RegexOptions.Multiline)]
    private static partial Regex UrlLine();
}

/// <summary>
/// Codex. Geprüft am 2026-12-10 gegen eine umgelegte Konfiguration (<c>CODEX_HOME</c>): <c>mcp list --json</c>
/// gibt eine Liste aus, je Eintrag <c>name</c>, <c>enabled</c> und <c>transport.url</c>, und verbindet sich
/// nicht. <c>mcp add</c> ersetzt einen Eintrag gleichen Namens ohne Rückfrage. Den Token nimmt Codex über den
/// Namen einer Variable.
/// </summary>
public sealed class CodexMcp : McpBinding
{
    public override string Program => "codex";

    public override IReadOnlyList<IReadOnlyList<string>> ReadCommands(string name) => [["mcp", "list", "--json"]];

    public override IReadOnlyList<McpSeen>? Interpret(string name, IReadOnlyList<string?> outputs)
    {
        if (outputs.Count == 0 || outputs[0] is not { } output)
        {
            return null;
        }

        // Vor der Liste kann eine Warnung stehen.
        var start = output.IndexOf('[', StringComparison.Ordinal);
        var end = output.LastIndexOf(']');
        if (start < 0 || end < start)
        {
            return null;
        }

        try
        {
            using var document = JsonDocument.Parse(output[start..(end + 1)]);
            var seen = new List<McpSeen>();
            foreach (var entry in document.RootElement.EnumerateArray())
            {
                if (entry.ValueKind != JsonValueKind.Object
                    || !entry.TryGetProperty("name", out var entryName)
                    || entryName.ValueKind != JsonValueKind.String)
                {
                    return null;
                }

                var url = entry.TryGetProperty("transport", out var transport)
                    && transport.ValueKind == JsonValueKind.Object
                    && transport.TryGetProperty("url", out var address)
                    && address.ValueKind == JsonValueKind.String
                        ? McpRules.Shown(address.GetString())
                        : null;
                var enabled = !entry.TryGetProperty("enabled", out var on) || on.ValueKind != JsonValueKind.False;
                seen.Add(new McpSeen(entryName.GetString()!, url, enabled));
            }

            return seen;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    public override McpAdd Add(McpTarget target)
    {
        List<string> arguments = ["mcp", "add", target.Name, "--url", target.Url];
        if (target.TokenVariable is { } variable)
        {
            arguments.Add("--bearer-token-env-var");
            arguments.Add(variable);
        }

        return new McpAdd(arguments, ByHand: false);
    }

    public override IReadOnlyList<string>? Remove(string name) => ["mcp", "remove", name];
}

/// <summary>
/// AGY. Geprüft am 2026-12-10 an der Ausgabe von <c>agy mcp list</c>: eine Tabelle mit den Spalten NAME,
/// TYPE, STATUS und COMMAND/URL, ohne Kopfzeilen, ohne Verbindung. <c>mcp add</c> legt an oder ändert; den
/// Token nimmt AGY nur wörtlich in <c>--header</c>. Die Schalter stehen vor dem Namen.
/// </summary>
public sealed partial class AgyMcp : McpBinding
{
    public override string Program => "agy";

    public override IReadOnlyList<IReadOnlyList<string>> ReadCommands(string name) => [["mcp", "list"]];

    public override IReadOnlyList<McpSeen>? Interpret(string name, IReadOnlyList<string?> outputs)
    {
        if (outputs.Count == 0 || outputs[0] is not { } output)
        {
            return null;
        }

        var lines = output.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        var head = Array.FindIndex(lines, line => HeadLine().IsMatch(line));
        if (head < 0)
        {
            return EmptyLine().IsMatch(output) ? [] : null;
        }

        var seen = new List<McpSeen>();
        foreach (var line in lines.Skip(head + 1))
        {
            var cells = Gap().Split(line, 4);
            if (cells.Length < 3)
            {
                return null;
            }

            var url = cells.Length > 3 && cells[1].Equals("http", StringComparison.OrdinalIgnoreCase) ? McpRules.Shown(cells[3]) : null;
            seen.Add(new McpSeen(cells[0], url, cells[2].Equals("enabled", StringComparison.OrdinalIgnoreCase)));
        }

        return seen;
    }

    public override McpAdd Add(McpTarget target) => target.TokenVariable is null
        ? new McpAdd(["mcp", "add", target.Name, target.Url], ByHand: false)
        : new McpAdd(["mcp", "add", "--header", $"Authorization: {LiteralBearer}", target.Name, target.Url], ByHand: true);

    public override IReadOnlyList<string>? Remove(string name) => ["mcp", "remove", name];

    [GeneratedRegex(@"^NAME\s+TYPE\s+STATUS\b")]
    private static partial Regex HeadLine();

    [GeneratedRegex("no mcp servers", RegexOptions.IgnoreCase)]
    private static partial Regex EmptyLine();

    [GeneratedRegex(@"\s{2,}")]
    private static partial Regex Gap();
}

/// <summary>
/// OpenCode. Geprüft am 2026-12-10 gegen eine umgelegte Konfiguration (Fassung 2.2.5): <c>mcp add</c> schreibt
/// den Eintrag unter <c>mcp.servers</c>, aber <c>mcp list --standalone</c> zeigt ihn danach nicht an; ohne
/// <c>--standalone</c> liefe der Befehl über den Hintergrunddienst von OpenCode. Der Hub liest den Stand hier
/// deshalb nicht (Regel 18). Einen Befehl zum Entfernen gibt es nicht. Ob OpenCode <c>{env:VAR}</c> in einer
/// Kopfzeile ersetzt, ließ sich so nicht prüfen; der Token gilt deshalb als nur wörtlich einzutragen.
/// </summary>
public sealed class OpenCodeMcp : McpBinding
{
    public override string Program => "opencode";

    public override string? Unreadable =>
        "OpenCode zeigt die Einträge nicht an, die sein eigenes „mcp add“ schreibt. Der Hub liest den Stand hier deshalb nicht.";

    public override IReadOnlyList<IReadOnlyList<string>> ReadCommands(string name) => [];

    public override IReadOnlyList<McpSeen>? Interpret(string name, IReadOnlyList<string?> outputs) => null;

    public override McpAdd Add(McpTarget target) => target.TokenVariable is null
        ? new McpAdd(["mcp", "add", "--global", target.Name, "--url", target.Url], ByHand: false)
        : new McpAdd(
            ["mcp", "add", "--global", target.Name, "--url", target.Url, "--header", $"Authorization={LiteralBearer}"],
            ByHand: true);

    public override IReadOnlyList<string>? Remove(string name) => null;

    public override string? RemoveByHand(string name) =>
        $"OpenCode hat keinen Befehl zum Entfernen: den Eintrag „{name}“ unter mcp.servers in "
        + "~/.config/opencode/opencode.json von Hand löschen.";
}
