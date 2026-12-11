using System.Text.Json;
using TirNaNog.Core;
using TirNaNog.Protocol;

namespace TirNaNog.Commands;

/// <summary>
/// Befehl cli: die CLIs zeigen, die der Hub kennt, die Beschreibung einer weiteren aufnehmen oder eine
/// eigene wieder herausnehmen (Vertrag 0008, Teil A), eine CLI ab- oder anschalten (Regel 14) und sie
/// installieren, aktualisieren oder entfernen lassen (Teil B). Der Befehl selbst installiert und entfernt
/// nichts: er zeigt den Plan des Dienstes, fragt nach und gibt genau die gezeigte Befehlszeile frei; sie
/// läuft dann als sichtbare Sitzung des Dienstes. Schreibt nur in die übergebenen Writer, nie direkt auf
/// die Console.
/// </summary>
internal static class Clis
{
    public const string YesSwitch = "--yes";
    public const string ClearSwitch = "--clear";
    public const string WayOption = "--way";

    /// <summary>Die Größe des Terminals einer Verwaltungssitzung, bis ein Fenster sie anzeigt.</summary>
    private const int Cols = 120;
    private const int Rows = 30;

    private static readonly string[] Header = ["CLI", "HERKUNFT", "AN", "FASSUNG", "WEG", "NEU", "NAME"];

    public static ExitCode Run(IReadOnlyList<string> args, TextWriter output, TextWriter error)
    {
        var parsed = Arguments.Parse(args, [Remote.JsonSwitch, YesSwitch, ClearSwitch], [WayOption], out var problem);
        if (parsed is null)
        {
            error.WriteLine($"cli: {problem}");
            return ExitCode.Usage;
        }

        var json = parsed.Has(Remote.JsonSwitch);
        var part = parsed.Rest.Count > 0 ? parsed.Rest[0] : null;
        var maintains = part is "install" or "update" or "remove";
        if (!maintains && (parsed.Has(YesSwitch) || parsed.Value(WayOption) is not null))
        {
            error.WriteLine($"cli: {YesSwitch} und {WayOption} gehören zu install, update und remove");
            return ExitCode.Usage;
        }

        if (part != "way" && parsed.Has(ClearSwitch))
        {
            error.WriteLine($"cli: {ClearSwitch} gehört zu way");
            return ExitCode.Usage;
        }

        switch (parsed.Rest)
        {
            case ["install", var harnessId]:
                return Maintain(MaintenanceAction.Install, harnessId, parsed.Value(WayOption), parsed.Has(YesSwitch), json, output, error);

            case ["update", var harnessId]:
                return Maintain(MaintenanceAction.Update, harnessId, parsed.Value(WayOption), parsed.Has(YesSwitch), json, output, error);

            case ["remove", var harnessId]:
                return Maintain(MaintenanceAction.Remove, harnessId, parsed.Value(WayOption), parsed.Has(YesSwitch), json, output, error);

            case ["way", var harnessId, var way] when !parsed.Has(ClearSwitch):
                return SetWay(harnessId, way, json, output, error);

            case ["way", var harnessId] when parsed.Has(ClearSwitch):
                return SetWay(harnessId, null, json, output, error);

            case ["check", var harnessId]:
                return Remote.Call(
                    "cli check",
                    Methods.HarnessCheck,
                    RpcConnection.ToElement(new HarnessIdParams(harnessId), ProtocolJson.Default.HarnessIdParams),
                    json,
                    output,
                    error,
                    harness => Checked(harness, output));

            case ["ls"]:
                return Remote.Call("cli ls", Methods.HarnessList, null, json, output, error, harnesses => Show(harnesses, output));

            case ["add", var file]:
                return Add(file, json, output, error);

            case ["forget", var harnessId]:
                return Remote.Call(
                    "cli forget",
                    Methods.HarnessForget,
                    RpcConnection.ToElement(new HarnessIdParams(harnessId), ProtocolJson.Default.HarnessIdParams),
                    json,
                    output,
                    error,
                    _ => output.WriteLine($"{harnessId}  vergessen; das Programm ist noch auf dem Rechner"));

            case ["enable", var harnessId]:
                return SetEnabled(harnessId, enabled: true, json, output, error);

            case ["disable", var harnessId]:
                return SetEnabled(harnessId, enabled: false, json, output, error);

            default:
                error.WriteLine(
                    "cli: erwartet ls, add <datei>, forget <cli>, enable <cli>, disable <cli>, install <cli>, update <cli>, "
                    + $"remove <cli>, check <cli> oder way <cli> <weg> (oder way <cli> {ClearSwitch})");
                return ExitCode.Usage;
        }
    }

    /// <summary>
    /// Installieren, Aktualisieren, Entfernen (Regel 8): den Plan des Dienstes zeigen, nachfragen und genau die
    /// gezeigte Befehlszeile freigeben. Hat der Dienst bis zur Freigabe eine andere gebaut, lehnt er ab.
    /// </summary>
    private static ExitCode Maintain(
        MaintenanceAction action, string harnessId, string? way, bool yes, bool json, TextWriter output, TextWriter error)
    {
        var command = "cli " + Word(action);
        if (json && !yes)
        {
            error.WriteLine($"{command}: mit {Remote.JsonSwitch} wird nicht nachgefragt; zum Ausführen {YesSwitch} angeben");
            return ExitCode.Usage;
        }

        MaintenancePlan? plan = null;
        var read = Remote.Call(
            command,
            Methods.HarnessPlan,
            RpcConnection.ToElement(new HarnessPlanParams(harnessId, action, way), ProtocolJson.Default.HarnessPlanParams),
            json: false,
            output,
            error,
            result => plan = result.Deserialize(ProtocolJson.Default.MaintenancePlan));
        if (plan is null)
        {
            return read == ExitCode.Ok ? ExitCode.Failed : read;
        }

        if (plan.Command is not { } line)
        {
            // Der Hub führt nichts aus: der Plan sagt, warum, oder was der Nutzer selbst tut.
            if (json)
            {
                output.WriteLine(JsonSerializer.Serialize(plan, ProtocolJson.Default.MaintenancePlan));
            }

            error.WriteLine($"{command}: {plan.Blocked ?? plan.Manual ?? "Der Hub führt dafür nichts aus."}");
            if (plan.Sessions.Count > 0)
            {
                error.WriteLine($"Laufende Sitzungen: {string.Join(", ", plan.Sessions)} (Stand: {Cli.Name} ls)");
            }

            return ExitCode.Failed;
        }

        if (!json)
        {
            output.WriteLine($"Weg: {WayText(plan.Way)}");
            output.WriteLine($"Befehl: {McpRules.Line(line)}");
            if (plan.Stays.Count > 0)
            {
                output.WriteLine($"Bleibt: {string.Join("; ", plan.Stays)}");
            }

            output.WriteLine("Der Befehl läuft als Sitzung im Hub; Rückfragen beantwortest du dort im Terminal.");
        }

        if (!yes && !Confirm(command, output, error))
        {
            return Cli.Host.InputRedirected ? ExitCode.Failed : ExitCode.Ok;
        }

        return Remote.Call(
            command,
            Methods.HarnessRun,
            RpcConnection.ToElement(
                new HarnessRunParams(harnessId, action, plan.Way ?? string.Empty, line, Cols, Rows), ProtocolJson.Default.HarnessRunParams),
            json,
            output,
            error,
            session =>
            {
                output.WriteLine($"{Text(session, "id")}  gestartet: {Text(session, "title")}");
                output.WriteLine($"Ansehen in der Oberfläche; ob der Befehl durch ist, zeigt: {Cli.Name} ls --all");
            });
    }

    /// <summary>Nennt dem Dienst den Weg, auf dem eine CLI installiert ist, oder nimmt die Angabe zurück (Regel 10).</summary>
    private static ExitCode SetWay(string harnessId, string? way, bool json, TextWriter output, TextWriter error) =>
        Remote.Call(
            "cli way",
            Methods.HarnessSetWay,
            RpcConnection.ToElement(new HarnessSetWayParams(harnessId, way), ProtocolJson.Default.HarnessSetWayParams),
            json,
            output,
            error,
            harness => output.WriteLine(way is null
                ? $"{harnessId}  Angabe zurückgenommen; Weg jetzt: {WayText(Text(harness, "way"))}"
                : $"{harnessId}  Weg: {WayText(Text(harness, "way"))}"));

    /// <summary>Was der Paketverwalter zur neuesten Fassung gesagt hat (Regel 17).</summary>
    private static void Checked(JsonElement harness, TextWriter output)
    {
        var id = Text(harness, "id");
        var installed = Version(harness);
        var latest = Text(harness, "latest");
        var way = WayText(Text(harness, "way"));
        if (latest == installed)
        {
            output.WriteLine($"{id}  aktuell: {installed} ist laut {way} die neueste Fassung");
        }
        else
        {
            output.WriteLine($"{id}  installiert {installed}, neueste laut {way}: {latest}");
            output.WriteLine($"Aktualisieren mit: {Cli.Name} cli update {id}");
        }
    }

    private static bool Confirm(string command, TextWriter output, TextWriter error)
    {
        var host = Cli.Host;
        if (host.InputRedirected)
        {
            error.WriteLine($"{command}: Nichts ausgeführt. Ohne Terminal braucht das {YesSwitch}.");
            return false;
        }

        output.Write("Ausführen? [j/N] ");
        output.Flush();
        if ((host.Input.ReadLine() ?? string.Empty).Trim().ToLowerInvariant() is "j" or "ja" or "y" or "yes")
        {
            return true;
        }

        output.WriteLine("Nichts ausgeführt.");
        return false;
    }

    private static string Word(MaintenanceAction action) => action switch
    {
        MaintenanceAction.Install => "install",
        MaintenanceAction.Update => "update",
        _ => "remove",
    };

    private static string WayText(string? way) => way switch
    {
        null or "" => "unbekannt",
        MaintenanceWays.Own => "eigener Befehl der CLI",
        _ => way,
    };

    /// <summary>Schaltet eine CLI ab oder an (Regel 14). Auf der Platte ändert das nichts.</summary>
    private static ExitCode SetEnabled(string harnessId, bool enabled, bool json, TextWriter output, TextWriter error) =>
        Remote.Call(
            enabled ? "cli enable" : "cli disable",
            Methods.HarnessSetEnabled,
            RpcConnection.ToElement(new HarnessSetEnabledParams(harnessId, enabled), ProtocolJson.Default.HarnessSetEnabledParams),
            json,
            output,
            error,
            _ => output.WriteLine(enabled
                ? $"{harnessId}  angeschaltet"
                : $"{harnessId}  abgeschaltet; laufende Sitzungen laufen weiter, das Programm bleibt auf dem Rechner"));

    /// <summary>Liest die Datei und reicht ihren Inhalt dem Dienst; der prüft ihn und legt ihn ab.</summary>
    private static ExitCode Add(string file, bool json, TextWriter output, TextWriter error)
    {
        string text;
        try
        {
            var path = Path.GetFullPath(file, Cli.Host.Cwd);
            var info = new FileInfo(path);
            if (!info.Exists)
            {
                error.WriteLine($"cli add: Die Datei gibt es nicht: {path}");
                return ExitCode.Failed;
            }

            if (info.Length > HarnessDescriptionRules.MaxBytes)
            {
                error.WriteLine($"cli add: Die Datei ist größer als {HarnessDescriptionRules.MaxBytes / 1024} KiB; eine Beschreibung ist das nicht.");
                return ExitCode.Failed;
            }

            text = File.ReadAllText(path);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            error.WriteLine($"cli add: Die Datei ließ sich nicht lesen: {file}");
            return ExitCode.Failed;
        }

        return Remote.Call(
            "cli add",
            Methods.HarnessDescribe,
            RpcConnection.ToElement(new HarnessDescribeParams(text), ProtocolJson.Default.HarnessDescribeParams),
            json,
            output,
            error,
            harness => Added(harness, output));
    }

    private static void Added(JsonElement harness, TextWriter output)
    {
        var id = Text(harness, "id");
        if (harness.TryGetProperty("installed", out var installed) && installed.ValueKind == JsonValueKind.True)
        {
            output.WriteLine($"{id}  aufgenommen: {Text(harness, "name")}, Fassung {Version(harness)}");
            output.WriteLine($"Starten mit: {Cli.Name} new --profile {id}-eigen");
        }
        else
        {
            output.WriteLine($"{id}  aufgenommen: {Text(harness, "name")}. Das Programm ist auf diesem Rechner nicht zu finden.");
        }
    }

    private static void Show(JsonElement harnesses, TextWriter output)
    {
        var rows = new List<string[]> { Header };
        foreach (var harness in harnesses.EnumerateArray())
        {
            var problem = Text(harness, "problem");
            var enabled = !harness.TryGetProperty("enabled", out var on) || on.ValueKind != JsonValueKind.False;
            string version;
            if (problem.Length > 0)
            {
                version = "ungültig";
            }
            else if (!enabled)
            {
                // Eine abgeschaltete CLI sucht der Dienst nicht; ob sie da ist, weiß er nicht.
                version = "-";
            }
            else if (harness.TryGetProperty("installed", out var installed) && installed.ValueKind == JsonValueKind.True)
            {
                version = Version(harness);
            }
            else
            {
                version = "nicht installiert";
            }

            // WEG: wie die CLI auf den Rechner kam, soweit der Hub es weiß. NEU: was der Paketverwalter bei der
            // letzten Auskunft (cli check) als neueste Fassung nannte; ohne Auskunft steht dort nichts.
            var way = Text(harness, "way");
            var latest = Text(harness, "latest");
            rows.Add(
            [
                Text(harness, "id"),
                Origin(Text(harness, "origin")),
                enabled ? "ja" : "nein",
                version,
                way.Length > 0 ? way : "-",
                latest.Length == 0 ? "-" : latest == Text(harness, "version") ? "aktuell" : latest,
                Text(harness, "name") + (problem.Length == 0 ? string.Empty : $"  ({problem})"),
            ]);
        }

        var widths = Enumerable.Range(0, Header.Length - 1).Select(column => rows.Max(row => row[column].Length)).ToArray();
        foreach (var row in rows)
        {
            output.WriteLine(
                string.Join("  ", row.Take(widths.Length).Select((cell, column) => cell.PadRight(widths[column]))) + "  " + row[^1]);
        }
    }

    private static string Origin(string origin) => origin switch
    {
        "builtin" => "eingebaut",
        "catalog" => "Katalog",
        "own" => "eigen",
        _ => origin,
    };

    private static string Version(JsonElement harness) =>
        Text(harness, "version") is { Length: > 0 } version ? version : "unbekannt";

    private static string Text(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString() ?? string.Empty
            : string.Empty;
}
