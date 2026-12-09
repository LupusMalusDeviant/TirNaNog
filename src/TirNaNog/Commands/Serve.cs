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
    public static ExitCode Run(IReadOnlyList<string> args, TextWriter output, TextWriter error)
    {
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
        try
        {
            hub.RunAsync(stop.Token).GetAwaiter().GetResult();
        }
        finally
        {
            hub.DisposeAsync().AsTask().GetAwaiter().GetResult();
        }

        output.WriteLine("Dienst beendet.");
        return ExitCode.Ok;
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
            error.WriteLine($"serve: Die Pipe {host.PipeName} ist belegt, aber dort antwortet kein Dienst.");
        }

        return ExitCode.Failed;
    }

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
