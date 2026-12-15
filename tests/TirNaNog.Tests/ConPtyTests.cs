using System.Diagnostics;
using System.Globalization;
using System.Text;
using TirNaNog.Pty;

namespace TirNaNog.Tests;

/// <summary>Tests für ConPty gegen das echte Windows-Pseudo-Terminal; unter anderen Systemen übersprungen.</summary>
public sealed class ConPtyTests
{
    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(20);

    private static readonly Dictionary<string, string?> NoChanges = [];

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    private static void RequireWindows() =>
        Assert.SkipUnless(OperatingSystem.IsWindows(), "ConPTY gibt es nur unter Windows.");

    private static IPty Launch(PtyStart start)
    {
        RequireWindows();
        if (!OperatingSystem.IsWindows())
        {
            throw new PlatformNotSupportedException();
        }

        return new ConPtyFactory().Start(start);
    }

    private static IPty Start(string program, params string[] arguments) =>
        Launch(new PtyStart(program, arguments, NoChanges, Environment.CurrentDirectory, 100, 30));

    private static async Task TypeAsync(IPty pty, string text)
    {
        await pty.Input.WriteAsync(Encoding.UTF8.GetBytes(text), Cancel);
        await pty.Input.FlushAsync(Cancel);
    }

    /// <summary>Liest die Ausgabe, bis der Text darin vorkommt oder der Strom endet.</summary>
    private static async Task<string> ReadUntilAsync(IPty pty, string? marker)
    {
        var seen = new StringBuilder();
        var buffer = new byte[4096];
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(Cancel);
        timeout.CancelAfter(Limit);
        while (marker is null || !seen.ToString().Contains(marker, StringComparison.Ordinal))
        {
            int read;
            try
            {
                read = await Task.Run(() => pty.Output.Read(buffer, 0, buffer.Length), timeout.Token)
                    .WaitAsync(timeout.Token);
            }
            catch (OperationCanceledException) when (!Cancel.IsCancellationRequested)
            {
                // Was bis dahin kam, sagt, ob das Programm nur langsam war oder nichts schrieb (Plan 0006, Punkt 73).
                throw new TimeoutException(
                    $"Nach {Limit.TotalSeconds:0} s stand „{marker}“ nicht in der Ausgabe. Gelesen: „{seen}“");
            }

            if (read == 0)
            {
                break;
            }

            seen.Append(Encoding.UTF8.GetString(buffer, 0, read));
        }

        return seen.ToString();
    }

    [Fact]
    public async Task Output_of_the_program_arrives_and_the_exit_code_is_reported()
    {
        await using var pty = Start("cmd.exe", "/d", "/c", "echo tir-na-nog&& exit 7");

        var output = await ReadUntilAsync(pty, marker: null);

        output.ShouldContain("tir-na-nog");
        (await pty.Exited.WaitAsync(Limit, Cancel)).ShouldBe(7);
    }

    [Fact]
    public async Task An_argument_of_a_script_is_not_run_as_a_command()
    {
        // Befund 9: cmd.exe führt aus, was hinter „&" steht, wenn das Argument nicht für cmd geschützt ist.
        RequireWindows();
        var folder = Directory.CreateTempSubdirectory("tirnanog-pty-bat-").FullName;
        try
        {
            var script = Path.Combine(folder, "zeige.cmd");
            var trace = Path.Combine(folder, "spur.txt");
            File.WriteAllLines(script, ["@echo off", "echo ERSTES=%1"]);

            await using var pty = Start(script, $"x&echo.>{trace}");
            var output = await ReadUntilAsync(pty, marker: null);

            (await pty.Exited.WaitAsync(Limit, Cancel)).ShouldBe(0);
            output.ShouldContain("ERSTES=");
            File.Exists(trace).ShouldBeFalse();
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    [Fact]
    public async Task Typed_input_reaches_the_program()
    {
        await using var pty = Start("cmd.exe", "/d", "/q");

        await TypeAsync(pty, "echo ant%OS%wort\r");
        var output = await ReadUntilAsync(pty, "antWindows_NTwort");

        output.ShouldContain("antWindows_NTwort");
    }

    [Fact]
    public async Task Environment_changes_reach_the_program()
    {
        var changes = new Dictionary<string, string?> { ["TIRNANOG_TEST"] = "gesetzt", ["TIRNANOG_FEHLT"] = null };
        await using var pty = Launch(new PtyStart(
            "cmd.exe", ["/d", "/c", "echo [%TIRNANOG_TEST%]"], changes, Environment.CurrentDirectory, 100, 30));

        (await ReadUntilAsync(pty, marker: null)).ShouldContain("[gesetzt]");
    }

    [Fact]
    public async Task Resize_is_seen_by_the_program()
    {
        await using var pty = Start("cmd.exe", "/d", "/q");

        pty.Resize(132, 40);
        await TypeAsync(pty, "mode con\r");
        var output = await ReadUntilAsync(pty, "132");

        output.ShouldContain("132");
    }

    [Fact]
    public async Task Kill_ends_the_whole_process_tree()
    {
        // PowerShell startet ein cmd, das wartet; dessen Kennung steht in der Ausgabe.
        const string Script =
            "$p = Start-Process cmd -ArgumentList '/c pause' -PassThru -NoNewWindow; 'kind=' + $p.Id + '=ende'; Start-Sleep 60";
        await using var pty = Start("powershell.exe", "-NoProfile", "-Command", Script);
        var output = await ReadUntilAsync(pty, "=ende");
        var childId = int.Parse(output.Split("kind=")[1].Split("=ende")[0], CultureInfo.InvariantCulture);
        IsRunning(childId).ShouldBeTrue();

        pty.Kill();
        await ReadUntilAsync(pty, marker: null);
        await pty.Exited.WaitAsync(Limit, Cancel);

        // Der Enkel gehört zum selben Job und muss mit beendet sein.
        var deadline = Stopwatch.StartNew();
        while (IsRunning(childId) && deadline.Elapsed < Limit)
        {
            await Task.Delay(100, Cancel);
        }

        IsRunning(childId).ShouldBeFalse();
    }

    [Fact]
    public void Missing_program_is_a_start_failure()
    {
        RequireWindows();

        var failure = Should.Throw<PtyStartException>(() => Launch(new PtyStart(
            "gibt-es-nicht-4711", [], NoChanges, Environment.CurrentDirectory, 80, 24)));

        failure.Message.ShouldContain("gibt-es-nicht-4711");
    }

    [Fact]
    public void Missing_folder_is_a_start_failure()
    {
        RequireWindows();
        var missing = Path.Combine(Path.GetTempPath(), "gibt-es-nicht-" + Guid.NewGuid());

        Should.Throw<PtyStartException>(() => Launch(new PtyStart("cmd.exe", [], NoChanges, missing, 80, 24)));
    }

    private static bool IsRunning(int processId)
    {
        try
        {
            using var process = Process.GetProcessById(processId);
            return !process.HasExited;
        }
        catch (ArgumentException)
        {
            return false;
        }
    }
}
