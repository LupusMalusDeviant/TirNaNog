using TirNaNog.Dienst;

namespace TirNaNog.Tests;

/// <summary>
/// Tests dafür, dass der Rechnerzugang sagt, womit ein Befehl geendet hat (Befund 11 des Reviews; Plan 0006,
/// Schritt 8; Vertrag 0006, N34). Geprüft wird an wirklichen Skripten, die nichts tun außer auszugeben und
/// zu enden.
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
