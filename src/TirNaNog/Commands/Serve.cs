using System.Runtime.InteropServices;
using TirNaNog.Dienst;
using TirNaNog.Protocol;

namespace TirNaNog.Commands;

/// <summary>
/// Befehl serve: startet den Dienst und läuft, bis er beendet wird. Läuft schon einer, wird der gemeldet
/// und der Befehl endet mit 0 (Vertrag 0002). Schreibt nur in die übergebenen Writer.
/// </summary>
internal static class Serve
{
    /// <summary>Beendet den laufenden Dienst, statt einen zu starten (Vertrag 0002, hub.shutdown).</summary>
    public const string StopSwitch = "--stop";

    /// <summary>So lange wartet --stop auf die Pipe; ist dann keine da, läuft auch kein Dienst.</summary>
    private static readonly TimeSpan StopConnect = TimeSpan.FromSeconds(1);

    public static ExitCode Run(IReadOnlyList<string> args, TextWriter output, TextWriter error)
    {
        if (args is [StopSwitch])
        {
            return Stop(Cli.Host, output, error);
        }

        if (args.Count > 0)
        {
            error.WriteLine($"serve: unerwartete Argumente: {string.Join(' ', args)}");
            return ExitCode.Usage;
        }

        var host = Cli.Host;
        Hub hub;
        try
        {
            hub = host.OpenHub(new HubOptions(host.DataDir, host.PipeName), Cli.Version);
        }
        catch (HubAlreadyRunningException)
        {
            return ReportRunning(host, output, error);
        }
        catch (PlatformNotSupportedException e)
        {
            error.WriteLine($"serve: {e.Message}");
            return ExitCode.Failed;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or Microsoft.Data.Sqlite.SqliteException)
        {
            error.WriteLine($"serve: Der Datenordner {host.DataDir} ist nicht benutzbar: {e.Message}");
            return ExitCode.Failed;
        }

        using var stop = CancellationTokenSource.CreateLinkedTokenSource(host.Stop);
        void RequestStop(PosixSignalContext context)
        {
            // Nicht sofort sterben: erst die Sitzungen beenden und ablegen.
            context.Cancel = true;
            stop.Cancel();
        }

        using var interrupt = PosixSignalRegistration.Create(PosixSignal.SIGINT, RequestStop);
        using var terminate = PosixSignalRegistration.Create(PosixSignal.SIGTERM, RequestStop);
        using var hangup = PosixSignalRegistration.Create(PosixSignal.SIGHUP, RequestStop);

        output.WriteLine($"{Cli.Name} {Cli.Version}: Dienst läuft (Pipe {host.PipeName}, Daten {host.DataDir}).");
        output.WriteLine("Strg+C beendet ihn und alle seine Sitzungen.");
        output.Flush();
        var code = ExitCode.Ok;
        try
        {
            hub.RunAsync(stop.Token).GetAwaiter().GetResult();
        }
        catch (HubAcceptFailedException e)
        {
            // Der Dienst nimmt nichts mehr an und endet deshalb selbst (Vertrag 0002, zweiter Nachtrag vom
            // 2026-12-13): sichtbar, statt taub weiterzulaufen.
            error.WriteLine(
                $"serve: {e.Message} Der Dienst endet, mit ihm seine laufenden Sitzungen; sie stehen beim nächsten "
                + $"Start als „Dienst beendet“ in der Liste. Die Fehler stehen in {Path.Combine(host.DataDir, "logs", "dienst.log")}.");
            code = ExitCode.Failed;
        }
        finally
        {
            hub.DisposeAsync().AsTask().GetAwaiter().GetResult();
        }

        output.WriteLine("Dienst beendet.");
        return code;
    }

    /// <summary>
    /// Startet den Dienst nie: läuft keiner, wird das gemeldet, und der Befehl endet mit 0 – das Ziel, kein
    /// laufender Dienst, ist dann schon erreicht.
    /// </summary>
    private static ExitCode Stop(CliHost host, TextWriter output, TextWriter error)
    {
        try
        {
            var result = ShutdownAsync(host).GetAwaiter().GetResult();
            output.WriteLine(result.Sessions == 0
                ? "Der Dienst wird beendet; es lief keine Sitzung."
                : $"Der Dienst wird beendet, mit ihm {result.Sessions} laufende Sitzung(en). "
                    + "Sie stehen beim nächsten Start als „Dienst beendet“ in der Liste.");
            return ExitCode.Ok;
        }
        catch (HubNotAnsweringException)
        {
            // Die Pipe hält jemand: „kein Dienst" wäre falsch, und beendet ist damit nichts.
            error.WriteLine($"serve: {NobodyAnswers(host)}");
        }
        catch (TimeoutException)
        {
            output.WriteLine($"Es läuft kein Dienst (Pipe {host.PipeName}).");
            return ExitCode.Ok;
        }
        catch (RpcException e)
        {
            error.WriteLine($"serve: {e.Message}");
        }
        catch (IOException)
        {
            error.WriteLine("serve: Die Verbindung zum Dienst ist abgebrochen.");
        }

        return ExitCode.Failed;
    }

    private static async Task<ShutdownResult> ShutdownAsync(CliHost host)
    {
        var client = await HubClient.ConnectAsync(
            host.PipeName, Cli.Name, StopConnect, onNotification: null, host.Stop).ConfigureAwait(false);
        await using (client.ConfigureAwait(false))
        {
            return await client.ShutdownAsync(host.Stop).ConfigureAwait(false);
        }
    }

    private static ExitCode ReportRunning(CliHost host, TextWriter output, TextWriter error)
    {
        try
        {
            var running = HelloAsync(host).GetAwaiter().GetResult();
            output.WriteLine($"Der Dienst läuft bereits: Fassung {running.Version}, Prozess {running.Pid}, Pipe {host.PipeName}.");
            return ExitCode.Ok;
        }
        catch (RpcException e) when (e.Code == ErrorCodes.ProtocolMismatch)
        {
            error.WriteLine(
                $"serve: Auf {host.PipeName} läuft ein Dienst mit anderer Protokollfassung ({e.Message}) "
                + "Er muss beendet werden, bevor diese Fassung starten kann.");
        }
        catch (Exception e) when (e is TimeoutException or IOException)
        {
            error.WriteLine($"serve: {NobodyAnswers(host)}");
        }

        return ExitCode.Failed;
    }

    /// <summary>
    /// Was der Nutzer liest, wenn jemand die Pipe hält und auf die Anmeldung nicht antwortet (Vertrag 0002,
    /// Nachtrag vom 2026-12-13): ein Dienst, der hängt, oder ein fremdes Programm unter demselben Namen.
    /// </summary>
    internal static string NobodyAnswers(CliHost host) =>
        $"Die Pipe {host.PipeName} ist belegt, aber dort antwortet kein Dienst. "
        + $"Hängt ein Dienst, muss sein Prozess ({Cli.Name}) beendet werden.";

    private static async Task<HelloResult> HelloAsync(CliHost host)
    {
        var client = await HubClient.ConnectAsync(
            host.PipeName, Cli.Name, HubLauncher.StartTimeout, onNotification: null, host.Stop).ConfigureAwait(false);
        await using (client.ConfigureAwait(false))
        {
            return client.Hub;
        }
    }
}
