using System.Globalization;
using System.Text.Json;
using TirNaNog.Protocol;

namespace TirNaNog.Commands;

/// <summary>
/// Befehl source: die Modell-Quellen des Dienstes zeigen, eine starten oder stoppen (Vertrag 0004). Anlegen
/// und Ändern geht in Meilenstein 1 nur in der Oberfläche. Schreibt nur in die übergebenen Writer, nie
/// direkt auf die Console.
/// </summary>
internal static class Source
{
    public static ExitCode Run(IReadOnlyList<string> args, TextWriter output, TextWriter error)
    {
        var parsed = Arguments.Parse(args, [Remote.JsonSwitch], [], out var problem);
        if (parsed is null)
        {
            error.WriteLine($"source: {problem}");
            return ExitCode.Usage;
        }

        var json = parsed.Has(Remote.JsonSwitch);
        switch (parsed.Rest)
        {
            case ["ls"]:
                return Remote.Call("source ls", Methods.SourceList, null, json, output, error, sources => Show(sources, output));

            case ["start", var sourceId]:
                return Remote.Call(
                    "source start", Methods.SourceStart, Id(sourceId), json, output, error,
                    _ => output.WriteLine($"{sourceId}  startet; den Stand zeigt: {Cli.Name} source ls"));

            case ["stop", var sourceId]:
                return Remote.Call(
                    "source stop", Methods.SourceStop, Id(sourceId), json, output, error,
                    _ => output.WriteLine($"{sourceId}  gestoppt"));

            default:
                error.WriteLine("source: erwartet ls, start <quelle> oder stop <quelle>");
                return ExitCode.Usage;
        }
    }

    private static JsonElement Id(string sourceId) =>
        RpcConnection.ToElement(new SourceIdParams(sourceId), ProtocolJson.Default.SourceIdParams);

    private static void Show(JsonElement sources, TextWriter output)
    {
        if (sources.GetArrayLength() == 0)
        {
            output.WriteLine("Keine Quellen.");
            return;
        }

        var rows = new List<string[]> { (string[])["QUELLE", "ART", "ZUSTAND", "MODELLE", "ADRESSE"] };
        foreach (var source in sources.EnumerateArray())
        {
            // Der Stern heißt: diese Quelle hat der Hub gestartet, nur sie kann er stoppen.
            var state = Text(source, "state") + (source.GetProperty("managed").GetBoolean() ? " *" : string.Empty);
            var detail = Text(source, "stateDetail");
            rows.Add(
            [
                Text(source, "id"),
                Text(source, "kind"),
                state,
                source.GetProperty("models").GetArrayLength().ToString(CultureInfo.InvariantCulture),
                Text(source, "endpoint") + (detail.Length == 0 ? string.Empty : $"  ({detail})"),
            ]);
        }

        var widths = Enumerable.Range(0, 4).Select(column => rows.Max(row => row[column].Length)).ToArray();
        foreach (var row in rows)
        {
            output.WriteLine(
                $"{row[0].PadRight(widths[0])}  {row[1].PadRight(widths[1])}  {row[2].PadRight(widths[2])}  "
                + $"{row[3].PadRight(widths[3])}  {row[4]}");
        }
    }

    private static string Text(JsonElement source, string name) =>
        source.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString() ?? string.Empty
            : string.Empty;
}
