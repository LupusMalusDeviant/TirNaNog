using TirNaNog.Dienst;
using TirNaNog.Tests.Support;

namespace TirNaNog.Tests;

/// <summary>
/// Tests dafür, dass der Rechnerzugang sagt, womit ein Befehl geendet hat (Befund 11 des Reviews; Plan 0006,
/// Schritt 8; Vertrag 0006, N34), und dass seine Frist auch für die Ausgabe gilt, die ein zurückgelassenes
/// Kind offen hält (Plan 0006, Schritt 17; N35), und dass danach nichts im Dienst hängen bleibt, während
/// das Kind weiterschreiben kann (Plan 0006, Schritt 24; N37). Geprüft wird an wirklichen Skripten, die
/// nichts tun außer auszugeben, höchstens ein kurzlebiges Kind zu starten und zu enden.
/// </summary>
public sealed class HostCommandTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("tirnanog-host-").FullName;

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(3)]
    public void A_command_tells_its_exit_code_and_its_output(int code)
    {
        var script = Script("endet", ["echo lief"], ["echo lief"], code);

        var result = new SystemHost().Run(script, ["mcp", "add"], Limits.Answer).ShouldNotBeNull();

        result.ExitCode.ShouldBe(code);
        result.Output.Trim().ShouldBe("lief");
    }

    [Fact]
    public void A_command_that_only_writes_to_the_error_stream_is_read_from_there()
    {
        // So antwortet Claude Code auf die Frage nach einem Namen, den es nicht gibt.
        var script = Script("fehler", ["echo fehlt 1>&2"], ["echo fehlt 1>&2"], 1);

        var result = new SystemHost().Run(script, [], Limits.Answer).ShouldNotBeNull();

        result.ExitCode.ShouldBe(1);
        result.Output.Trim().ShouldBe("fehlt");
    }

    [Fact]
    public void An_information_command_gives_its_output_whatever_it_exits_with()
    {
        var script = Script("auskunft", ["echo 1.2.3"], ["echo 1.2.3"], 1);

        new SystemHost().Query(script, ["--version"], Limits.Answer).ShouldNotBeNull().Trim().ShouldBe("1.2.3");
    }

    [Fact]
    public void A_program_that_does_not_exist_gives_no_result()
    {
        var missing = Path.Combine(_folder, OperatingSystem.IsWindows() ? "gibtsnicht.exe" : "gibtsnicht");

        new SystemHost().Run(missing, [], Limits.Answer).ShouldBeNull();
        new SystemHost().Query(missing, [], Limits.Answer).ShouldBeNull();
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
        var result = host.Run(script, [], Limits.Silence);
        var answer = host.Query(script, [], Limits.Silence);
        watch.Stop();

        result.ShouldBeNull();
        answer.ShouldBeNull();

        // Zwei Aufrufe, jeder wartet seine Frist ab; wartete er auf sein Kind, wären es je acht Sekunden.
        watch.Elapsed.ShouldBeLessThan(TimeSpan.FromSeconds(12));
    }

    [Fact]
    public void A_command_whose_child_closes_the_output_within_the_limit_gives_its_whole_output()
    {
        // Das Kind hält die Ausgabe nur kurz: darauf wartet der Rechnerzugang, und nichts geht verloren.
        var script = Script("kurz", ["echo lief", "start \"\" /b ping -n 3 127.0.0.1 >nul"], ["echo lief", "sleep 2 &"], 3);

        var result = new SystemHost().Run(script, [], Limits.Answer).ShouldNotBeNull();

        result.ExitCode.ShouldBe(3);
        result.Output.Trim().ShouldBe("lief");
    }

    // ---- Was nach einem Befehl im Dienst zurückbleibt (Plan 0006, Schritt 24; N37) -------------------

    /// <summary>
    /// Das Kind lebt nach dem Aufruf noch etwa vier Sekunden und hält die Ausgabe offen. An den Fäden, die der
    /// Dienst für alles andere braucht, liest danach nichts mehr; weitergelesen wird abseits, je offener
    /// Leitung einmal, und nur so lange, wie das Kind lebt.
    /// </summary>
    [Theory]
    [InlineData("beide", "echo lief", "", "", 2)]
    [InlineData("ausgabe", "echo lief", " 2>nul", " 2>/dev/null", 1)]
    [InlineData("fehler", "rem still", " >nul", " >/dev/null", 1)]
    public void After_a_command_whose_child_keeps_the_output_open_it_is_read_aside_until_the_child_ends(
        string name, string first, string windows, string unix, int open)
    {
        var script = Script(
            name,
            [first, "start \"\" /b ping -n 7 127.0.0.1" + windows],
            [first.StartsWith("rem", StringComparison.Ordinal) ? ":" : first, "sleep 6" + unix + " &"],
            0);
        var host = new SystemHost();

        host.Run(script, [], Limits.Silence).ShouldBeNull();

        // Unter Windows erbt das Kind beide Leitungen, auch wenn es eine davon umlenkt.
        host.OpenReads.ShouldBe(0);
        host.LeftoverReads.ShouldBe(OperatingSystem.IsWindows() ? 2 : open);
        Eventually(() => host.LeftoverReads == 0, TimeSpan.FromSeconds(20)).ShouldBeTrue();
    }

    /// <summary>
    /// Das Kind schreibt nach fünf Sekunden noch gut hundert Kilobyte in die geerbte Ausgabe und legt danach
    /// eine Datei an. Liest dann niemand mehr, schreibt es in eine Leitung ohne Leser – ein cmd-Kind übersteht
    /// das unter Windows nicht; und hielte der Dienst die Leitung nur offen, ohne zu lesen, bliebe das Kind
    /// stehen, sobald sie voll ist. Der Dienst beendet kein Kind (N35 b), auch nicht auf diesem Weg.
    /// </summary>
    [Fact]
    public void A_child_that_writes_into_the_output_after_the_call_is_not_cut_off()
    {
        const string Line = "zeile-zeile-zeile-zeile-zeile-zeile-zeile";
        var marker = Path.Combine(_folder, "spaet.marke");
        var script = Script(
            "spaet",
            [
                "echo lief",
                "start \"\" /b cmd /c \"ping -n 6 127.0.0.1 >nul & (for /L %%i in (1,1,3000) do @echo " + Line + ")"
                    + $" & echo ueberlebt > \"{marker}\"\"",
            ],
            [
                "echo lief",
                "(sleep 5; i=0; while [ $i -lt 3000 ]; do echo " + Line + "; i=$((i+1)); done;"
                    + $" echo ueberlebt > '{marker}') &",
            ],
            0);
        var host = new SystemHost();

        host.Run(script, [], Limits.Silence).ShouldBeNull();

        // Auf einem ausgelasteten Rechner braucht das Kind für seine dreitausend Zeilen über eine halbe Minute.
        Eventually(() => File.Exists(marker), TimeSpan.FromSeconds(120)).ShouldBeTrue();
        Eventually(() => host.LeftoverReads == 0, TimeSpan.FromSeconds(20)).ShouldBeTrue();
    }

    [Fact]
    public void Beyond_the_limit_the_output_of_the_oldest_command_is_closed_although_its_child_lives()
    {
        // Das Kind des ersten Befehls lebt etwa zwanzig Sekunden, das des zweiten etwa fünf – länger als die
        // Frist, die der Aufruf abwartet, und viel kürzer als das erste.
        var first = Script("erst", ["echo lief", "start \"\" /b ping -n 21 127.0.0.1"], ["echo lief", "sleep 20 &"], 0);
        var second = Script("dann", ["echo lief", "start \"\" /b ping -n 6 127.0.0.1"], ["echo lief", "sleep 5 &"], 0);
        var host = new SystemHost(leftoverLimit: 1);

        host.Run(first, [], Limits.Silence).ShouldBeNull();
        host.LeftoverReads.ShouldBe(2);
        host.Run(second, [], Limits.Silence).ShouldBeNull();

        // Gelesen werden nur noch die beiden Leitungen eines Befehls – und zwar die des zweiten: mit dessen
        // Kind endet das Lesen, lange bevor das Kind des ersten endet.
        Eventually(() => host.LeftoverReads == 2, TimeSpan.FromSeconds(3)).ShouldBeTrue();
        Eventually(() => host.LeftoverReads == 0, TimeSpan.FromSeconds(8)).ShouldBeTrue();
        host.OpenReads.ShouldBe(0);
    }

    [Fact]
    public void With_a_limit_of_zero_nothing_is_read_aside()
    {
        var script = Script("keins", ["echo lief", "start \"\" /b ping -n 9 127.0.0.1"], ["echo lief", "sleep 8 &"], 0);
        var host = new SystemHost(leftoverLimit: 0);

        host.Run(script, [], Limits.Silence).ShouldBeNull();

        Eventually(() => host.LeftoverReads == 0, TimeSpan.FromSeconds(3)).ShouldBeTrue();
        host.OpenReads.ShouldBe(0);
    }

    [Fact]
    public void After_a_command_that_was_ended_for_taking_too_long_no_read_stays_pending()
    {
        var script = Script("haengt", ["ping -n 30 127.0.0.1 >nul"], ["sleep 30"], 0);
        var host = new SystemHost();

        host.Run(script, [], TimeSpan.FromMilliseconds(300)).ShouldBeNull();

        host.OpenReads.ShouldBe(0);
        Eventually(() => host.LeftoverReads == 0, TimeSpan.FromSeconds(5)).ShouldBeTrue();
    }

    [Fact]
    public void After_a_command_that_answered_no_read_stays_pending_and_the_count_is_not_below_zero()
    {
        var script = Script("zweimal", ["echo lief", "echo auch 1>&2"], ["echo lief", "echo auch 1>&2"], 0);
        var host = new SystemHost();

        host.Run(script, [], Limits.Answer).ShouldNotBeNull().Output.Trim().ShouldBe("lief");
        host.Query(script, [], Limits.Answer).ShouldNotBeNull();

        host.OpenReads.ShouldBe(0);
        host.LeftoverReads.ShouldBe(0);
    }

    private static bool Eventually(Func<bool> condition, TimeSpan limit)
    {
        var watch = System.Diagnostics.Stopwatch.StartNew();
        while (!condition())
        {
            if (watch.Elapsed > limit)
            {
                return false;
            }

            Thread.Sleep(50);
        }

        return true;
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
        Executable.Write(shell, string.Join('\n', ["#!/bin/sh", .. unix, $"exit {code}"]) + "\n");
        return shell;
    }
}
