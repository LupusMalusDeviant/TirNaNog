using System.Text.Json;
using TirNaNog.Core;
using TirNaNog.Protocol;

namespace TirNaNog.Commands;

/// <summary>
/// Befehl gates: welches Gate in welcher Sitzung sperrt (Vertrag 0007). Der Hub zeigt das nur; <c>--clear</c>
/// nimmt eine Sperre aus der Anzeige, nicht aus der Welt. Schreibt nur in die übergebenen Writer.
/// </summary>
internal static class Gates
{
    private const string ClearOption = "--clear";

    private static readonly string[] Header = ["SITZUNG", "GATE", "ANTWORT", "ALTER", "GRUND"];

    public static ExitCode Run(IReadOnlyList<string> args, TextWriter output, TextWriter error)
    {
        var parsed = Arguments.Parse(args, [Remote.JsonSwitch], [ClearOption], out var problem);
        if (parsed is null || parsed.Rest.Count > 1)
        {
            error.WriteLine($"gates: {problem ?? "erwartet höchstens eine <sitzung>"}");
            return ExitCode.Usage;
        }

        var json = parsed.Has(Remote.JsonSwitch);
        var now = Cli.Host.Time.GetUtcNow();
        if (parsed.Value(ClearOption) is { } gate)
        {
            if (parsed.Rest.Count != 1)
            {
                error.WriteLine($"gates: {ClearOption} braucht die <sitzung>, an der die Sperre steht");
                return ExitCode.Usage;
            }

            if (!GateRules.IsName(gate))
            {
                error.WriteLine($"gates: '{gate}' ist kein Name eines Gates (Kleinbuchstaben, Ziffern, Bindestrich)");
                return ExitCode.Usage;
            }

            var clear = RpcConnection.ToElement(
                new SessionClearGateParams(parsed.Rest[0], gate), ProtocolJson.Default.SessionClearGateParams);
            return Remote.Call(
                "gates", Methods.SessionClearGate, clear, json, output, error, session => Show([session], now, output));
        }

        if (parsed.Rest.Count == 1)
        {
            var one = RpcConnection.ToElement(new SessionIdParams(parsed.Rest[0]), ProtocolJson.Default.SessionIdParams);
            return Remote.Call("gates", Methods.SessionGet, one, json, output, error, session => Show([session], now, output));
        }

        var all = RpcConnection.ToElement(new SessionListParams(false), ProtocolJson.Default.SessionListParams);
        return Remote.Call(
            "gates", Methods.SessionList, all, json, output, error, sessions => Show([.. sessions.EnumerateArray()], now, output));
    }

    /// <summary>Die Namen der offenen Sperren einer Sitzung, durch Komma getrennt; „-", wenn keine.</summary>
    internal static string Names(JsonElement session)
    {
        var names = Blocks(session).Select(block => block.Gate).ToArray();
        return names.Length == 0 ? "-" : string.Join(",", names);
    }

    private static void Show(IReadOnlyList<JsonElement> sessions, DateTimeOffset now, TextWriter output)
    {
        var rows = new List<string[]> { Header };
        foreach (var session in sessions)
        {
            var id = session.GetProperty("id").GetString() ?? string.Empty;
            foreach (var block in Blocks(session))
            {
                var what = block.Subject is null ? block.Reason : $"{block.Reason} ({block.Subject})";
                rows.Add([id, block.Gate, GateRules.Label(block.Decision), GateRules.Age(block.At, now), what.Trim()]);
            }
        }

        if (rows.Count == 1)
        {
            output.WriteLine("Kein Gate sperrt.");
            return;
        }

        var widths = Enumerable.Range(0, Header.Length - 1).Select(column => rows.Max(row => row[column].Length)).ToArray();
        foreach (var row in rows)
        {
            output.WriteLine(
                string.Join("  ", row.Take(widths.Length).Select((cell, column) => cell.PadRight(widths[column]))) + "  " + row[^1]);
        }
    }

    /// <summary>Ein Dienst vor Vertrag 0007 nennt das Feld nicht; dann sperrt für die Anzeige nichts.</summary>
    private static IReadOnlyList<GateBlock> Blocks(JsonElement session) =>
        session.Deserialize(ProtocolJson.Default.Session)?.Gates ?? [];
}
