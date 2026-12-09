using System.ComponentModel;
using System.Diagnostics;
using TirNaNog.Core;
using TirNaNog.Pty;

namespace TirNaNog.Dienst;

/// <summary>Startet, erkennt und beendet die Prozesse von Modell-Quellen (Vertrag 0004, Regeln 14 bis 16).</summary>
public interface ISourceProcesses
{
    /// <summary>Startet das Programm ohne Fenster; seine Ausgabe geht in <paramref name="logFile"/>.</summary>
    /// <exception cref="IOException">Der Start ist gescheitert; die Meldung nennt den Grund.</exception>
    SourceProcess Start(string program, IReadOnlyList<string> arguments, string logFile);

    /// <summary>Läuft genau dieser Prozess noch?</summary>
    bool IsAlive(SourceProcess process);

    /// <summary>Beendet den Prozess mit allem, was er gestartet hat.</summary>
    void Terminate(SourceProcess process);

    /// <summary>Der Name des Programms, das auf dem Port lauscht; null, wenn der Port frei ist.</summary>
    string? PortOwner(int port);
}

/// <summary>
/// Die Prozesse der Quellen auf dem wirklichen Rechner. Eine Quelle ist keine Sitzung: sie bekommt kein
/// Terminal, läuft unter dem Nutzer weiter, wenn der Dienst endet (E3 a), und sieht die Umgebung des
/// Dienstes ohne die Schlüsselvariablen.
/// </summary>
public sealed class SourceProcesses : ISourceProcesses
{
    /// <summary>So weit dürfen gemerkte und gelesene Startzeit auseinanderliegen.</summary>
    private static readonly TimeSpan Tolerance = TimeSpan.FromSeconds(2);

    /// <summary>
    /// Was eine Quelle von der Umgebung des Dienstes nicht sieht: die Schlüsselvariablen (Regel 14). Eine
    /// Quelle, die ins Netz weiterreicht, meldet sich mit ihrer eigenen Anmeldung an, nie mit einem Schlüssel
    /// aus der Umgebung des Hubs.
    /// </summary>
    public static IReadOnlyDictionary<string, string?> EnvironmentChanges()
    {
        var environment = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
        foreach (var name in SubscriptionGuard.KeyVariables)
        {
            environment[name] = null;
        }

        return environment;
    }

    public SourceProcess Start(string program, IReadOnlyList<string> arguments, string logFile)
    {
        if (!OperatingSystem.IsWindows())
        {
            throw new IOException("Quellen startet der Hub nur unter Windows.");
        }

        var environment = EnvironmentChanges();
        var cwd = Path.GetDirectoryName(program) is { Length: > 0 } folder && Directory.Exists(folder)
            ? folder
            : Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(logFile)!);
            var pid = DetachedProcess.Start(program, arguments, environment, cwd, logFile);
            return new SourceProcess(pid, StartTime(pid) ?? DateTimeOffset.UtcNow);
        }
        catch (PtyStartException e)
        {
            throw new IOException(e.Message, e);
        }
    }

    public bool IsAlive(SourceProcess process) =>
        StartTime(process.Pid) is { } startedAt && (startedAt - process.StartedAt).Duration() <= Tolerance;

    public void Terminate(SourceProcess process)
    {
        if (!IsAlive(process))
        {
            return;
        }

        try
        {
            using var running = Process.GetProcessById(process.Pid);
            running.Kill(entireProcessTree: true);
            running.WaitForExit(TimeSpan.FromSeconds(5));
        }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException or Win32Exception or AggregateException)
        {
            // Der Prozess ist inzwischen von selbst gegangen.
        }
    }

    public string? PortOwner(int port)
    {
        if (!OperatingSystem.IsWindows() || LocalPorts.Listener(port) is not { } pid)
        {
            return null;
        }

        try
        {
            using var owner = Process.GetProcessById(pid);
            return owner.ProcessName;
        }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException or Win32Exception)
        {
            return $"Prozess {pid.ToString(System.Globalization.CultureInfo.InvariantCulture)}";
        }
    }

    /// <summary>Die Startzeit des Prozesses; null, wenn es ihn nicht mehr gibt.</summary>
    private static DateTimeOffset? StartTime(int pid)
    {
        try
        {
            using var process = Process.GetProcessById(pid);
            return process.HasExited ? null : new DateTimeOffset(process.StartTime.ToUniversalTime(), TimeSpan.Zero);
        }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException or Win32Exception)
        {
            return null;
        }
    }
}

/// <summary>Ohne Zugriff auf Prozesse: nichts startet, nichts läuft. Für einen Dienst ohne Quellen.</summary>
public sealed class NoSourceProcesses : ISourceProcesses
{
    public SourceProcess Start(string program, IReadOnlyList<string> arguments, string logFile) =>
        throw new IOException("Dieser Dienst startet keine Quellen.");

    public bool IsAlive(SourceProcess process) => false;

    public void Terminate(SourceProcess process)
    {
    }

    public string? PortOwner(int port) => null;
}
