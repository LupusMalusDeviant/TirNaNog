using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

namespace TirNaNog.Tests.Support;

/// <summary>
/// Ein Wegwerf-Repo mit einem Commit auf <c>main</c>, für Tests gegen das echte git. Der Ordner des Repos
/// liegt in einem eigenen Ordner, damit die Worktrees daneben mit ihm verschwinden.
/// </summary>
public sealed class TempRepo : IDisposable
{
    public TempRepo()
    {
        Root = LongPath(Directory.CreateTempSubdirectory("tirnanog-repo-").FullName);
        Path = System.IO.Path.Combine(Root, "projekt");
        Directory.CreateDirectory(Path);
        Git("init", "-q", "-b", "main");
        Git("config", "user.name", "Test");
        Git("config", "user.email", "test@example.invalid");
        Git("config", "commit.gpgsign", "false");
        File.WriteAllText(System.IO.Path.Combine(Path, "LIESMICH.md"), "Wegwerf-Repo\n");
        Git("add", "-A");
        Git("commit", "-q", "-m", "Anfang");
    }

    /// <summary>Gibt es git auf diesem Rechner? Ohne git werden die Tests übersprungen.</summary>
    public static bool Available { get; } = Probe();

    /// <summary>Der Ordner um das Repo; hier entstehen auch die Worktrees.</summary>
    public string Root { get; }

    /// <summary>Der Hauptordner des Repos.</summary>
    public string Path { get; }

    public static void Require() => Assert.SkipUnless(Available, "git ist auf diesem Rechner nicht installiert.");

    /// <summary>Ruft git im Repo auf und liefert seine Ausgabe; ein Fehler bricht den Test ab.</summary>
    public string Git(params string[] arguments) => Run(Path, arguments);

    /// <summary>Ruft git in einem anderen Ordner auf, etwa in einem Worktree.</summary>
    public static string Run(string folder, params string[] arguments)
    {
        var start = new ProcessStartInfo("git")
        {
            WorkingDirectory = folder,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
        };
        foreach (var argument in arguments)
        {
            start.ArgumentList.Add(argument);
        }

        using var process = Process.Start(start) ?? throw new InvalidOperationException("git ließ sich nicht starten.");
        var output = process.StandardOutput.ReadToEndAsync();
        var error = process.StandardError.ReadToEndAsync();
        process.WaitForExit();
        if (process.ExitCode != 0)
        {
            throw new InvalidOperationException($"git {string.Join(' ', arguments)}: {error.Result}");
        }

        return output.Result;
    }

    public void Dispose()
    {
        try
        {
            // Git legt seine Objekte schreibgeschützt ab; unter Windows ließen sie sich sonst nicht löschen.
            foreach (var file in Directory.EnumerateFiles(Root, "*", SearchOption.AllDirectories))
            {
                File.SetAttributes(file, FileAttributes.Normal);
            }

            Directory.Delete(Root, recursive: true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // Ein Wegwerfordner, der sich nicht löschen lässt, ist kein Fehler des Tests.
        }
    }

    private static bool Probe()
    {
        try
        {
            using var process = Process.Start(new ProcessStartInfo("git", "--version")
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
            });
            if (process is null)
            {
                return false;
            }

            process.WaitForExit();
            return process.ExitCode == 0;
        }
        catch (Exception e) when (e is Win32Exception or InvalidOperationException)
        {
            return false;
        }
    }

    /// <summary>
    /// Der Ordner für Zwischendateien ist unter Windows manchmal in der kurzen Form geschrieben
    /// (<c>RUNNER~1</c>); git meldet Pfade in der langen. Verglichen wird deshalb die lange.
    /// </summary>
    private static string LongPath(string path)
    {
        if (!OperatingSystem.IsWindows())
        {
            return path;
        }

        var buffer = new char[1024];
        var length = GetLongPathName(path, buffer, buffer.Length);
        return length > 0 && length < buffer.Length ? new string(buffer, 0, length) : path;
    }

    [DllImport("kernel32.dll", EntryPoint = "GetLongPathNameW", CharSet = CharSet.Unicode)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern int GetLongPathName(string shortPath, [Out] char[] longPath, int length);
}
