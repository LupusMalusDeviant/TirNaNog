using System.IO.Pipes;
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
internal static class LocalPipeClient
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
