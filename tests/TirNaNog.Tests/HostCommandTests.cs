using TirNaNog.Dienst;

namespace TirNaNog.Tests;

/// <summary>
/// Tests dafür, dass der Rechnerzugang sagt, womit ein Befehl geendet hat (Befund 11 des Reviews; Plan 0006,
/// Schritt 8; Vertrag 0006, N34), und dass seine Frist auch für die Ausgabe gilt, die ein zurückgelassenes
/// Kind offen hält (Plan 0006, Schritt 17; N35). Geprüft wird an wirklichen Skripten, die nichts tun außer
/// auszugeben, höchstens ein kurzlebiges Kind zu starten und zu enden.
/// </summary>
public sealed class HostCommandTests : IDisposable
{
    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(60);
    private readonly string _folder = Directory.CreateTempSubdirectory("tirnanog-host-").FullName;

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(3)]
    public void A_command_tells_its_exit_code_and_its_output(int code)
    {
        var script = Script("endet", ["echo lief"], ["echo lief"], code);

        var result = new SystemHost().Run(script, ["mcp", "add"], Limit).ShouldNotBeNull();

        result.ExitCode.ShouldBe(code);
        result.Output.Trim().ShouldBe("lief");
    }

    [Fact]
    public void A_command_that_only_writes_to_the_error_stream_is_read_from_there()
    {
        // So antwortet Claude Code auf die Frage nach einem Namen, den es nicht gibt.
        var script = Script("fehler", ["echo fehlt 1>&2"], ["echo fehlt 1>&2"], 1);

        var result = new SystemHost().Run(script, [], Limit).ShouldNotBeNull();

        result.ExitCode.ShouldBe(1);
        result.Output.Trim().ShouldBe("fehlt");
    }

    [Fact]
    public void An_information_command_gives_its_output_whatever_it_exits_with()
    {
        var script = Script("auskunft", ["echo 1.2.3"], ["echo 1.2.3"], 1);

        new SystemHost().Query(script, ["--version"], Limit).ShouldNotBeNull().Trim().ShouldBe("1.2.3");
    }

    [Fact]
    public void A_program_that_does_not_exist_gives_no_result()
    {
        var missing = Path.Combine(_folder, OperatingSystem.IsWindows() ? "gibtsnicht.exe" : "gibtsnicht");

        new SystemHost().Run(missing, [], Limit).ShouldBeNull();
        new SystemHost().Query(missing, [], Limit).ShouldBeNull();
    }

    [Fact]
    public void A_command_that_does_not_end_in_time_gives_no_result()
    {
        var script = Script("haengt", ["ping -n 30 127.0.0.1 >nul"], ["sleep 30"], 0);

        new SystemHost().Run(script, [], TimeSpan.FromMilliseconds(300)).ShouldBeNull();
    }

    /// <summary>
    /// Der Befehl selbst endet sofort; sein Kind erbt die Ausgabe und hält sie etwa acht Sekunden offen – wie
    /// ein Hintergrunddienst, den eine CLI startet. Das Kind endet von selbst.
    /// </summary>
    [Theory]
    [InlineData("beide", "echo lief", "", "")]
    [InlineData("ausgabe", "echo lief", " 2>nul", " 2>/dev/null")]
    [InlineData("fehler", "rem still", " >nul", " >/dev/null")]
    public void A_command_whose_child_keeps_the_output_open_gives_no_result_and_is_not_waited_for(
        string name, string first, string windows, string unix)
    {
        var script = Script(
            name,
            [first, "start \"\" /b ping -n 9 127.0.0.1" + windows],
            [first.StartsWith("rem", StringComparison.Ordinal) ? ":" : first, "sleep 8" + unix + " &"],
            0);
        var host = new SystemHost();

        var watch = System.Diagnostics.Stopwatch.StartNew();
        var result = host.Run(script, [], TimeSpan.FromSeconds(1));
        var answer = host.Query(script, [], TimeSpan.FromSeconds(1));
        watch.Stop();

        result.ShouldBeNull();
        answer.ShouldBeNull();
        watch.Elapsed.ShouldBeLessThan(TimeSpan.FromSeconds(6));
    }

    [Fact]
    public void A_command_whose_child_closes_the_output_within_the_limit_gives_its_whole_output()
    {
        // Das Kind hält die Ausgabe nur kurz: darauf wartet der Rechnerzugang, und nichts geht verloren.
        var script = Script("kurz", ["echo lief", "start \"\" /b ping -n 3 127.0.0.1 >nul"], ["echo lief", "sleep 2 &"], 3);

        var result = new SystemHost().Run(script, [], Limit).ShouldNotBeNull();

        result.ExitCode.ShouldBe(3);
        result.Output.Trim().ShouldBe("lief");
    }

    /// <summary>Ein Skript für diesen Rechner: unter Windows für cmd.exe, sonst für die Shell.</summary>
    private string Script(string name, string[] windows, string[] unix, int code)
    {
        if (OperatingSystem.IsWindows())
        {
            var path = Path.Combine(_folder, name + ".cmd");
            File.WriteAllLines(path, ["@echo off", .. windows, $"exit /b {code}"]);
            return path;
        }

        var shell = Path.Combine(_folder, name);
        File.WriteAllText(shell, string.Join('\n', ["#!/bin/sh", .. unix, $"exit {code}"]) + "\n");
        File.SetUnixFileMode(
            shell, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        return shell;
    }
}
