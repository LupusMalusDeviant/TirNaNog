using System.Text.Json;
using TirNaNog.Core;
using TirNaNog.Protocol;

namespace TirNaNog.Commands;

/// <summary>
/// Befehl skills: zeigt, wie die Skills zwischen der Quelle und dem Ziel des Abgleichs stehen, schreibt mit
/// <c>sync</c> nach Rückfrage, was der Plan nennt, und nimmt mit <c>exclude</c> und <c>include</c> einen
/// Skill aus oder wieder auf (Vertrag 0006). Schreibt nur in die übergebenen Writer, nie direkt auf die
/// Console.
/// </summary>
internal static class Skills
{
    public const string OnlyOption = "--only";

    public const string ForceOption = "--force";

    public const string YesSwitch = "--yes";

    private static readonly string[] Header = ["SKILL", "STAND", "AKTION", "DATEIEN", "HINWEISE"];

    public static ExitCode Run(IReadOnlyList<string> args, TextWriter output, TextWriter error)
    {
        var parsed = Arguments.Parse(args, [Remote.JsonSwitch, YesSwitch], [OnlyOption, ForceOption], out var problem);
        if (parsed is null)
        {
            error.WriteLine($"skills: {problem}");
            return ExitCode.Usage;
        }

        var json = parsed.Has(Remote.JsonSwitch);
        var only = parsed.Values(OnlyOption);
        var force = parsed.Values(ForceOption);
        if (parsed.Rest is not ["sync"] && (parsed.Has(YesSwitch) || only.Count > 0 || force.Count > 0))
        {
            error.WriteLine($"skills: {OnlyOption}, {ForceOption} und {YesSwitch} gehören zu sync");
            return ExitCode.Usage;
        }

        switch (parsed.Rest)
        {
            case []:
                return Remote.Call(
                    "skills", Methods.SkillsStatus, null, json, output, error, report => Show(Report(report), output));

            case ["sync"]:
                return Sync(only, force, parsed.Has(YesSwitch), json, output, error);

            case ["exclude", var name]:
                return Exclude(name, excluded: true, json, output, error);

            case ["include", var name]:
                return Exclude(name, excluded: false, json, output, error);

            default:
                error.WriteLine("skills: erwartet nichts, sync, exclude <name> oder include <name>");
                return ExitCode.Usage;
        }
    }

    private static SkillReport Report(JsonElement report) =>
        report.Deserialize(ProtocolJson.Default.SkillReport) ?? throw new JsonException("Leerer Bericht.");

    private static ExitCode Exclude(string name, bool excluded, bool json, TextWriter output, TextWriter error) =>
        Remote.Call(
            excluded ? "skills exclude" : "skills include",
            Methods.SkillsExclude,
            RpcConnection.ToElement(new SkillsExcludeParams(name, excluded), ProtocolJson.Default.SkillsExcludeParams),
            json,
            output,
            error,
            report =>
            {
                var entry = Report(report).Entries.FirstOrDefault(e => e.Name == name);
                var stand = entry is null
                    ? "in der Quelle gibt es ihn nicht"
                    : $"{SkillRules.Label(entry.State)}, Aktion: {SkillRules.Label(entry.Action)}";
                output.WriteLine($"{name}  {(excluded ? "ausgenommen" : "wieder dabei")} ({stand})");
            });

    /// <summary>Zeigt den Plan, fragt nach und gibt ihn mit seiner Prüfsumme frei (Vertrag 0006, Regel 7).</summary>
    private static ExitCode Sync(
        IReadOnlyList<string> only, IReadOnlyList<string> force, bool yes, bool json, TextWriter output, TextWriter error)
    {
        if (json && !yes)
        {
            error.WriteLine($"skills sync: mit {Remote.JsonSwitch} wird nicht nachgefragt; zum Schreiben {YesSwitch} angeben");
            return ExitCode.Usage;
        }

        SkillReport? shown = null;
        var read = Remote.Call("skills sync", Methods.SkillsStatus, null, json: false, output, error, report => shown = Report(report));
        if (shown is null)
        {
            return read;
        }

        if (shown.Problem is { } blocked)
        {
            error.WriteLine($"skills sync: {blocked}");
            return ExitCode.Failed;
        }

        if (Steps(shown, only, force, out var problem) is not { } steps)
        {
            error.WriteLine($"skills sync: {problem}");
            return ExitCode.Failed;
        }

        var conflicts = shown.Entries.Count(e => e.Action == SkillAction.Conflict && !force.Contains(e.Name));
        if (steps.Count == 0)
        {
            if (json)
            {
                output.WriteLine(JsonSerializer.Serialize(shown, ProtocolJson.Default.SkillReport));
            }
            else
            {
                output.WriteLine(conflicts == 0 ? "Nichts zu tun." : $"Nichts zu tun. {Conflicts(conflicts)}");
            }

            return ExitCode.Ok;
        }

        if (!json)
        {
            Table(steps.Select(step => Row(step.Entry, step.Action)), output);
            output.WriteLine();
            output.WriteLine($"Ziel: {shown.Target}");
            output.WriteLine($"Plan: {Count(steps)}.{(conflicts == 0 ? string.Empty : " " + Conflicts(conflicts))}");
        }

        if (!yes)
        {
            var host = Cli.Host;
            if (host.InputRedirected)
            {
                error.WriteLine($"skills sync: Nichts geschrieben. Ohne Terminal braucht das Schreiben {YesSwitch}.");
                return ExitCode.Failed;
            }

            output.Write("Schreiben? [j/N] ");
            output.Flush();
            if ((host.Input.ReadLine() ?? string.Empty).Trim().ToLowerInvariant() is not ("j" or "ja" or "y" or "yes"))
            {
                output.WriteLine("Nichts geschrieben.");
                return ExitCode.Ok;
            }
        }

        var failed = 0;
        var code = Remote.Call(
            "skills sync",
            Methods.SkillsApply,
            RpcConnection.ToElement(
                new SkillsApplyParams(shown.PlanId, only.Count == 0 ? null : only, force.Count == 0 ? null : force),
                ProtocolJson.Default.SkillsApplyParams),
            json,
            output,
            error,
            report =>
            {
                var after = Report(report);
                foreach (var entry in after.Entries.Where(e => e.Problem is not null && steps.Any(s => s.Entry.Name == e.Name)))
                {
                    failed++;
                    error.WriteLine($"skills sync: {entry.Name}: {entry.Problem}");
                }

                output.WriteLine(failed == 0 ? "Geschrieben." : $"Geschrieben bis auf {failed}.");
            });
        return failed > 0 ? ExitCode.Failed : code;
    }

    /// <summary>
    /// Was dieser Aufruf schriebe: der Plan des Berichts, eingeschränkt durch --only, erweitert um --force.
    /// Der Dienst prüft dasselbe noch einmal; hier steht es, damit der Fehler vor der Rückfrage kommt.
    /// </summary>
    private static List<(SkillEntry Entry, SkillAction Action)>? Steps(
        SkillReport report, IReadOnlyList<string> only, IReadOnlyList<string> force, out string? problem)
    {
        problem = null;
        foreach (var name in only.Concat(force))
        {
            if (report.Entries.All(e => e.Name != name))
            {
                problem = $"Den Skill „{name}“ nennt der Bericht nicht.";
                return null;
            }
        }

        foreach (var name in force)
        {
            if (report.Entries.Single(e => e.Name == name).State != SkillState.Touched)
            {
                problem = $"„{name}“ ist nicht im Ziel von Hand geändert; mit {ForceOption} freigeben lässt sich nur das.";
                return null;
            }
        }

        var steps = new List<(SkillEntry Entry, SkillAction Action)>();
        foreach (var entry in report.Entries)
        {
            if (only.Count > 0 && !only.Contains(entry.Name))
            {
                continue;
            }

            if (entry.Action is SkillAction.Copy or SkillAction.Update or SkillAction.Remove)
            {
                steps.Add((entry, entry.Action));
            }
            else if (force.Contains(entry.Name))
            {
                // Was mit einem freigegebenen Konflikt geschieht, entscheidet der Dienst: die Quelle gewinnt, oder er räumt weg.
                steps.Add((entry, SkillAction.Update));
            }
        }

        return steps;
    }

    private static string Count(List<(SkillEntry Entry, SkillAction Action)> steps)
    {
        var forced = steps.Count(s => s.Entry.Action == SkillAction.Conflict);
        var parts = new List<string>
        {
            $"{steps.Count(s => s.Action == SkillAction.Copy)} kopieren",
            $"{steps.Count(s => s.Action == SkillAction.Update) - forced} erneuern",
            $"{steps.Count(s => s.Action == SkillAction.Remove)} entfernen",
        };
        if (forced > 0)
        {
            parts.Add($"{forced} von Hand geänderte überschreiben");
        }

        return string.Join(", ", parts);
    }

    private static string Conflicts(int count) =>
        count == 1 ? "1 Konflikt bleibt liegen." : $"{count} Konflikte bleiben liegen.";

    private static void Show(SkillReport report, TextWriter output)
    {
        if (report.Entries.Count > 0)
        {
            Table(report.Entries.Select(entry => Row(entry, entry.Action)), output);
            output.WriteLine();
        }
        else if (report.Problem is null)
        {
            output.WriteLine("Keine Skills in der Quelle.");
            output.WriteLine();
        }

        output.WriteLine($"Quelle: {report.Source}");
        output.WriteLine($"Ziel:   {report.Target}");
        Readers("Aus der Quelle liest:", report, SkillReads.Source, output);
        Readers("Aus dem Ziel liest:  ", report, SkillReads.Target, output);
        if (report.Problem is { } problem)
        {
            output.WriteLine($"Achtung: {problem}");
        }
        else if (report.Entries.Any(e => e.Action is SkillAction.Copy or SkillAction.Update or SkillAction.Remove))
        {
            output.WriteLine($"Schreiben nach Rückfrage: {Cli.Name} skills sync");
        }
    }

    private static void Readers(string label, SkillReport report, SkillReads side, TextWriter output)
    {
        var names = report.Readers.Where(r => r.Reads == side || r.Reads == SkillReads.Both).Select(r => r.HarnessId).ToList();
        output.WriteLine($"{label} {(names.Count == 0 ? "-" : string.Join(", ", names))}");
    }

    private static string[] Row(SkillEntry entry, SkillAction action) =>
    [
        entry.Name,
        SkillRules.Label(entry.State),
        action == entry.Action ? SkillRules.Label(action) : "überschreiben",
        entry.Files.ToString(System.Globalization.CultureInfo.InvariantCulture),
        entry.Problem ?? (entry.Hints.Count == 0 ? "-" : string.Join(", ", entry.Hints.Select(SkillRules.Label))),
    ];

    private static void Table(IEnumerable<string[]> entries, TextWriter output)
    {
        List<string[]> rows = [Header, .. entries];
        var widths = Enumerable.Range(0, Header.Length - 1).Select(column => rows.Max(row => row[column].Length)).ToArray();
        foreach (var row in rows)
        {
            output.WriteLine(
                string.Join("  ", row.Take(widths.Length).Select((cell, column) => cell.PadRight(widths[column]))) + "  " + row[^1]);
        }
    }
}
