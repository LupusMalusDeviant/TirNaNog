using System.Security.Principal;

namespace TirNaNog.Protocol;

/// <summary>Der eigene Datenordner (Vertrag 0001). Dienst und Oberfläche rechnen ihn gleich aus.</summary>
public static class DataPaths
{
    /// <summary>Überschreibt den Datenordner; für Tests und für einen zweiten Dienst neben dem eigentlichen.</summary>
    public const string OverrideVariable = "TIRNANOG_DATA";

    /// <summary>%LOCALAPPDATA%\TirNaNog, sofern nichts anderes verlangt ist.</summary>
    public static string Root()
    {
        var overridden = Environment.GetEnvironmentVariable(OverrideVariable);
        return string.IsNullOrWhiteSpace(overridden)
            ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "TirNaNog")
            : overridden;
    }
}

/// <summary>Namen der Pipes aus Vertrag 0002. Dienst und Clients rechnen sie gleich aus.</summary>
public static class PipeNames
{
    /// <summary>Überschreibt den Namen des Steuerkanals; für Tests, die einen eigenen Dienst starten.</summary>
    public const string OverrideVariable = "TIRNANOG_PIPE";

    /// <summary>Der Steuerkanal: tirnanog-&lt;SID&gt; des angemeldeten Nutzers.</summary>
    public static string Control()
    {
        var overridden = Environment.GetEnvironmentVariable(OverrideVariable);
        return string.IsNullOrWhiteSpace(overridden) ? $"tirnanog-{UserKey()}" : overridden;
    }

    /// <summary>Ein Datenkanal zu einem Steuerkanal; der Zusatz ist zufällig und nicht erratbar.</summary>
    public static string Data(string control) => $"{control}-pty-{Guid.NewGuid():N}";

    private static string UserKey()
    {
        if (OperatingSystem.IsWindows())
        {
            using var identity = WindowsIdentity.GetCurrent();
            if (identity.User is { } sid)
            {
                return sid.Value;
            }
        }

        return Environment.UserName;
    }
}
