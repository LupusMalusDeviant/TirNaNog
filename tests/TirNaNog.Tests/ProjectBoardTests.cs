using TirNaNog.App.Model;
using TirNaNog.Core;

namespace TirNaNog.Tests;

/// <summary>
/// Tests für das Modell der Ansicht „Projekte" (Vertrag 0004, Oberfläche): der Stand der Projekte, wie
/// Projekte und Worktrees heißen, und was sich an einer Zeile der Worktree-Tabelle tun lässt.
/// </summary>
public sealed class ProjectBoardTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 9, 10, 30, 0, TimeSpan.Zero);

    private const string Folder = @"X:\Code\Hub";

    private static Project Project(
        string id = "hub", string? name = null, ProjectGit? git = null, bool exists = true, string? root = null, int sessions = 0) =>
        new(id, name ?? id, Folder, exists, git, null, root, sessions, Now);

    private static Worktree Tree(
        string path, string? branch, bool main = false, bool managed = true, bool dirty = false, params string[] sessions) =>
        new(path, branch, "7dc9aef", main, managed, dirty, sessions);

    private static Session Session(string id, string cwd, string? worktree = null, string title = "Titel") =>
        new(id, title, "signal-abo", "signal", "hub", cwd, SessionState.Working, Now, null, StateSource.Signal, false, 1, null,
            Now, Now, null, null, worktree);

    [Fact]
    public void Projects_are_listed_by_name_and_do_not_jump_when_one_changes()
    {
        var board = new ProjectBoard();
        board.Replace([Project("b", "Brokkr"), Project("z", "alpha"), Project("t", "TirNaNog")]);

        board.Apply(Project("b", "Brokkr", sessions: 3));

        board.Ordered().Select(p => p.Name).ShouldBe(["alpha", "Brokkr", "TirNaNog"]);
        board.Find("b")!.Sessions.ShouldBe(3);
    }

    [Fact]
    public void The_list_from_the_service_replaces_what_was_known()
    {
        var board = new ProjectBoard();
        board.Replace([Project("alt")]);

        board.Replace([Project("neu")]);

        board.Count.ShouldBe(1);
        board.Find("alt").ShouldBeNull();
        board.Find(null).ShouldBeNull();
    }

    [Fact]
    public void The_selection_stays_while_the_project_exists_and_falls_to_the_first_otherwise()
    {
        var board = new ProjectBoard();
        board.Selection(null).ShouldBeNull();
        board.Replace([Project("b", "Brokkr"), Project("a", "Alpha")]);

        board.Selection("b").ShouldBe("b");
        board.Remove("b");

        board.Selection("b").ShouldBe("a");
    }

    [Fact]
    public void The_line_below_a_project_names_branch_and_unsaved_changes()
    {
        ProjectText.GitLine(Project(git: new ProjectGit("main", "7dc9aef", false))).ShouldBe("Zweig main");
        ProjectText.GitLine(Project(git: new ProjectGit("main", "7dc9aef", true))).ShouldBe("Zweig main · ungesichert");
        ProjectText.GitLine(Project(git: new ProjectGit(null, "7dc9aef", false))).ShouldBe("Stand 7dc9aef, ohne Zweig");
        ProjectText.GitLine(Project(git: new ProjectGit(null, null, false))).ShouldBe("noch ohne Commit");
        ProjectText.GitLine(Project()).ShouldBe("kein Git-Repo");
        ProjectText.GitLine(Project(git: new ProjectGit("main", "7dc9aef", false), exists: false)).ShouldBe("Ordner fehlt");
    }

    // ---- git hat zuletzt nicht geantwortet (Plan 0006, Punkt 51; Vertrag 0004, N53 g und h) -----------

    [Fact]
    public void While_git_does_not_answer_the_line_says_that_the_state_is_the_last_one_read()
    {
        var main = new ProjectGit("main", "7dc9aef", true);

        ProjectText.GitLine(Project(git: main) with { GitUnanswered = true }).ShouldBe("Zweig main · ungesichert · zuletzt gelesen");
        ProjectText.GitLine(Project(git: main with { Dirty = false }) with { GitUnanswered = true }).ShouldBe("Zweig main · zuletzt gelesen");

        // Ohne je gelesenen Stand ist der Ordner nicht „kein Git-Repo": das weiß der Hub nicht.
        ProjectText.GitLine(Project() with { GitUnanswered = true }).ShouldBe("Git-Stand unbekannt");

        // Fehlt der Ordner, wird git nicht gefragt.
        ProjectText.GitLine(Project(git: main, exists: false) with { GitUnanswered = true }).ShouldBe("Ordner fehlt");
    }

    [Fact]
    public void The_note_says_what_the_hub_knows_and_is_only_there_while_git_does_not_answer()
    {
        var main = new ProjectGit("main", "7dc9aef", false);

        ProjectText.GitNote(Project(git: main)).ShouldBeNull();
        ProjectText.GitNote(Project()).ShouldBeNull();
        ProjectText.GitNote(Project(git: main, exists: false) with { GitUnanswered = true }).ShouldBeNull();
        ProjectText.GitNote(Project(git: main) with { GitUnanswered = true })
            .ShouldBe("git antwortet gerade nicht. Gezeigt wird der zuletzt gelesene Stand.");
        ProjectText.GitNote(Project() with { GitUnanswered = true })
            .ShouldBe("git antwortet gerade nicht. Der Git-Stand ist noch nicht gelesen.");
    }

    [Fact]
    public void A_project_whose_git_never_answered_does_not_blame_a_missing_repository_for_its_worktrees()
    {
        var reason = ProjectText.NoWorktrees(Project() with { GitUnanswered = true });

        reason.ShouldNotBeNull().ShouldContain("git antwortet gerade nicht");
        reason.ShouldNotContain("Kein Git-Repo");

        // Mit einem zuletzt gelesenen Stand bleiben die Worktrees wählbar, wie bisher.
        ProjectText.NoWorktrees(Project(git: new ProjectGit("main", "7dc9aef", false)) with { GitUnanswered = true }).ShouldBeNull();
    }

    [Fact]
    public void A_row_whose_git_did_not_answer_is_read_out_with_the_note()
    {
        var silent = Project(git: new ProjectGit("main", "7dc9aef", false), sessions: 2) with { GitUnanswered = true };

        ProjectRow.Of(silent).Unanswered.ShouldBeTrue();
        ProjectRow.Of(silent).Spoken.ShouldBe("hub, Zweig main · zuletzt gelesen, git antwortet nicht, 2 Sitzungen");
        ProjectRow.Of(silent with { GitUnanswered = false }).Unanswered.ShouldBeFalse();
        ProjectRow.Of(silent with { GitUnanswered = false }).Spoken.ShouldBe("hub, Zweig main, 2 Sitzungen");

        // Fehlt der Ordner, steht kein Warnzeichen für git an der Zeile.
        ProjectRow.Of(silent with { Exists = false }).Unanswered.ShouldBeFalse();
    }

    [Theory]
    [InlineData(0, "–")]
    [InlineData(1, "1 Sitzung")]
    [InlineData(4, "4 Sitzungen")]
    public void The_number_of_sessions_is_said_the_way_one_says_it(int count, string expected)
    {
        ProjectText.SessionCount(count).ShouldBe(expected);
    }

    [Fact]
    public void Every_profile_says_what_it_runs_on()
    {
        ProjectText.Billing(Billing.Subscription).ShouldBe("dein Abo");
        ProjectText.Billing(Billing.Local).ShouldBe("lokal");
        ProjectText.Billing(Billing.Remote).ShouldBe("über die Quelle ins Netz");
        ProjectText.Billing(Billing.Unknown).ShouldBe("eigene Anmeldung der CLI");
    }

    [Fact]
    public void A_session_says_what_it_ran_on_at_its_start_even_if_the_profile_changed_since()
    {
        var session = new Session(
            "01JE0000000000000000000001", "Titel", "eigenes", "claude", null, @"C:\projekt", SessionState.Idle,
            DateTimeOffset.UnixEpoch, null, StateSource.Process, false, 1, null, DateTimeOffset.UnixEpoch,
            DateTimeOffset.UnixEpoch, null, null);
        var profile = new Profile("eigenes", "Eigenes", "claude", Billing.Subscription, true, null);

        ProjectText.RunsOn(session with { Billing = Billing.Remote }, profile).ShouldBe("über die Quelle ins Netz");
        ProjectText.RunsOn(session with { Billing = Billing.Local }, null).ShouldBe("lokal");

        // Eine Sitzung aus einer Fassung vor Stufe C nennt nichts: dann gilt ihr Profil, sonst nichts.
        ProjectText.RunsOn(session, profile).ShouldBe("dein Abo");
        ProjectText.RunsOn(session, null).ShouldBeEmpty();
    }

    [Fact]
    public void A_project_without_git_or_without_its_folder_says_why_it_offers_no_worktrees()
    {
        ProjectText.NoWorktrees(Project(git: new ProjectGit("main", "7dc9aef", false))).ShouldBeNull();
        ProjectText.NoWorktrees(Project())!.ShouldContain("Kein Git-Repo");
        ProjectText.NoWorktrees(Project(exists: false))!.ShouldContain("Der Ordner fehlt");
    }

    [Fact]
    public void A_worktree_at_the_usual_place_is_called_by_its_name_and_any_other_by_its_path()
    {
        var project = Project();

        ProjectText.Folder(Tree(Folder, "main", main: true), project).ShouldBe("Hauptordner");
        ProjectText.Folder(Tree(@"X:\Code\Hub.worktrees\profil-pflege", "tnn/profil-pflege"), project).ShouldBe(@"…\profil-pflege");
        ProjectText.Folder(Tree("X:/Code/Hub.worktrees/profil-pflege", "tnn/profil-pflege"), project).ShouldBe("…/profil-pflege");
        ProjectText.Folder(Tree(@"X:\Versuche\hub-alt", "versuch/alt"), project).ShouldBe(@"X:\Versuche\hub-alt");
        ProjectText.Folder(Tree(@"D:\Baeume\a", "tnn/a"), Project(root: @"D:\Baeume")).ShouldBe(@"…\a");
    }

    [Fact]
    public void A_long_path_elsewhere_is_cut_to_its_last_two_parts()
    {
        var project = Project();

        ProjectText.Folder(Tree(@"C:\Users\nutzer\AppData\Local\Temp\probe\hub-alt", "versuch/alt"), project)
            .ShouldBe(@"…\probe\hub-alt");
        ProjectText.Folder(Tree("/home/nutzer/quellen/versuche/probe/hub-alt/", "versuch/alt"), project)
            .ShouldBe("…/probe/hub-alt");
    }

    [Fact]
    public void A_session_says_where_in_the_project_it_works()
    {
        var project = Project();
        IReadOnlyList<Worktree> worktrees = [Tree(Folder, "main", main: true), Tree("X:/Code/Hub.worktrees/a", "tnn/a")];

        ProjectText.Where(Session("1", Folder), project, worktrees).ShouldBe("Hauptordner");
        ProjectText.Where(Session("2", @"X:\Code\Hub\src\Kern"), project, worktrees).ShouldBe("Kern");
        ProjectText.Where(Session("3", @"X:\Code\Hub.worktrees\a", @"X:\Code\Hub.worktrees\a"), project, worktrees).ShouldBe("tnn/a");

        // Solange die Liste der Worktrees noch nicht da ist, steht der Name des Ordners.
        ProjectText.Where(Session("4", @"X:\Code\Hub.worktrees\b", @"X:\Code\Hub.worktrees\b"), project, []).ShouldBe("b");
    }

    [Fact]
    public void The_main_folder_can_neither_be_removed_nor_started_in_from_the_table()
    {
        var line = ProjectText.Lines(Project(), [Tree(Folder, "main", main: true, managed: false, dirty: true)], _ => null).Single();

        line.Folder.ShouldBe("Hauptordner");
        line.State.ShouldBe("ungesichert");
        line.Sessions.ShouldBe("–");
        line.CanStart.ShouldBeFalse();
        line.CanRemove.ShouldBeFalse();
        line.Note.ShouldBeNull();
    }

    [Fact]
    public void A_free_worktree_of_the_hub_offers_a_session_and_its_removal()
    {
        var line = ProjectText.Lines(Project(), [Tree(@"X:\Code\Hub.worktrees\a", "tnn/a")], _ => null).Single();

        line.Branch.ShouldBe("tnn/a");
        line.Head.ShouldBe("7dc9aef");
        line.State.ShouldBe("sauber");
        line.CanStart.ShouldBeTrue();
        line.CanRemove.ShouldBeTrue();
        line.Note.ShouldBeNull();
        line.Spoken.ShouldBe(@"…\a, Zweig tnn/a, sauber");
    }

    [Fact]
    public void A_worktree_with_a_running_session_names_it_and_cannot_be_removed()
    {
        var line = ProjectText.Lines(
            Project(), [Tree(@"X:\Code\Hub.worktrees\a", "tnn/a", sessions: ["01A", "01B"])],
            id => id == "01A" ? "Profile pflegen" : null).Single();

        line.Sessions.ShouldBe("Profile pflegen, 01B");
        line.CanStart.ShouldBeFalse();
        line.CanRemove.ShouldBeFalse();
        line.Note.ShouldBe("Sitzung läuft darin");
    }

    [Fact]
    public void A_worktree_the_hub_did_not_create_is_shown_and_never_offered_for_removal()
    {
        var line = ProjectText.Lines(
            Project(), [Tree(@"X:\Versuche\hub-alt", null, managed: false)], _ => null).Single();

        line.Branch.ShouldBe("ohne Zweig");
        line.CanStart.ShouldBeTrue();
        line.CanRemove.ShouldBeFalse();
        line.Note.ShouldBe("nicht vom Hub angelegt");
    }

    [Fact]
    public void The_question_before_a_forced_removal_lists_the_files_that_would_be_lost()
    {
        var few = ProjectText.ForceQuestion(@"…\a", ["neu.txt"]);
        var many = ProjectText.ForceQuestion(@"…\a", [.. Enumerable.Range(1, 15).Select(i => $"datei-{i}.cs")]);

        few.ShouldContain("1 Datei ist nicht gesichert");
        few.ShouldContain("neu.txt");
        few.ShouldContain("der Zweig bleibt stehen");
        many.ShouldContain("15 Dateien sind nicht gesichert");
        many.ShouldContain("datei-12.cs");
        many.ShouldNotContain("datei-13.cs");
        many.ShouldContain("und 3 weitere");
    }
}
