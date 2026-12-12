using System.ComponentModel;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Security.AccessControl;
using System.Security.Principal;
using Microsoft.Win32.SafeHandles;

namespace TirNaNog.Dienst;

/// <summary>
/// Öffnet die Pipes des Dienstes (Vertrag 0002, Transport): nur für den angemeldeten Nutzer und nur von
/// diesem Rechner aus. <see cref="PipeOptions.CurrentUserOnly"/> regelt allein die Rechte; unter Windows ist
/// eine solche Pipe trotzdem über <c>\\rechner\pipe\name</c> erreichbar, für jeden, der sich über das Netz
/// als derselbe Nutzer anmeldet. Das schließt nur <c>PIPE_REJECT_REMOTE_CLIENTS</c>, und den Schalter reicht
/// die Laufzeit nicht durch. Deshalb legt diese Klasse die Pipe unter Windows selbst an. Besitzer und einzige
/// Zugriffsregel ist die Kennung des Nutzers; die Gegenseite prüft das in <c>LocalPipeClient</c>.
/// </summary>
internal static unsafe partial class LocalPipe
{
    private const uint AccessDuplex = 0x00000003;
    private const uint FlagOverlapped = 0x40000000;
    private const uint FlagFirstPipeInstance = 0x00080000;
    private const uint RejectRemoteClients = 0x00000008;
    private const uint UnlimitedInstances = 255;
    private const int ErrorAccessDenied = 5;

    /// <summary>
    /// Eine Instanz der Pipe für beide Richtungen, rohe Bytes, asynchron. Mit <paramref name="first"/> scheitert
    /// der Aufruf, wenn es die Pipe schon gibt: <see cref="UnauthorizedAccessException"/> oder
    /// <see cref="IOException"/>, wie bei der Laufzeit.
    /// </summary>
    public static NamedPipeServerStream Create(string pipeName, int maxInstances, bool first = false) =>
        OperatingSystem.IsWindows()
            ? CreateOnWindows(pipeName, maxInstances, first)
            : new NamedPipeServerStream(
                pipeName,
                PipeDirection.InOut,
                maxInstances,
                PipeTransmissionMode.Byte,
                PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly | (first ? PipeOptions.FirstPipeInstance : PipeOptions.None));

    [SupportedOSPlatform("windows")]
    private static NamedPipeServerStream CreateOnWindows(string pipeName, int maxInstances, bool first)
    {
        ArgumentException.ThrowIfNullOrEmpty(pipeName);

        // Besitzer ist der Nutzer, und nur er hat Zugriff. Die Laufzeit nimmt bei CurrentUserOnly den Besitzer
        // des Prozesses; läuft der mit erhöhten Rechten, ist das die Gruppe der Administratoren, und jeder
        // Administrator des Rechners käme hinein. Deshalb hier die Kennung des Nutzers selbst.
        byte[] descriptor;
        using (var identity = WindowsIdentity.GetCurrent())
        {
            var owner = identity.User ?? throw new IOException("Die Kennung des angemeldeten Nutzers ist nicht lesbar.");
            var security = new PipeSecurity();
            security.AddAccessRule(new PipeAccessRule(owner, PipeAccessRights.FullControl, AccessControlType.Allow));
            security.SetOwner(owner);
            descriptor = security.GetSecurityDescriptorBinaryForm();
        }

        var openMode = AccessDuplex | FlagOverlapped | (first ? FlagFirstPipeInstance : 0);
        var instances = maxInstances == NamedPipeServerStream.MaxAllowedServerInstances ? UnlimitedInstances : (uint)maxInstances;
        SafePipeHandle handle;
        int error;
        fixed (byte* pinned = descriptor)
        {
            var attributes = new SecurityAttributes { Length = (uint)sizeof(SecurityAttributes), Descriptor = pinned, InheritHandle = 0 };
            handle = CreateNamedPipeW(@"\\.\pipe\" + pipeName, openMode, RejectRemoteClients, instances, 0, 0, 0, &attributes);
            error = Marshal.GetLastPInvokeError();
        }

        if (handle.IsInvalid)
        {
            handle.Dispose();
            // Der HRESULT aus dem gemerkten Fehler: die Meldung zu holen überschreibt den letzten Fehler.
            var message = new Win32Exception(error).Message;
            throw error == ErrorAccessDenied
                ? new UnauthorizedAccessException(message)
                : new IOException(message, unchecked((int)0x80070000 | (error & 0xFFFF)));
        }

        try
        {
            return new NamedPipeServerStream(PipeDirection.InOut, isAsync: true, isConnected: false, handle);
        }
        catch
        {
            handle.Dispose();
            throw;
        }
    }

    [LibraryImport("kernel32.dll", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static partial SafePipeHandle CreateNamedPipeW(
        string name,
        uint openMode,
        uint pipeMode,
        uint maxInstances,
        uint outBufferSize,
        uint inBufferSize,
        uint defaultTimeout,
        SecurityAttributes* security);

    [StructLayout(LayoutKind.Sequential)]
    private struct SecurityAttributes
    {
        public uint Length;
        public void* Descriptor;
        public int InheritHandle;
    }
}
