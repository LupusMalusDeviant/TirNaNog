using TirNaNog.Dienst;
using TirNaNog.Tests.Support;

namespace TirNaNog.Tests;

/// <summary>
/// Tests dafür, was ein Aufruf von git ergibt, wenn git selbst endet, ein Kind von ihm aber die Ausgabe offen
/// hält – ein Hook etwa, der etwas im Hintergrund startet (Plan 0006, Schritt 27; Vertrag 0004, N48). An der
/// Stelle von git steht ein Skript, das nichts tut außer auszugeben, ein kurzlebiges Kind zu starten und zu
/// enden; ein Repo braucht es dafür nicht. Ein Test geht an das echte git, mit einem Hook in einem
/// Wegwerf-Repo.
/// </summary>
public sealed class GitChildTests : IDisposable
{
    private static readonly TimeSpan Limit = TimeSpan.FromMilliseconds(500);

    /// <summary>Der Ordner, in dem „git" läuft. Das Kind hält ihn als Arbeitsordner, also keiner, der wegmuss.</summary>
    private static readonly string Cwd = Path.GetTempPath();

    private readonly string _folder = Directory.CreateTempSubdirectory("tirnanog-git-kind-").FullName;

    private string Worktree => Path.Combine(_folder, "projekt.worktrees", "a");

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
    public void A_reading_call_whose_child_keeps_the_output_open_gives_no_answer_and_does_not_wait_for_the_child()
    {
        var git = new Git(Held("liest", "echo true", 0), Limit);

        var watch = System.Diagnostics.Stopwatch.StartNew();
        var inside = git.IsWorkTree(Cwd);
        var listed = git.Worktrees(Cwd);
        var changes = git.Changes(Cwd, out var failure);
        var info = git.Info(Cwd, out var answered);
        watch.Stop();

        // Eine Ausgabe, die nicht zu Ende gelesen ist, deutet der Dienst nicht – auch nicht den Teil, der da ist.
        inside.ShouldBeFalse();
        listed.ShouldBeNull();
        changes.ShouldBeNull();
        failure.ShouldNotBeNull().ShouldContain("nicht zu Ende gelesen");

        // Für den Stand eines Projekts heißt das „keine Antwort", nicht „kein Repo" (Vertrag 0004, N49).
        info.ShouldBeNull();
        answered.ShouldBeFalse();
        watch.Elapsed.ShouldBeLessThan(TimeSpan.FromSeconds(6));
    }

    /// <summary>
    /// Das Kind lebt nach dem Aufruf noch etwa vier Sekunden. An den Fäden, die der Dienst für alles andere
    /// braucht, liest danach nichts mehr; weitergelesen wird abseits, und nur so lange, wie das Kind lebt.
    /// </summary>
    [Fact]
    public void After_a_call_whose_child_keeps_the_output_open_it_is_read_aside_until_the_child_ends()
    {
        var script = Script("offen", ["echo true", "start \"\" /b ping -n 5 127.0.0.1"], ["echo true", "sleep 4 &"], 0);
        var git = new Git(script, Limit);

        git.IsWorkTree(Cwd).ShouldBeFalse();

        git.OpenReads.ShouldBe(0);
        git.LeftoverReads.ShouldBe(2);
        Eventually(() => git.LeftoverReads == 0, TimeSpan.FromSeconds(20)).ShouldBeTrue();
    }

    /// <summary>
    /// Ob ein Worktree angelegt oder entfernt ist, sagt der Exitcode von git, nicht seine Ausgabe. Ginge er
    /// verloren, stünde nach einem gelungenen Anlegen ein Worktree da, den der Hub nicht als seinen kennt.
    /// </summary>
    [Theory]
    [InlineData(0)]
    [InlineData(128)]
    public void A_changing_call_whose_child_keeps_the_output_open_keeps_the_exit_code_of_git(int code)
    {
        var git = new Git(Held("aendert", "echo vorbereitet", code), Limit);

        var watch = System.Diagnostics.Stopwatch.StartNew();
        var added = git.AddWorktree(Cwd, Worktree, "tnn/a", null);
        var removed = git.RemoveWorktree(Cwd, Worktree, force: false);
        watch.Stop();

        added.ExitCode.ShouldBe(code);
        removed.ExitCode.ShouldBe(code);
        added.Ok.ShouldBe(code == 0);
        added.Output.ShouldBeEmpty();
        if (code != 0)
        {
            added.Message.ShouldContain("Exitcode 128");
            added.Message.ShouldContain("nicht zu Ende");
        }

        watch.Elapsed.ShouldBeLessThan(TimeSpan.FromSeconds(6));
    }

    /// <summary>
    /// Das Kind schreibt nach drei Sekunden noch gut hundert Kilobyte in die geerbte Ausgabe und legt danach
    /// eine Datei an. Der Dienst beendet es nicht, auch nicht dadurch, dass er seine Leitung schließt.
    /// </summary>
    [Fact]
    public void A_child_of_git_that_writes_into_the_output_after_the_call_is_not_cut_off()
    {
        const string Line = "zeile-zeile-zeile-zeile-zeile-zeile-zeile";
        var marker = Path.Combine(_folder, "spaet.marke");
        var script = Script(
            "spaet",
            [
                "echo true",
                "start \"\" /b cmd /c \"ping -n 4 127.0.0.1 >nul & (for /L %%i in (1,1,3000) do @echo " + Line + ")"
                    + $" & echo ueberlebt > \"{marker}\"\"",
            ],
            [
                "echo true",
                "(sleep 3; i=0; while [ $i -lt 3000 ]; do echo " + Line + "; i=$((i+1)); done;"
                    + $" echo ueberlebt > '{marker}') &",
            ],
            0);
        var git = new Git(script, Limit);

        git.IsWorkTree(Cwd).ShouldBeFalse();

        Eventually(() => File.Exists(marker), TimeSpan.FromSeconds(20)).ShouldBeTrue();
    }

    /// <summary>
    /// Am echten git: <c>worktree add</c> ruft den Hook <c>post-checkout</c>, und der lässt ein Kind zurück,
    /// das zwölf Sekunden lebt. git endet mit 0, seine Ausgabe bleibt offen.
    /// </summary>
    [Fact]
    public void A_worktree_whose_hook_leaves_a_child_behind_is_added_and_counts_as_added()
    {
        TempRepo.Require();
        using var repo = new TempRepo();
        var hooks = Path.Combine(repo.Path, ".git", "hooks");
        Directory.CreateDirectory(hooks);
        var hook = Path.Combine(hooks, "post-checkout");
        File.WriteAllText(hook, "#!/bin/sh\n(cd / && sleep 12) &\nexit 0\n");
        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(hook, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }

        var git = new Git("git", TimeSpan.FromSeconds(3));
        var path = Path.Combine(repo.Root, "projekt.worktrees", "a");

        var watch = System.Diagnostics.Stopwatch.StartNew();
        var added = git.AddWorktree(repo.Path, path, "tnn/a", null);
        watch.Stop();

        added.Ok.ShouldBeTrue(added.Message);
        Directory.Exists(path).ShouldBeTrue();
        watch.Elapsed.ShouldBeLessThan(TimeSpan.FromSeconds(10));
        git.OpenReads.ShouldBe(0);

        // Dass hier wirklich ein Kind die Ausgabe hält, zeigt die Leitung, die abseits weitergelesen wird.
        git.LeftoverReads.ShouldBeGreaterThan(0);
    }

    [Fact]
    public void A_child_that_closes_the_output_within_the_limit_costs_nothing()
    {
        // Das Kind hält die Ausgabe nur etwa zwei Sekunden: darauf wartet der Aufruf, und nichts geht verloren.
        var script = Script("kurz", ["echo true", "start \"\" /b ping -n 3 127.0.0.1 >nul"], ["echo true", "sleep 2 &"], 0);
        var git = new Git(script, TimeSpan.FromSeconds(10));

        git.IsWorkTree(Cwd).ShouldBeTrue();

        git.OpenReads.ShouldBe(0);
        git.LeftoverReads.ShouldBe(0);
    }

    [Fact]
    public void A_git_that_does_not_end_in_time_is_ended_and_gives_no_answer()
    {
        var script = Script("haengt", ["ping -n 30 127.0.0.1 >nul"], ["sleep 30"], 0);
        var git = new Git(script, TimeSpan.FromMilliseconds(300));

        var watch = System.Diagnostics.Stopwatch.StartNew();
        var added = git.AddWorktree(Cwd, Worktree, "tnn/a", null);
        watch.Stop();

        added.ExitCode.ShouldBe(-1);
        added.Message.ShouldContain("nicht geantwortet");
        git.IsWorkTree(Cwd).ShouldBeFalse();
        watch.Elapsed.ShouldBeLessThan(TimeSpan.FromSeconds(6));
        git.OpenReads.ShouldBe(0);
        Eventually(() => git.LeftoverReads == 0, TimeSpan.FromSeconds(5)).ShouldBeTrue();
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

    /// <summary>Ein „git", das eine Zeile ausgibt, ein Kind zurücklässt, das etwa acht Sekunden lebt, und endet.</summary>
    private string Held(string name, string first, int code) =>
        Script(name, [first, "start \"\" /b ping -n 9 127.0.0.1"], [first, "sleep 8 &"], code);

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
