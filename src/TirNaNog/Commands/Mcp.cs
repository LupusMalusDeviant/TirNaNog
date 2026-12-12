using System.Text.Json;
using TirNaNog.Core;
using TirNaNog.Protocol;

namespace TirNaNog.Commands;

/// <summary>
/// Befehl mcp: zeigt, wie der eine MCP-Eintrag in den CLIs steht, legt ihn mit <c>set</c> fest und führt mit
/// <c>apply</c> und <c>remove</c> nach Rückfrage den eigenen <c>mcp</c>-Befehl einer CLI aus (Vertrag 0006,
/// Regeln 14 bis 21). Einen Token nimmt, zeigt und kennt der Befehl nie. Schreibt nur in die übergebenen
/// Writer, nie direkt auf die Console.
/// </summary>
internal static class Mcp
{
    public const string CheckSwitch = "--check";

    public const string ReplaceSwitch = "--replace";

    public const string YesSwitch = "--yes";

    public const string NameOption = "--name";

    public const string TokenVarOption = "--token-var";

    private static readonly string[] Header = ["CLI", "STAND", "ANDERE EINTRÄGE", "HINWEIS"];

    public static ExitCode Run(IReadOnlyList<string> args, TextWriter output, TextWriter error)
    {
        var parsed = Arguments.Parse(
            args, [Remote.JsonSwitch, CheckSwitch, ReplaceSwitch, YesSwitch], [NameOption, TokenVarOption], out var problem);
        if (parsed is null)
        {
            error.WriteLine($"mcp: {problem}");
            return ExitCode.Usage;
        }

        var json = parsed.Has(Remote.JsonSwitch);
        var yes = parsed.Has(YesSwitch);
        var part = parsed.Rest is [var first, ..] ? first : string.Empty;
        if (part != "set" && (parsed.Value(NameOption) is not null || parsed.Value(TokenVarOption) is not null))
        {
            error.WriteLine($"mcp: {NameOption} und {TokenVarOption} gehören zu set");
            return ExitCode.Usage;
        }

        if (part.Length > 0 && parsed.Has(CheckSwitch))
        {
            error.WriteLine($"mcp: {CheckSwitch} steht für sich; apply und remove lesen ohnehin neu");
            return ExitCode.Usage;
        }

        if (part != "apply" && parsed.Has(ReplaceSwitch))
        {
            error.WriteLine($"mcp: {ReplaceSwitch} gehört zu apply");
            return ExitCode.Usage;
        }

        if (part is not ("apply" or "remove") && yes)
        {
            error.WriteLine($"mcp: {YesSwitch} gehört zu apply und remove");
            return ExitCode.Usage;
        }

        switch (parsed.Rest)
        {
            case []:
                return parsed.Has(CheckSwitch)
                    ? Remote.Call(
                        "mcp",
                        Methods.McpCheck,
                        RpcConnection.ToElement(new McpCheckParams(), ProtocolJson.Default.McpCheckParams),
                        json,
                        output,
                        error,
                        report => Show(Report(report), output))
                    : Remote.Call("mcp", Methods.McpGet, null, json, output, error, report => Show(Report(report), output));

            case ["set", var url]:
                return Remote.Call(
                    "mcp set",
                    Methods.McpSet,
                    RpcConnection.ToElement(
                        new McpTarget(parsed.Value(NameOption) ?? McpRules.DefaultName, url, parsed.Value(TokenVarOption)),
                        ProtocolJson.Default.McpTarget),
                    json,
                    output,
                    error,
                    report =>
                    {
                        output.WriteLine($"Festgelegt: {Target(Report(report).Target!)}");
                        output.WriteLine($"Noch nichts eingetragen. Stand lesen: {Cli.Name} mcp {CheckSwitch}");
                    });

            case ["apply", var harnessId]:
                return Apply(harnessId, parsed.Has(ReplaceSwitch), yes, json, output, error);

            case ["remove", var harnessId]:
                return Remove(harnessId, yes, json, output, error);

            default:
                error.WriteLine(
                    $"mcp: erwartet nichts, set <url> [{NameOption} <name>] [{TokenVarOption} <VAR>], apply <cli> oder remove <cli>");
                return ExitCode.Usage;
        }
    }

    private static McpReport Report(JsonElement report) =>
        report.Deserialize(ProtocolJson.Default.McpReport) ?? throw new JsonException("Leerer Bericht.");

    private static string Target(McpTarget target) =>
        $"{target.Name} → {target.Url}"
        + (target.TokenVariable is { } variable ? $" (Token aus der Variable {variable})" : " (ohne Token)");

    /// <summary>Fragt eine CLI neu und liefert ihre Zeile; null, wenn das scheitert (der Fehler ist dann gemeldet).</summary>
    private static McpEntry? Fresh(string command, string harnessId, TextWriter output, TextWriter error, out McpReport? report, out ExitCode code)
    {
        McpReport? read = null;
        code = Remote.Call(
            command,
            Methods.McpCheck,
            RpcConnection.ToElement(new McpCheckParams(harnessId), ProtocolJson.Default.McpCheckParams),
            json: false,
            output,
            error,
            result => read = Report(result));
        report = read;
        return read?.Entries.FirstOrDefault(entry => entry.HarnessId == harnessId);
    }

    /// <summary>Zeigt die Befehlszeile, fragt nach und lässt den Dienst genau sie ausführen (Regel 19).</summary>
    private static ExitCode Apply(string harnessId, bool replace, bool yes, bool json, TextWriter output, TextWriter error)
    {
        if (json && !yes)
        {
            error.WriteLine($"mcp apply: mit {Remote.JsonSwitch} wird nicht nachgefragt; zum Ausführen {YesSwitch} angeben");
            return ExitCode.Usage;
        }

        if (Fresh("mcp apply", harnessId, output, error, out var shown, out var read) is not { } entry)
        {
            return read;
        }

        if (entry.State == McpState.Present)
        {
            if (json)
            {
                output.WriteLine(JsonSerializer.Serialize(shown!, ProtocolJson.Default.McpReport));
            }
            else
            {
                output.WriteLine($"Nichts zu tun: „{shown!.Target!.Name}“ steht in {harnessId} schon.");
            }

            return ExitCode.Ok;
        }

        if (entry.Manual is { } manual)
        {
            error.WriteLine("mcp apply: Diesen Befehl musst du selbst ausführen; der Token stünde darin wörtlich, und den fasst der Hub nicht an:");
            error.WriteLine($"  {manual}");
            return ExitCode.Failed;
        }

        if (entry.Command is not { } command)
        {
            error.WriteLine($"mcp apply: {entry.Problem ?? $"{harnessId} kennt kein MCP."}");
            return ExitCode.Failed;
        }

        if (entry.State is McpState.Differs or McpState.Unknown && !replace)
        {
            error.WriteLine(entry.State == McpState.Differs
                ? $"mcp apply: In {harnessId} gibt es schon einen Eintrag „{shown!.Target!.Name}“ mit einer anderen Adresse. Ersetzen mit {ReplaceSwitch}."
                : $"mcp apply: {entry.Problem} Trotzdem eintragen mit {ReplaceSwitch}; ein vorhandener Eintrag „{shown!.Target!.Name}“ wird dabei ersetzt.");
            return ExitCode.Failed;
        }

        if (!json)
        {
            output.WriteLine($"Stand in {harnessId}: {McpRules.Label(entry.State)}");
            output.WriteLine($"Befehl: {McpRules.Line(command)}");
        }

        if (!yes && !Confirm("mcp apply", "Ausführen?", "Nichts ausgeführt.", output, error))
        {
            return Cli.Host.InputRedirected ? ExitCode.Failed : ExitCode.Ok;
        }

        return Remote.Call(
            "mcp apply",
            Methods.McpApply,
            // Mit der gezeigten Befehlszeile: legt ein anderer Client den Eintrag dazwischen neu fest, führt der
            // Dienst nichts aus.
            RpcConnection.ToElement(
                new McpApplyParams(harnessId, replace ? true : null, command), ProtocolJson.Default.McpApplyParams),
            json,
            output,
            error,
            report =>
            {
                var after = Report(report).Entries.First(e => e.HarnessId == harnessId);
                output.WriteLine(after.State == McpState.Present
                    ? "Eingetragen."
                    : $"Ausgeführt. Der Stand ist nicht lesbar: {after.Problem}");
            });
    }

    /// <summary>Entfernt nach Rückfrage den eigenen Eintrag über den Befehl der CLI (Regel 20).</summary>
    private static ExitCode Remove(string harnessId, bool yes, bool json, TextWriter output, TextWriter error)
    {
        if (json && !yes)
        {
            error.WriteLine($"mcp remove: mit {Remote.JsonSwitch} wird nicht nachgefragt; zum Ausführen {YesSwitch} angeben");
            return ExitCode.Usage;
        }

        if (Fresh("mcp remove", harnessId, output, error, out var shown, out var read) is not { } entry)
        {
            return read;
        }

        if (entry.State == McpState.Absent)
        {
            if (json)
            {
                output.WriteLine(JsonSerializer.Serialize(shown!, ProtocolJson.Default.McpReport));
            }
            else
            {
                output.WriteLine($"Nichts zu tun: „{shown!.Target!.Name}“ steht in {harnessId} nicht.");
            }

            return ExitCode.Ok;
        }

        // Was sich nicht entfernen lässt (anderer Eintrag, nicht lesbar, kein Befehl), sagt der Dienst; ohne
        // Rückfrage. Der Aufruf nennt dann keinen Eintrag, und ohne den entfernt der Dienst nichts, auch wenn
        // der Stand inzwischen ein anderer ist.
        McpTarget? asked = null;
        if (entry.State == McpState.Present)
        {
            if (!json)
            {
                output.WriteLine($"Eintrag „{shown!.Target!.Name}“ in {harnessId}: {McpRules.Label(entry.State)}");
            }

            if (!yes && !Confirm("mcp remove", "Entfernen?", "Nichts entfernt.", output, error))
            {
                return Cli.Host.InputRedirected ? ExitCode.Failed : ExitCode.Ok;
            }

            asked = shown!.Target;
        }

        return Remote.Call(
            "mcp remove",
            Methods.McpRemove,
            RpcConnection.ToElement(new McpRemoveParams(harnessId, asked?.Name, asked?.Url), ProtocolJson.Default.McpRemoveParams),
            json,
            output,
            error,
            _ => output.WriteLine("Entfernt."));
    }

    private static bool Confirm(string command, string question, string declined, TextWriter output, TextWriter error)
    {
        var host = Cli.Host;
        if (host.InputRedirected)
        {
            error.WriteLine($"{command}: {declined} Ohne Terminal braucht das {YesSwitch}.");
            return false;
        }

        output.Write($"{question} [j/N] ");
        output.Flush();
        if ((host.Input.ReadLine() ?? string.Empty).Trim().ToLowerInvariant() is "j" or "ja" or "y" or "yes")
        {
            return true;
        }

        output.WriteLine(declined);
        return false;
    }

    private static void Show(McpReport report, TextWriter output)
    {
        List<string[]> rows =
        [
            Header,
            .. report.Entries.Select(entry => (string[])
            [
                entry.HarnessId,
                McpRules.Label(entry.State),
                entry.Others.Count == 0 ? "-" : string.Join(", ", entry.Others),
                entry.Problem ?? "-",
            ]),
        ];
        var widths = Enumerable.Range(0, Header.Length - 1).Select(column => rows.Max(row => row[column].Length)).ToArray();
        foreach (var row in rows)
        {
            output.WriteLine(
                string.Join("  ", row.Take(widths.Length).Select((cell, column) => cell.PadRight(widths[column]))) + "  " + row[^1]);
        }

        output.WriteLine();
        if (report.Target is not { } target)
        {
            output.WriteLine($"Noch kein Eintrag festgelegt: {Cli.Name} mcp set <url> [{NameOption} <name>] [{TokenVarOption} <VAR>]");
            return;
        }

        output.WriteLine($"Eintrag: {Target(target)}");
        var runnable = report.Entries.Where(entry => entry.Command is not null).ToList();
        if (runnable.Count > 0)
        {
            output.WriteLine("Trägt der Hub nach Rückfrage ein:");
            var width = runnable.Max(entry => entry.HarnessId.Length);
            foreach (var entry in runnable)
            {
                output.WriteLine($"  {Cli.Name} mcp apply {entry.HarnessId.PadRight(width)}  führt aus: {McpRules.Line(entry.Command!)}");
            }
        }

        var manual = report.Entries.Where(entry => entry.Manual is not null).ToList();
        if (manual.Count > 0)
        {
            output.WriteLine($"Selbst auszuführen ({McpRules.TokenPlaceholder} ersetzen; der Token stünde im Befehl):");
            foreach (var entry in manual)
            {
                output.WriteLine($"  {entry.Manual}");
            }
        }
    }
}
