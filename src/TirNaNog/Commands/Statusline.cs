using TirNaNog.Core;
using TirNaNog.Protocol;

namespace TirNaNog.Commands;

/// <summary>
/// Befehl statusline (Vertrag 0005, Regel 3): Claude Code ruft ihn als Befehl seiner Statuszeile und reicht
/// ihm bei jedem Zug JSON auf die Standardeingabe. Er meldet es dem Dienst (signal.report, Ereignis
/// "statusline") und schreibt den Stand, den der Dienst daraus hat, als eine Zeile. Wie ein Hook darf er die
/// CLI nie stören: immer Exit 0, höchstens eine Sekunde, er startet den Dienst nicht selbst, und ohne
/// Antwort des Dienstes schreibt er nichts.
/// </summary>
internal static class Statusline
{
    /// <summary>Der Name des Ereignisses; derselbe, den der Adapter für Claude Code nennt.</summary>
    public const string Event = "statusline";

    private static readonly TimeSpan Budget = TimeSpan.FromSeconds(1);

    public static ExitCode Run(IReadOnlyList<string> args, TextWriter output, TextWriter error)
    {
        var host = Cli.Host;
        var session = host.GetVariable("TIRNANOG_SESSION");
        var token = host.GetVariable("TIRNANOG_TOKEN");
        if (string.IsNullOrWhiteSpace(session) || string.IsNullOrWhiteSpace(token))
        {
            // Außerhalb einer Sitzung des Hubs gibt es nichts zu melden und nichts zu zeigen.
            return ExitCode.Ok;
        }

        try
        {
            using var limit = CancellationTokenSource.CreateLinkedTokenSource(host.Stop);
            limit.CancelAfter(host.HookBudget ?? Budget);
            var report = new SignalReportParams(session, token, Event, Signal.ReadPayload(host, limit.Token));
            if (ReportAsync(host, report, limit.Token).GetAwaiter().GetResult() is { Length: > 0 } line)
            {
                output.WriteLine(line);
            }
        }
        catch (Exception e) when (e is TimeoutException or IOException or RpcException or OperationCanceledException)
        {
            // Dienst nicht da, zu langsam oder anderer Meinung: die Statuszeile bleibt leer.
        }

        return ExitCode.Ok;
    }

    /// <summary>Meldet die Angaben und holt den Stand der CLI, zu der die Sitzung gehört.</summary>
    private static async Task<string> ReportAsync(CliHost host, SignalReportParams report, CancellationToken cancellationToken)
    {
        var client = await HubClient.ConnectAsync(
            host.PipeName, Cli.Name, host.HookBudget ?? Budget, onNotification: null, cancellationToken).ConfigureAwait(false);
        await using (client.ConfigureAwait(false))
        {
            await client.ReportSignalAsync(report, cancellationToken).ConfigureAwait(false);
            var session = await client.GetSessionAsync(report.SessionId, cancellationToken).ConfigureAwait(false);
            var usage = await client.ListUsageAsync(cancellationToken).ConfigureAwait(false);
            return usage.FirstOrDefault(u => u.HarnessId == session.HarnessId) is { } own
                ? UsageRules.Line(own.Windows)
                : string.Empty;
        }
    }
}
