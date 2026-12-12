using System.Diagnostics;
using TirNaNog.Dienst;
using TirNaNog.Pty;

namespace TirNaNog.Tests;

/// <summary>
/// Tests dafür, dass Argumente an ein Skript (.cmd, .bat) wörtlich ankommen: was der Hub als Argument zeigt,
/// führt <c>cmd.exe</c> nicht als Befehl aus (Befund 9 des Reviews; Plan 0006, Schritt 2). Geprüft wird an
/// wirklichen Skripten, auf beiden Wegen: der Befehlszeile für Sitzungen und den Auskunftsbefehlen.
/// </summary>
public sealed class BatchArgumentsTests : IDisposable
{
    private const string Marker = "INJIZIERT";
    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(60);
    private readonly string _folder = Directory.CreateTempSubdirectory("tirnanog-bat-").FullName;

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    /// <summary>Was ein Angreifer oder ein Tippfehler in ein Argument legen kann, damit cmd.exe einen zweiten Befehl ausführt.</summary>
    public static TheoryData<string> Attempts() =>
    [
        $"x&echo.{Marker}",
        $"x|echo.{Marker}",
        $"x&&echo.{Marker}",
        $"x||echo.{Marker}",
        $"x&echo {Marker}",
        $"x^&echo.{Marker}",
        $"http://host/mcp?x=1&echo.{Marker}",
    ];

    /// <summary>Dieselbe Absicht mit einem Anführungszeichen: solche Argumente gehen gar nicht erst an ein Skript.</summary>
    public static TheoryData<string> AttemptsWithQuotes() =>
    [
        $"a\" & echo {Marker} & \"b",
        $"a\\\" & echo {Marker} & \\\"b",
        $"zwei worte\" & echo {Marker} & \"",
        $"x^\" & echo {Marker} & ^\"",
        "sag \"hallo welt\"",
    ];

    [Theory]
    [MemberData(nameof(AttemptsWithQuotes))]
    public void An_argument_with_a_quote_starts_nothing(string argument)
    {
        // Verdoppelt teilt CommandLineToArgvW das Argument am Leerzeichen, mit Rückstrich bricht es bei cmd.exe
        // aus seinem Paar aus. Das Skript legt eine Datei an, sobald es läuft: sie darf nicht entstehen.
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Skripte für cmd.exe gibt es nur unter Windows.");
        var trace = Path.Combine(_folder, "lief.txt");
        var script = Script("zeige.cmd", "@echo off", "echo lief>\"%~dp0lief.txt\"", "echo ERSTES=%1");

        Should.Throw<PtyStartException>(() => CommandLine.Build(script, ["--label", argument]))
            .Message.ShouldContain("Anführungszeichen");
        new SystemHost().Query(script, ["--label", argument], Limit).ShouldBeNull();

        File.Exists(trace).ShouldBeFalse();
    }

    [Fact]
    public void The_longest_line_runs_and_one_character_more_starts_nothing()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Skripte für cmd.exe gibt es nur unter Windows.");
        var trace = Path.Combine(_folder, "lief.txt");
        var script = Script("zeige.cmd", "@echo off", "echo lief>>\"%~dp0lief.txt\"", "echo OK");
        var room = CommandLine.MaxBatchLine - "\"cmd.exe\" ".Length - CommandLine.BatchArguments(script, ["x"]).Length + 1;
        var longest = new string('a', room);

        Run(CommandLine.Build(script, [longest])).ShouldBe(["OK"]);
        Lines(new SystemHost().Query(script, [longest], Limit).ShouldNotBeNull()).ShouldBe(["OK"]);
        File.ReadAllLines(trace).Length.ShouldBe(2);

        Should.Throw<PtyStartException>(() => CommandLine.Build(script, [longest + "a"])).Message.ShouldContain("zu lang");
        new SystemHost().Query(script, [longest + "a"], Limit).ShouldBeNull();
        new SystemHost().Query(script, [new string('%', 1100)], Limit).ShouldBeNull();
        File.ReadAllLines(trace).Length.ShouldBe(2);
    }

    [Theory]
    [MemberData(nameof(Attempts))]
    public void A_session_argument_never_runs_as_a_second_command(string argument)
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Skripte für cmd.exe gibt es nur unter Windows.");
        var script = Script("zeige.cmd", "@echo off", "echo ERSTES=%1");

        var lines = Run(CommandLine.Build(script, [argument]));

        lines.ShouldNotContain(Marker);
        lines.Count.ShouldBe(1);
    }

    [Theory]
    [MemberData(nameof(Attempts))]
    public void An_argument_of_a_query_never_runs_as_a_second_command(string argument)
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Skripte für cmd.exe gibt es nur unter Windows.");
        var script = Script("zeige.cmd", "@echo off", "echo ERSTES=%1");

        var output = new SystemHost().Query(script, [argument], Limit);

        var lines = Lines(output.ShouldNotBeNull());
        lines.ShouldNotContain(Marker);
        lines.Count.ShouldBe(1);
    }

    [Fact]
    public void A_variable_in_an_argument_is_not_expanded()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Skripte für cmd.exe gibt es nur unter Windows.");
        var script = Script("zeige.cmd", "@echo off", "echo ERSTES=%1");

        var session = Run(CommandLine.Build(script, ["%OS%"])).ShouldHaveSingleItem();
        var query = Lines(new SystemHost().Query(script, ["%OS%"], Limit).ShouldNotBeNull()).ShouldHaveSingleItem();

        session.ShouldContain("%OS%");
        session.ShouldNotContain("Windows_NT");
        query.ShouldContain("%OS%");
        query.ShouldNotContain("Windows_NT");
    }

    [Fact]
    public void The_program_behind_a_script_receives_every_argument_unchanged()
    {
        // So sind die CLIs gebaut, die über npm kommen: ein Skript, das seine Argumente mit %* weiterreicht.
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Skripte für cmd.exe gibt es nur unter Windows.");
        Script("zeige.ps1", "foreach ($a in $args) { [Console]::Out.WriteLine('[' + $a + ']') }");
        var shim = Script(
            "weiter.cmd",
            "@echo off",
            "powershell.exe -NoProfile -ExecutionPolicy Bypass -File \"%~dp0zeige.ps1\" %*");
        string[] arguments =
        [
            "einfach",
            "zwei worte",
            "a&b",
            "a|b",
            "a<b>c",
            "(klammer)",
            "^dach",
            "%OS%",
            "100%",
            "!wert!",
            "it's",
            "ende\\",
            "C:\\ordner mit leer\\",
            "a;b",
            "a,b",
            "a=b",
            "http://host/mcp?x=1&y=2",
        ];

        var session = Run(CommandLine.Build(shim, arguments));
        var query = Lines(new SystemHost().Query(shim, arguments, Limit).ShouldNotBeNull());

        var expected = arguments.Select(argument => $"[{argument}]").ToList();
        session.ShouldBe(expected);
        query.ShouldBe(expected);
    }

    [Theory]
    [InlineData("zeile\numbruch")]
    [InlineData("wagen\rruecklauf")]
    [InlineData("null\0zeichen")]
    public void An_argument_that_cmd_cannot_carry_is_refused_before_anything_starts(string argument)
    {
        var script = Path.Combine(_folder, "zeige.cmd");

        Should.Throw<PtyStartException>(() => CommandLine.Build(script, ["davor", argument]))
            .Message.ShouldContain("Zeilenumbruch");
        new SystemHost().Query(script, ["davor", argument], Limit).ShouldBeNull();
    }

    private string Script(string name, params string[] lines)
    {
        var path = Path.Combine(_folder, name);
        File.WriteAllLines(path, lines);
        return path;
    }

    /// <summary>Führt die Befehlszeile aus, wie CreateProcess sie bekäme, und liefert die Zeilen der Ausgabe.</summary>
    private static List<string> Run(string line)
    {
        var cut = line.IndexOf(' ', StringComparison.Ordinal);
        var start = new ProcessStartInfo(line[..cut], line[(cut + 1)..])
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        using var process = Process.Start(start).ShouldNotBeNull();
        process.StandardInput.Close();
        var output = process.StandardOutput.ReadToEndAsync();
        var error = process.StandardError.ReadToEndAsync();
        process.WaitForExit(Limit).ShouldBeTrue();
        return Lines(output.Result + error.Result);
    }

    private static List<string> Lines(string output) =>
        [.. output.Split('\n').Select(line => line.Trim()).Where(line => line.Length > 0)];
}
