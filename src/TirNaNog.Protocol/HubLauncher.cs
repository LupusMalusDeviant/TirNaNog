using System.ComponentModel;
using System.Diagnostics;
using System.Text.Json;

namespace TirNaNog.Protocol;

/// <summary>
/// Verbindet mit dem Dienst und startet ihn bei Bedarf selbst (Vertrag 0001, „Dienst nicht erreichbar").
/// Oberfläche und Befehlszeile gehen beide diesen Weg.
/// </summary>
public static class HubLauncher
{
    /// <summary>So lange darf ein laufender Dienst für die Verbindung brauchen, bevor er als fehlend gilt.</summary>
    public static readonly TimeSpan ProbeTimeout = TimeSpan.FromMilliseconds(400);

    /// <summary>
    /// So lange hat ein frisch gestarteter Dienst, um seine Pipe zu öffnen, und so lange einer, dessen Pipe
    /// schon offen ist, für seine Antwort auf die Anmeldung.
    /// </summary>
    public static readonly TimeSpan StartTimeout = TimeSpan.FromSeconds(15);

    /// <summary>
    /// Verbindet und meldet an. Antwortet kein Dienst und ist <paramref name="startService"/> gegeben, wird er
    /// damit gestartet und die Verbindung erneut versucht. Ohne Dienst endet der Aufruf mit
    /// <see cref="TimeoutException"/>. Öffnet sich die Pipe, ist jemand da: er hat für seine Antwort so
    /// lange Zeit wie ein Dienst, der gerade startet, und bleibt sie aus, wird kein zweiter gestartet – der
    /// Aufruf endet mit <see cref="HubNotAnsweringException"/> (Vertrag 0002, Nachtrag vom 2026-12-13). Dasselbe
    /// gilt für eine Pipe, die es gibt, an der aber keine Instanz frei wird (Nachtrag vom 2026-12-14).
    /// </summary>
    public static async Task<HubClient> ConnectAsync(
        string pipeName,
        string clientName,
        Action? startService,
        Action<string, JsonElement?>? onNotification,
        CancellationToken cancellationToken)
    {
        try
        {
            return await HubClient
                .ConnectAsync(pipeName, clientName, ProbeTimeout, StartTimeout, onNotification, cancellationToken)
                .ConfigureAwait(false);
        }
        catch (TimeoutException e) when (e is not HubNotAnsweringException && startService is not null)
        {
            // Kein Dienst da: selbst starten.
        }

        startService();
        return await HubClient.ConnectAsync(pipeName, clientName, StartTimeout, onNotification, cancellationToken)
            .ConfigureAwait(false);
    }

    /// <summary>
    /// Startet <c>tirnanog serve</c> abgekoppelt: der Dienst überlebt den Aufrufer und hängt an keinem seiner
    /// Ein- und Ausgabekanäle. Scheitert der Start, ist das eine <see cref="InvalidOperationException"/>
    /// mit dem Grund.
    /// </summary>
    public static void StartDetached(string executable)
    {
        var start = new ProcessStartInfo(executable, "serve");
        if (OperatingSystem.IsWindows())
        {
            // Über die Shell gestartet erbt der Dienst keine Handles: wer auf das Ende unserer Ausgabe
            // wartet, wartet nicht auf den Dienst.
            start.UseShellExecute = true;
            start.WindowStyle = ProcessWindowStyle.Hidden;
        }
        else
        {
            start.UseShellExecute = false;
            start.CreateNoWindow = true;
        }

        try
        {
            using var process = Process.Start(start);
        }
        catch (Exception e) when (e is Win32Exception or FileNotFoundException or InvalidOperationException)
        {
            throw new InvalidOperationException($"Der Dienst ließ sich nicht starten ({executable}): {e.Message}", e);
        }
    }
}
