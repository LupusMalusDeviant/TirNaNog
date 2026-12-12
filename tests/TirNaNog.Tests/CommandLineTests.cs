using TirNaNog.Pty;

namespace TirNaNog.Tests;

/// <summary>Tests für CommandLine: Programme finden, Befehlszeile und Umgebungsblock für Windows bauen.</summary>
public sealed class CommandLineTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("tirnanog-cmd-").FullName;

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    private string Touch(string name)
    {
        var path = Path.Combine(_folder, name);
        File.WriteAllText(path, string.Empty);
        return path;
    }

    [Theory]
    [InlineData("einfach", "einfach")]
    [InlineData("", "\"\"")]
    [InlineData("zwei worte", "\"zwei worte\"")]
    [InlineData("sag \"hallo\"", "\"sag \\\"hallo\\\"\"")]
    [InlineData("C:\\ordner mit leer\\", "\"C:\\ordner mit leer\\\\\"")]
    [InlineData("C:\\ohne\\leer\\", "C:\\ohne\\leer\\")]
    public void Arguments_are_quoted_for_windows(string argument, string expected)
    {
        CommandLine.Quote(argument).ShouldBe(expected);
    }

    [Fact]
    public void Executable_is_started_directly()
    {
        CommandLine.Build(@"C:\tools\claude.exe", ["--model", "opus 5"])
            .ShouldBe("C:\\tools\\claude.exe --model \"opus 5\"");
    }

    [Theory]
    [InlineData(".cmd")]
    [InlineData(".BAT")]
    public void Batch_script_runs_through_cmd(string extension)
    {
        CommandLine.Build(@"C:\npm\codex" + extension, ["--version"])
            .ShouldBe($"cmd.exe /e:ON /v:OFF /d /s /c \"\"C:\\npm\\codex{extension}\" --version\"");
    }

    [Theory]
    [InlineData("einfach", "einfach")]
    [InlineData("C:\\ohne\\leer", "C:\\ohne\\leer")]
    [InlineData("", "\"\"")]
    [InlineData("zwei worte", "\"zwei worte\"")]
    [InlineData("a&b", "\"a&b\"")]
    [InlineData("sag \"hallo\"", "\"sag \"\"hallo\"\"\"")]
    [InlineData("pfad\\\"x", "\"pfad\\\\\"\"x\"")]
    [InlineData("ende\\", "\"ende\\\\\"")]
    [InlineData("%PATH%", "\"%%cd:~,%PATH%%cd:~,%\"")]
    public void Arguments_for_a_batch_script_are_quoted_for_cmd(string argument, string expected)
    {
        CommandLine.BatchArguments(@"C:\npm\codex.cmd", [argument])
            .ShouldBe($"/e:ON /v:OFF /d /s /c \"\"C:\\npm\\codex.cmd\" {expected}\"");
    }

    [Fact]
    public void A_script_path_with_a_quote_is_refused()
    {
        Should.Throw<PtyStartException>(() => CommandLine.BatchArguments("C:\\npm\\co\"dex.cmd", []));
    }

    [Fact]
    public void PowerShell_script_runs_through_powershell()
    {
        CommandLine.Build(@"C:\npm\codex.ps1", ["a b"])
            .ShouldBe("powershell.exe -NoLogo -ExecutionPolicy Bypass -File C:\\npm\\codex.ps1 \"a b\"");
    }

    [Fact]
    public void Program_is_found_on_the_path_by_extension_order()
    {
        Touch("werkzeug.cmd");
        var exe = Touch("werkzeug.exe");

        CommandLine.Resolve("werkzeug", _folder, ".EXE;.CMD").ShouldBe(exe);
    }

    [Fact]
    public void Program_with_extension_is_found_as_named()
    {
        var script = Touch("werkzeug.cmd");
        Touch("werkzeug.exe");

        CommandLine.Resolve("werkzeug.cmd", _folder, ".EXE;.CMD").ShouldBe(script);
    }

    [Fact]
    public void Program_with_a_folder_is_looked_up_only_there()
    {
        var exe = Touch("werkzeug.exe");

        CommandLine.Resolve(Path.Combine(_folder, "werkzeug"), path: null, ".EXE").ShouldBe(exe);
    }

    [Fact]
    public void Missing_program_is_null()
    {
        CommandLine.Resolve("gibt-es-nicht", _folder, ".EXE").ShouldBeNull();
    }

    [Fact]
    public void Environment_block_merges_removes_and_sorts()
    {
        KeyValuePair<string, string>[] current = [new("ZULETZT", "z"), new("Geheim", "weg"), new("ALT", "1")];
        var changes = new Dictionary<string, string?> { ["GEHEIM"] = null, ["ALT"] = "2", ["NEU"] = "3" };

        CommandLine.EnvironmentBlock(current, changes).ShouldBe("ALT=2\0NEU=3\0ZULETZT=z\0\0");
    }
}
