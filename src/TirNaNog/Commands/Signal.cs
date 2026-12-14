using System.Text;
using System.Text.Json;
using TirNaNog.Protocol;

namespace TirNaNog.Commands;

/// <summary>
/// Befehl signal: meldet ein Ereignis der CLI an den Dienst (signal.report). Er läuft als Hook mitten in der
/// Arbeit einer CLI und darf sie nie stören: immer Exit 0, nichts auf der Standardausgabe, höchstens eine
/// halbe Sekunde, und er startet den Dienst nicht selbst (Vertrag 0002 und 0003).
/// </summary>
internal static class Signal
{
    private static readonly TimeSpan Budget = TimeSpan.FromMilliseconds(500);

    // Eine Nachricht über 1 MiB beendete die Verbindung; so große Angaben eines Hooks bleiben weg.
    private const int MaxPayloadBytes = 768 * 1024;

    public static ExitCode Run(IReadOnlyList<string> args, TextWriter output, TextWriter error)
    {
        var host = Cli.Host;
        var name = Arguments.Parse(args, [], ["--event"], out _)?.Value("--event");
        var session = host.GetVariable("TIRNANOG_SESSION");
        var token = host.GetVariable("TIRNANOG_TOKEN");
        if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(session) || string.IsNullOrWhiteSpace(token))
        {
            // Außerhalb einer Sitzung des Hubs gibt es nichts zu melden.
            return ExitCode.Ok;
        }

        try
        {
            using var limit = CancellationTokenSource.CreateLinkedTokenSource(host.Stop);
            limit.CancelAfter(host.HookBudget ?? Budget);
            ReportAsync(host, new SignalReportParams(session, token, name, ReadPayload(host, limit.Token)), limit.Token)
                .GetAwaiter().GetResult();
        }
        catch (Exception e) when (e is TimeoutException or IOException or RpcException or OperationCanceledException)
        {
            // Dienst nicht da, zu langsam oder anderer Meinung: die CLI arbeitet weiter.
        }

        return ExitCode.Ok;
    }

    private static async Task ReportAsync(CliHost host, SignalReportParams report, CancellationToken cancellationToken)
    {
        var client = await HubClient.ConnectAsync(
            host.PipeName, Cli.Name, host.HookBudget ?? Budget, onNotification: null, cancellationToken).ConfigureAwait(false);
        await using (client.ConfigureAwait(false))
        {
            await client.ReportSignalAsync(report, cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>Die Angaben des Hooks von der Standardeingabe, wenn sie JSON sind; sonst nichts.</summary>
    internal static JsonElement? ReadPayload(CliHost host, CancellationToken cancellationToken)
    {
        if (!host.InputRedirected)
        {
            return null;
        }

        try
        {
            // Die Standardeingabe kennt keinen Abbruch; hält ein Hook sie offen, endet das Warten trotzdem.
            var text = Task.Run(host.Input.ReadToEnd, cancellationToken).WaitAsync(cancellationToken).GetAwaiter().GetResult();
            if (string.IsNullOrWhiteSpace(text) || Encoding.UTF8.GetByteCount(text) > MaxPayloadBytes)
            {
                return null;
            }

            using var document = JsonDocument.Parse(text);
            return document.RootElement.Clone();
        }
        catch (Exception e) when (e is JsonException or IOException or OperationCanceledException)
        {
            return null;
        }
    }
}
