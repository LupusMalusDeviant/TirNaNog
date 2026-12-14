using System.ComponentModel;
using System.Diagnostics;
using System.Text;
using TirNaNog.Tests.Support;

namespace TirNaNog.Tests;

/// <summary>
/// Tests für die eine Stelle, an der Tests Dateien schreiben, die sie gleich danach starten (Plan 0006,
/// Schritt 26). Unter Linux scheiterte so ein Start gelegentlich an „Text file busy", wenn ein anderer Test im
/// selben Augenblick einen Prozess abspaltete.
/// </summary>
public sealed class ExecutableTests : IDisposable
{
    private const UnixFileMode OwnerOnly = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute;

    private readonly string _folder = Directory.CreateTempSubdirectory("tirnanog-startbar-").FullName;

    public void Dispose()
    {
        try
        {
            Directory.Delete(_folder, recursive: true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // Ein Wegwerfordner, der sich nicht löschen lässt, ist kein Fehler des Tests.
        }
    }

    [Fact]
    public void What_is_written_arrives_byte_for_byte()
    {
        var path = Path.Combine(_folder, "ein ordner mit lücke");
        Directory.CreateDirectory(path);
        var file = Path.Combine(path, "skript");
        const string Text = "#!/bin/sh\necho \"$HOME\" 'ä ö ü' \\n `x` %PATH%\nexit 0";

        Executable.Write(file, Text);

        // UTF-8 ohne Marke am Anfang, kein Zeilenende dazu, nichts ausgewertet.
        File.ReadAllBytes(file).ShouldBe(new UTF8Encoding(false).GetBytes(Text));
    }

    [Fact]
    public void A_written_file_may_be_run_by_its_owner_and_by_nobody_else()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Rechte zum Ausführen gibt es so nur außerhalb von Windows.");

        // Für die Analyse: nach dem Überspringen kommt hier unter Windows nichts mehr an.
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        var file = Path.Combine(_folder, "skript");

        Executable.Write(file, "#!/bin/sh\nexit 0\n");

        File.GetUnixFileMode(file).ShouldBe(OwnerOnly);
    }

    [Fact]
    public void A_copy_has_the_content_and_the_rights_of_its_source()
    {
        var runnable = Path.Combine(_folder, "startbar");
        var plain = Path.Combine(_folder, "nur-text");
        Executable.Write(runnable, "#!/bin/sh\nexit 0\n");
        File.WriteAllText(plain, "kein Programm\n");

        Executable.Copy(runnable, Path.Combine(_folder, "startbar-kopie"));
        Executable.Copy(plain, Path.Combine(_folder, "nur-text-kopie"));

        File.ReadAllText(Path.Combine(_folder, "startbar-kopie")).ShouldBe("#!/bin/sh\nexit 0\n");
        File.ReadAllText(Path.Combine(_folder, "nur-text-kopie")).ShouldBe("kein Programm\n");
        if (!OperatingSystem.IsWindows())
        {
            // Die Kopie macht nichts startbar, was es nicht war: sonst merkte kein Test, wenn einem Skript
            // im Ausgabeordner das Recht fehlt.
            File.GetUnixFileMode(Path.Combine(_folder, "startbar-kopie")).ShouldBe(OwnerOnly);
            File.GetUnixFileMode(Path.Combine(_folder, "nur-text-kopie"))
                .ShouldBe(File.GetUnixFileMode(plain));
            File.GetUnixFileMode(plain).HasFlag(UnixFileMode.UserExecute).ShouldBeFalse();
        }
    }

    [Fact]
    public void Writing_into_a_folder_that_is_not_there_fails_and_says_so()
    {
        var file = Path.Combine(_folder, "gibt-es-nicht", "skript");

        Should.Throw<Exception>(() => Executable.Write(file, "x")).Message.ShouldNotBeNullOrWhiteSpace();
        File.Exists(file).ShouldBeFalse();
    }

    /// <summary>
    /// Der Fall, um den es geht. Vier Fäden spalten ohne Pause Prozesse ab, wie es andere Tests nebenher tun;
    /// daneben wird dreihundertmal eine Datei geschrieben oder kopiert und sofort gestartet. Schriebe der
    /// Testprozess selbst, scheiterte im Container etwa jeder dritte Start (gemessen in Schritt 26).
    /// </summary>
    [Fact]
    public void A_file_written_or_copied_here_starts_at_once_while_other_threads_spawn_processes()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "„Text file busy“ gibt es unter Windows nicht.");

        // Für die Analyse: nach dem Überspringen kommt hier unter Windows nichts mehr an.
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        const string Script = "#!/bin/sh\nexit 0\n";
        var template = Path.Combine(_folder, "vorlage");
        Executable.Write(template, Script);
        var stop = false;
        var others = Enumerable.Range(0, 4).Select(_ => new Thread(() =>
        {
            while (!Volatile.Read(ref stop))
            {
                using var other = Process.Start(new ProcessStartInfo("/bin/true") { UseShellExecute = false });
                other?.WaitForExit();
            }
        })
        {
            IsBackground = true,
        }).ToArray();
        foreach (var other in others)
        {
            other.Start();
        }

        var refused = new List<string>();
        var wrong = 0;
        for (var i = 0; i < 300; i++)
        {
            var file = Path.Combine(_folder, $"skript-{i}");
            if (i % 2 == 0)
            {
                Executable.Write(file, Script);
            }
            else
            {
                Executable.Copy(template, file);
            }

            try
            {
                using var process = Process.Start(new ProcessStartInfo(file) { UseShellExecute = false });
                process.ShouldNotBeNull().WaitForExit();
                wrong += process.ExitCode == 0 ? 0 : 1;
            }
            catch (Win32Exception e)
            {
                refused.Add($"Start {i}: {e.Message}");
            }
        }

        Volatile.Write(ref stop, true);
        foreach (var other in others)
        {
            other.Join();
        }

        refused.ShouldBeEmpty();
        wrong.ShouldBe(0);
    }

    /// <summary>
    /// Damit es bei der einen Stelle bleibt: wer in einem Test eine Datei startbar macht, schreibt sie über
    /// <see cref="Executable"/>. Das Setzen der Rechte von Hand ist das Zeichen für den alten Weg.
    /// </summary>
    [Fact]
    public void No_test_makes_a_file_runnable_by_itself()
    {
        var needle = "SetUnix" + "FileMode";
        var tests = Path.Combine(RepoRoot(), "tests");

        var own = Directory.EnumerateFiles(tests, "*.cs", SearchOption.AllDirectories)
            .Where(file => !file.Split(Path.DirectorySeparatorChar).Any(part => part is "bin" or "obj"))
            .Where(file => File.ReadAllText(file).Contains(needle, StringComparison.Ordinal))
            .Select(file => Path.GetRelativePath(tests, file).Replace('\\', '/'))
            .ToList();

        own.ShouldBeEmpty();
    }

    private static string RepoRoot()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            if (File.Exists(Path.Combine(dir.FullName, "TirNaNog.slnx")))
            {
                return dir.FullName;
            }
        }

        throw new InvalidOperationException("TirNaNog.slnx nicht gefunden; der Test braucht den Quellbaum.");
    }
}
