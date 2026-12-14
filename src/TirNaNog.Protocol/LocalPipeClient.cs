using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Security.Principal;

namespace TirNaNog.Protocol;

/// <summary>
/// Verbindet mit einer Pipe des Dienstes auf diesem Rechner und stellt sicher, dass sie dem angemeldeten
/// Nutzer gehört (Vertrag 0002, Transport). Sonst könnte ein anderer Nutzer eine Pipe gleichen Namens
/// hinstellen und mitlesen, was Oberfläche und Befehlszeile schicken.
/// <para>
/// Unter Windows prüft diese Klasse selbst: <see cref="PipeOptions.CurrentUserOnly"/> vergleicht mit dem
/// Besitzer des Prozesses, und das ist bei erhöhten Rechten die Gruppe der Administratoren. Der Dienst legt
/// seine Pipes auf die Kennung des Nutzers an; mit ihr wird hier verglichen.
/// </para>
/// </summary>
internal static partial class LocalPipeClient
{
    public const string NotOwnedByUser = "Die Pipe gehört nicht dem angemeldeten Nutzer.";

    public static async Task<NamedPipeClientStream> ConnectAsync(string pipeName, TimeSpan timeout, CancellationToken cancellationToken)
    {
        var options = PipeOptions.Asynchronous | (OperatingSystem.IsWindows() ? PipeOptions.None : PipeOptions.CurrentUserOnly);
        var pipe = new NamedPipeClientStream(".", pipeName, PipeDirection.InOut, options);
        try
        {
            await pipe.ConnectAsync(timeout, cancellationToken).ConfigureAwait(false);
            if (OperatingSystem.IsWindows())
            {
                RequireOwnedByUser(pipe);
            }

            return pipe;
        }
        catch
        {
            await pipe.DisposeAsync().ConfigureAwait(false);
            throw;
        }
    }

    /// <summary>
    /// Wie oben, für den Steuerkanal. Dort heißt eine abgelaufene Frist „kein Dienst da", und wer das liest,
    /// startet einen. Das stimmt nicht, wenn es die Pipe gibt und nur keine ihrer Instanzen frei ist – ein
    /// Dienst, der nichts mehr annimmt, oder ein fremdes Programm unter demselben Namen: dann ist jemand da.
    /// Er bekommt <paramref name="takenTimeout"/>, um eine Instanz frei zu machen, wie ein Dienst, der gerade
    /// startet; danach endet der Versuch mit <see cref="HubNotAnsweringException"/> (Vertrag 0002, Nachtrag
    /// vom 2026-12-14). Verschwindet die Pipe in der Zeit, bleibt es bei <see cref="TimeoutException"/>.
    /// </summary>
    public static async Task<NamedPipeClientStream> ConnectAsync(
        string pipeName, TimeSpan timeout, TimeSpan takenTimeout, CancellationToken cancellationToken)
    {
        try
        {
            return await ConnectAsync(pipeName, timeout, cancellationToken).ConfigureAwait(false);
        }
        catch (TimeoutException) when (IsThere(pipeName))
        {
            // Weiter unten: wer da ist, bekommt die längere Frist.
        }

        if (takenTimeout > timeout)
        {
            try
            {
                return await ConnectAsync(pipeName, takenTimeout - timeout, cancellationToken).ConfigureAwait(false);
            }
            catch (TimeoutException) when (IsThere(pipeName))
            {
                // Immer noch belegt.
            }
        }

        throw new HubNotAnsweringException();
    }

    /// <summary>
    /// Gibt es die Pipe? Gefragt wird, ohne selbst zu verbinden, nachdem die Frist für das Öffnen abgelaufen
    /// ist: dann ist an ihr keine Instanz frei – oder es ist in genau diesem Augenblick eine frei geworden.
    /// In beiden Fällen ist jemand da. Außerhalb von Windows gibt es den Fall nicht: dort kommt eine
    /// Verbindung zustande, sobald jemand die Pipe hält, und es bleibt die Antwort aus.
    /// </summary>
    internal static bool IsThere(string pipeName)
    {
        if (!OperatingSystem.IsWindows())
        {
            return false;
        }

        // Gibt es keine Instanz, kehrt der Aufruf sofort zurück und nennt die Pipe als nicht gefunden.
        // Sonst wartet er die eine Millisekunde auf eine freie: er findet eine, oder er nennt, dass keine
        // frei wurde – oder etwas ganz anderes.
        var free = WaitNamedPipeW(@"\\.\pipe\" + pipeName, 1);
        return IsThere(free, Marshal.GetLastPInvokeError());
    }

    /// <summary>
    /// Was die Nachfrage ergeben hat: <paramref name="free"/>, wenn eine Instanz frei war, sonst der Fehler,
    /// den Windows nennt. Nur „nicht gefunden" heißt, dass es die Pipe nicht gibt. Jeder andere Fehler – keine
    /// Instanz frei, aber auch zu wenig Speicher oder kein Zugriff – sagt das nicht, und wer es daraus läse,
    /// meldete „kein Dienst da" oder startete einen zweiten, ohne es zu wissen (Vertrag 0002, dritter
    /// Nachtrag vom 2026-12-14).
    /// </summary>
    internal static bool IsThere(bool free, int error) => free || error != NotFound;

    /// <summary>ERROR_FILE_NOT_FOUND: so meldet WaitNamedPipe eine Pipe, von der es keine Instanz gibt.</summary>
    private const int NotFound = 2;

    [LibraryImport("kernel32.dll", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool WaitNamedPipeW(string name, uint timeout);

    /// <summary>Im Zweifel nein: ist Besitzer oder Nutzer nicht lesbar, gilt die Pipe als fremd.</summary>
    [SupportedOSPlatform("windows")]
    private static void RequireOwnedByUser(NamedPipeClientStream pipe)
    {
        var owner = pipe.GetAccessControl().GetOwner(typeof(SecurityIdentifier));
        using var identity = WindowsIdentity.GetCurrent();
        if (owner is null || identity.User is null || !owner.Equals(identity.User))
        {
            throw new UnauthorizedAccessException(NotOwnedByUser);
        }
    }
}
