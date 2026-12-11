using System.Text.Json;
using TirNaNog.Core;
using TirNaNog.Protocol;

namespace TirNaNog.Commands;

/// <summary>
/// Befehl cli: die CLIs zeigen, die der Hub kennt, die Beschreibung einer weiteren aufnehmen oder eine
/// eigene wieder herausnehmen (Vertrag 0008, Teil A), und eine CLI ab- oder anschalten (Regel 14).
/// Installiert und entfernt nichts. Schreibt nur in die übergebenen Writer, nie direkt auf die Console.
/// </summary>
internal static class Clis
{
    private static readonly string[] Header = ["CLI", "HERKUNFT", "AN", "FASSUNG", "NAME"];

    public static ExitCode Run(IReadOnlyList<string> args, TextWriter output, TextWriter error)
    {
        var parsed = Arguments.Parse(args, [Remote.JsonSwitch], [], out var problem);
        if (parsed is null)
        {
            error.WriteLine($"cli: {problem}");
            return ExitCode.Usage;
        }

        var json = parsed.Has(Remote.JsonSwitch);
        switch (parsed.Rest)
        {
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
                error.WriteLine("cli: erwartet ls, add <datei>, forget <cli>, enable <cli> oder disable <cli>");
                return ExitCode.Usage;
        }
    }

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

            rows.Add(
            [
                Text(harness, "id"),
                Origin(Text(harness, "origin")),
                enabled ? "ja" : "nein",
                version,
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
