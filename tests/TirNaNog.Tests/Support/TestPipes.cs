using System.IO.Pipes;
using System.Runtime.Versioning;
using System.Security.AccessControl;
using System.Security.Principal;

namespace TirNaNog.Tests.Support;

/// <summary>
/// Pipes für Tests, die selbst einen Dienst nachstellen. Der Client des Hubs verbindet sich nur mit einer
/// Pipe, die der Kennung des Nutzers gehört (Vertrag 0002, Nachtrag vom 2026-12-12). Eine Pipe mit den
/// Vorgaben von Windows gehört bei erhöhten Rechten der Gruppe der Administratoren, etwa in der CI.
/// </summary>
internal static class TestPipes
{
    /// <summary>Eine Instanz, die dem angemeldeten Nutzer gehört, wie der Dienst sie anlegt.</summary>
    public static NamedPipeServerStream OwnedByUser(string name) =>
        OperatingSystem.IsWindows()
            ? OwnedByUserOnWindows(name)
            : new NamedPipeServerStream(name, PipeDirection.InOut, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous);

    /// <summary>Besitzer und Zugriffsregeln der Pipe, mit der <paramref name="client"/> verbunden ist.</summary>
    [SupportedOSPlatform("windows")]
    public static (SecurityIdentifier? Owner, IReadOnlyList<PipeAccessRule> Rules) SecurityOf(NamedPipeClientStream client)
    {
        var security = client.GetAccessControl();
        return (
            (SecurityIdentifier?)security.GetOwner(typeof(SecurityIdentifier)),
            [.. security.GetAccessRules(includeExplicit: true, includeInherited: true, typeof(SecurityIdentifier)).Cast<PipeAccessRule>()]);
    }

    [SupportedOSPlatform("windows")]
    public static SecurityIdentifier CurrentUser()
    {
        using var identity = WindowsIdentity.GetCurrent();
        return identity.User!;
    }

    /// <summary>Ob der Prozess einen anderen Besitzer vorgibt als den Nutzer: so ist es bei erhöhten Rechten.</summary>
    [SupportedOSPlatform("windows")]
    public static bool OwnerIsNotTheUser()
    {
        using var identity = WindowsIdentity.GetCurrent();
        return identity.Owner != identity.User;
    }

    [SupportedOSPlatform("windows")]
    private static NamedPipeServerStream OwnedByUserOnWindows(string name)
    {
        var user = CurrentUser();
        var security = new PipeSecurity();
        security.AddAccessRule(new PipeAccessRule(user, PipeAccessRights.FullControl, AccessControlType.Allow));
        security.SetOwner(user);
        return NamedPipeServerStreamAcl.Create(
            name, PipeDirection.InOut, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous, 0, 0, security);
    }
}
