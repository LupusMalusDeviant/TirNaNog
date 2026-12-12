using System.Globalization;
using System.Text.Json;
using TirNaNog.Core;
using TirNaNog.Protocol;

namespace TirNaNog.Commands;

/// <summary>
/// Befehl source: die Modell-Quellen des Dienstes zeigen, eine starten oder stoppen (Vertrag 0004) und den
/// Schlüssel einer Quelle im Schlüsselspeicher ablegen oder löschen (Vertrag 0009). Anlegen und Ändern geht
/// in Meilenstein 1 nur in der Oberfläche. Schreibt nur in die übergebenen Writer, nie direkt auf die
/// Console, und nie einen Schlüssel.
/// </summary>
internal static class Source
{
    public const string ClearSwitch = "--clear";

    public static ExitCode Run(IReadOnlyList<string> args, TextWriter output, TextWriter error)
    {
        var parsed = Arguments.Parse(args, [Remote.JsonSwitch, ClearSwitch], [], out var problem);
        if (parsed is null)
        {
            error.WriteLine($"source: {problem}");
            return ExitCode.Usage;
        }

        var json = parsed.Has(Remote.JsonSwitch);
        var clear = parsed.Has(ClearSwitch);
        if (clear && parsed.Rest is not ["key", _])
        {
            error.WriteLine($"source: {ClearSwitch} gibt es nur bei key <quelle>");
            return ExitCode.Usage;
        }

        switch (parsed.Rest)
        {
            case ["key", var sourceId]:
                return clear ? ClearKey(sourceId, json, output, error) : SetKey(sourceId, json, output, error);

            case ["key", _, ..]:
                error.WriteLine(
                    "source key: Der Schlüssel gehört nicht auf die Befehlszeile: er stünde im Verlauf der Shell. "
                    + "Der Befehl fragt danach.");
                return ExitCode.Usage;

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
                error.WriteLine("source: erwartet ls, start <quelle>, stop <quelle> oder key <quelle>");
                return ExitCode.Usage;
        }
    }

    /// <summary>
    /// Speichert den Schlüssel einer Quelle im Schlüsselspeicher (Vertrag 0009, „Befehlszeile"). Geprüft wird
    /// zuerst, was ohne den Schlüssel zu prüfen ist; gefragt wird erst danach. Ist der Speicher zu, fragt der
    /// Befehl am Terminal nach dem Passwort und schließt auf.
    /// </summary>
    private static ExitCode SetKey(string sourceId, bool json, TextWriter output, TextWriter error)
    {
        const string Command = "source key";
        var envelope = json ? output : null;
        if (SecretInput.Status(Command, envelope, error) is not { } status)
        {
            return ExitCode.Failed;
        }

        if (status.State == SecretStoreState.None)
        {
            error.WriteLine($"{Command}: Es gibt noch keinen Schlüsselspeicher. Lege ihn zuerst an: {Cli.Name} secrets password");
            return ExitCode.Failed;
        }

        if (Remote.Try(Command, Methods.SourceList, null, envelope, error) is not { } sources)
        {
            return ExitCode.Failed;
        }

        var source = sources.EnumerateArray().FirstOrDefault(s => Text(s, "id") == sourceId);
        if (source.ValueKind != JsonValueKind.Object)
        {
            error.WriteLine($"{Command}: Quelle unbekannt: {sourceId}. Die Quellen zeigt: {Cli.Name} source ls");
            return ExitCode.Failed;
        }

        if (Text(source, "kind") != SourceRules.CompatibleKind)
        {
            error.WriteLine($"{Command}: Einen gespeicherten Schlüssel kann nur eine Quelle der Art „kompatibel“ haben; {sourceId} ist {Text(source, "kind")}.");
            return ExitCode.Failed;
        }

        if (status.State == SecretStoreState.Locked)
        {
            if (!SecretInput.Terminal)
            {
                // Von der Standardeingabe kommt genau eine Zeile, und die ist der Schlüssel.
                error.WriteLine($"{Command}: Der Schlüsselspeicher ist zu. Schließe ihn zuerst auf: {Cli.Name} secrets unlock");
                return ExitCode.Failed;
            }

            if (!SecretInput.Unlock(Command, envelope, error, out _))
            {
                return ExitCode.Failed;
            }
        }

        if (SecretInput.Ask($"Schlüssel für {sourceId} (wird nicht angezeigt): ") is not { } key)
        {
            error.WriteLine($"{Command}: Keine Eingabe; nichts gespeichert.");
            return ExitCode.Failed;
        }

        var parameters = RpcConnection.ToElement(new SourceSetKeyParams(sourceId, key), ProtocolJson.Default.SourceSetKeyParams);
        return Remote.Call(
            Command, Methods.SourceSetKey, parameters, json, output, error,
            _ => output.WriteLine($"{sourceId}  Schlüssel gespeichert"));
    }

    private static ExitCode ClearKey(string sourceId, bool json, TextWriter output, TextWriter error) => Remote.Call(
        "source key", Methods.SourceClearKey, Id(sourceId), json, output, error,
        source => output.WriteLine(Text(source, "keyVariable") is { Length: > 0 } variable
            ? $"{sourceId}  kein gespeicherter Schlüssel mehr; es gilt die Variable {variable}"
            : $"{sourceId}  kein gespeicherter Schlüssel mehr"));

    /// <summary>Die Spalte SCHLÜSSEL (Vertrag 0009): woher der Schlüssel einer Quelle käme und ob er zu haben ist.</summary>
    private static string Key(JsonElement source)
    {
        var problem = Text(source, "keyProblem");
        return Text(source, "key") switch
        {
            "store" when problem.Length == 0 => "gespeichert",
            "store" when problem == SecretRules.LockedProblem => "Speicher zu",
            "store" => "nicht lesbar",
            "variable" when problem.Length == 0 => $"Variable {Text(source, "keyVariable")}",
            "variable" => "fehlt",
            _ => "-",
        };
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

        var rows = new List<string[]> { (string[])["QUELLE", "ART", "ZUSTAND", "MODELLE", "SCHLÜSSEL", "ADRESSE"] };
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
                Key(source),
                Text(source, "endpoint") + (detail.Length == 0 ? string.Empty : $"  ({detail})"),
            ]);
        }

        var widths = Enumerable.Range(0, 5).Select(column => rows.Max(row => row[column].Length)).ToArray();
        foreach (var row in rows)
        {
            output.WriteLine(
                $"{row[0].PadRight(widths[0])}  {row[1].PadRight(widths[1])}  {row[2].PadRight(widths[2])}  "
                + $"{row[3].PadRight(widths[3])}  {row[4].PadRight(widths[4])}  {row[5]}");
        }
    }

    private static string Text(JsonElement source, string name) =>
        source.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString() ?? string.Empty
            : string.Empty;
}
