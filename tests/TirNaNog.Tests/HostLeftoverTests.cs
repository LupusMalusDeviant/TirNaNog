using TirNaNog.Dienst;
using TirNaNog.Tests.Support;

namespace TirNaNog.Tests;

/// <summary>
/// Tests dafür, was nach einem Befehl im Dienst zurückbleibt, dessen Kind die Ausgabe offen hält: nichts,
/// woran der Dienst hängen bleibt, während das Kind weiterschreiben kann (Plan 0006, Schritt 24;
/// Vertrag 0006, N37). Was der Aufruf selbst ergibt, prüft <see cref="HostCommandTests"/>; bis Plan 0006,
/// Schritt 34, standen diese Tests dort. Jeder Test hat seinen eigenen Rechnerzugang und seinen eigenen
/// Ordner. Geprüft wird an wirklichen Skripten, die nichts tun außer auszugeben, ein kurzlebiges Kind zu
/// starten und zu enden.
/// </summary>
public sealed class HostLeftoverTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("tirnanog-host-").FullName;

    public void Dispose() => Directory.Delete(_folder, recursive: true);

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

        // Unter Windows erbt das Kind beide Leitungen, auch wenn es eine davon umlenkt.
        var aside = OperatingSystem.IsWindows() ? 2 : open;

        // Beiseite liest der Dienst nur, was sich am Ende des Aufrufs in dessen Frist abbrechen ließ; sonst
        // schließt er die Leitung, sobald ihr Leser zurückkommt (ChildOutput). Auf einem ausgelasteten Rechner
        // reicht die Frist nicht immer, und dann zeigt der Versuch nichts (Plan 0006, Punkt 66). Dreimal
        // hintereinander ist kein Zufall mehr: der letzte Versuch zählt, wie er ausgeht.
        SystemHost host;
        var attempt = 0;
        do
        {
            host = new SystemHost();
            host.Run(script, [], Limits.Silence).ShouldNotBeNull().Output.ShouldBeNull();
        }
        while (!Settled(host, aside) && ++attempt < 3);

        host.OpenReads.ShouldBe(0);
        host.LeftoverReads.ShouldBe(aside);
        Wait.Eventually(() => host.LeftoverReads == 0, TimeSpan.FromSeconds(20)).ShouldBeTrue();
    }

    /// <summary>Am Aufruf hängt kein Lesen mehr, und abseits liest der Dienst so viele Leitungen wie erwartet.</summary>
    private static bool Settled(SystemHost host, int aside) =>
        Wait.Eventually(() => host.OpenReads == 0, TimeSpan.FromSeconds(1)) && host.LeftoverReads == aside;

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

        host.Run(script, [], Limits.Silence).ShouldNotBeNull().Output.ShouldBeNull();

        // Auf einem ausgelasteten Rechner braucht das Kind für seine dreitausend Zeilen über eine halbe Minute.
        Wait.Eventually(() => File.Exists(marker), TimeSpan.FromSeconds(120)).ShouldBeTrue();
        Wait.Eventually(() => host.LeftoverReads == 0, TimeSpan.FromSeconds(20)).ShouldBeTrue();
    }

    [Fact]
    public void Beyond_the_limit_the_output_of_the_oldest_command_is_closed_although_its_child_lives()
    {
        // Das Kind des ersten Befehls lebt etwa zwanzig Sekunden, das des zweiten etwa fünf – länger als die
        // Frist, die der Aufruf abwartet, und viel kürzer als das erste.
        var first = Script("erst", ["echo lief", "start \"\" /b ping -n 21 127.0.0.1"], ["echo lief", "sleep 20 &"], 0);
        var second = Script("dann", ["echo lief", "start \"\" /b ping -n 6 127.0.0.1"], ["echo lief", "sleep 5 &"], 0);
        var host = new SystemHost(leftoverLimit: 1);

        host.Run(first, [], Limits.Silence).ShouldNotBeNull().Output.ShouldBeNull();
        host.LeftoverReads.ShouldBe(2);
        host.Run(second, [], Limits.Silence).ShouldNotBeNull().Output.ShouldBeNull();

        // Gelesen werden nur noch die beiden Leitungen eines Befehls – und zwar die des zweiten: mit dessen
        // Kind endet das Lesen, lange bevor das Kind des ersten endet.
        Wait.Eventually(() => host.LeftoverReads == 2, TimeSpan.FromSeconds(3)).ShouldBeTrue();
        Wait.Eventually(() => host.LeftoverReads == 0, TimeSpan.FromSeconds(8)).ShouldBeTrue();
        host.OpenReads.ShouldBe(0);
    }

    [Fact]
    public void With_a_limit_of_zero_nothing_is_read_aside()
    {
        var script = Script("keins", ["echo lief", "start \"\" /b ping -n 9 127.0.0.1"], ["echo lief", "sleep 8 &"], 0);
        var host = new SystemHost(leftoverLimit: 0);

        host.Run(script, [], Limits.Silence).ShouldNotBeNull().Output.ShouldBeNull();

        Wait.Eventually(() => host.LeftoverReads == 0, TimeSpan.FromSeconds(3)).ShouldBeTrue();
        host.OpenReads.ShouldBe(0);
    }

    [Fact]
    public void After_a_command_that_was_ended_for_taking_too_long_no_read_stays_pending()
    {
        var script = Script("haengt", ["ping -n 30 127.0.0.1 >nul"], ["sleep 30"], 0);
        var host = new SystemHost();

        host.Run(script, [], TimeSpan.FromMilliseconds(300)).ShouldBeNull();

        host.OpenReads.ShouldBe(0);
        Wait.Eventually(() => host.LeftoverReads == 0, TimeSpan.FromSeconds(5)).ShouldBeTrue();
    }

    [Fact]
    public void After_a_command_that_answered_no_read_stays_pending_and_the_count_is_not_below_zero()
    {
        var script = Script("zweimal", ["echo lief", "echo auch 1>&2"], ["echo lief", "echo auch 1>&2"], 0);
        var host = new SystemHost();

        host.Run(script, [], Limits.Answer).ShouldNotBeNull().Output.ShouldNotBeNull().Trim().ShouldBe("lief");
        host.Query(script, [], Limits.Answer).ShouldNotBeNull();

        host.OpenReads.ShouldBe(0);
        host.LeftoverReads.ShouldBe(0);
    }

    private string Script(string name, string[] windows, string[] unix, int code) =>
        Scripts.Write(_folder, name, windows, unix, code);
}
