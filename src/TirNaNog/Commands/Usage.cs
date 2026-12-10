using System.Globalization;
using System.Text.Json;
using TirNaNog.Core;
using TirNaNog.Protocol;

namespace TirNaNog.Commands;

/// <summary>
/// Befehl usage: der Stand der Abos, wie der Dienst ihn zuletzt gelesen hat (Vertrag 0005); mit --refresh
/// liest der Dienst vorher neu, was sich lesen lässt. Schreibt nur in die übergebenen Writer, nie direkt auf
/// die Console.
/// </summary>
internal static class Usage
{
    public const string RefreshSwitch = "--refresh";

    private static readonly string[] Header = ["CLI", "TARIF", "FENSTER", "VERBRAUCHT", "ZURÜCK AB", "STAND"];

    public static ExitCode Run(IReadOnlyList<string> args, TextWriter output, TextWriter error)
    {
        var parsed = Arguments.Parse(args, [Remote.JsonSwitch, RefreshSwitch], [], out var problem);
        if (parsed is null || parsed.Rest.Count > 0)
        {
            error.WriteLine($"usage: {problem ?? $"unerwartete Argumente: {string.Join(' ', parsed!.Rest)}"}");
            return ExitCode.Usage;
        }

        var refresh = parsed.Has(RefreshSwitch);
        return Remote.Call(
            "usage",
            refresh ? Methods.UsageRefresh : Methods.UsageList,
            refresh ? RpcConnection.ToElement(new UsageRefreshParams(), ProtocolJson.Default.UsageRefreshParams) : null,
            parsed.Has(Remote.JsonSwitch),
            output,
            error,
            reports => Show(reports.Deserialize(ProtocolJson.Default.IReadOnlyListUsageReport) ?? [], output));
    }

    private static void Show(IReadOnlyList<UsageReport> reports, TextWriter output)
    {
        if (reports.Count == 0)
        {
            output.WriteLine("Keine CLI installiert.");
            return;
        }

        var rows = new List<string[]> { Header };
        foreach (var report in reports)
        {
            var plan = report.Plan ?? "-";
            if (report.Windows.Count == 0)
            {
                rows.Add([report.HarnessId, plan, "-", "-", "-", Stand(report)]);
                continue;
            }

            foreach (var window in report.Windows)
            {
                rows.Add(
                [
                    report.HarnessId,
                    plan,
                    window.Group is null ? UsageRules.Label(window.Id) : $"{window.Group} · {UsageRules.Label(window.Id)}",
                    window.UsedPercent.ToString("0.0", CultureInfo.InvariantCulture).Replace('.', ',') + " %",
                    window.ResetsAt is { } reset ? Time(reset) : "-",
                    Stand(report),
                ]);
            }
        }

        var widths = Enumerable.Range(0, Header.Length - 1).Select(column => rows.Max(row => row[column].Length)).ToArray();
        foreach (var row in rows)
        {
            output.WriteLine(
                string.Join("  ", row.Take(widths.Length).Select((cell, column) => cell.PadRight(widths[column]))) + "  " + row[^1]);
        }
    }

    /// <summary>Von wann der Stand ist und ob er noch gilt; ohne Stand der Grund.</summary>
    private static string Stand(UsageReport report)
    {
        var text = report.State switch
        {
            UsageState.Fresh when report.AsOf is { } asOf => Time(asOf),
            UsageState.Stale when report.AsOf is { } asOf => $"alt, von {Time(asOf)}",
            UsageState.Unsupported => report.Problem ?? "nennt kein Kontingent",
            _ => $"unbekannt: {report.Problem ?? "kein Stand"}",
        };
        return report.State is UsageState.Fresh or UsageState.Stale && report.Problem is { } problem
            ? $"{text} ({problem})"
            : text;
    }

    /// <summary>Ein Zeitpunkt in der Zeit des Rechners, etwa „10.12. 15:00".</summary>
    internal static string Time(DateTimeOffset time) =>
        time.ToLocalTime().ToString("dd.MM. HH:mm", CultureInfo.InvariantCulture);
}
