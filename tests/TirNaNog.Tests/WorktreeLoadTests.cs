using TirNaNog.App.Model;
using TirNaNog.Core;
using TirNaNog.Protocol;

namespace TirNaNog.Tests;

/// <summary>
/// Tests dafür, wann die Ansicht „Projekte" die Worktrees des gewählten Projekts neu lädt und was sie unter
/// „Worktrees" schreibt (Vertrag 0004, N53 und N54 f und g; Plan 0006, Punkte 54, 55, 58 und 59). Die
/// Entscheidung liegt im Modell der Ansicht; das Fenster führt sie nur aus.
/// </summary>
public sealed class WorktreeLoadTests
{
    private const string Silent = "git antwortet nicht: X:\\Code\\Hub";

    private static readonly DateTimeOffset Now = new(2026, 12, 15, 10, 30, 0, TimeSpan.Zero);

    private static readonly ProjectGit Main = new("main", "7dc9aef", false);

    private static Project Project(string id = "hub", ProjectGit? git = null, bool unanswered = false, int sessions = 0) =>
        new(id, id, @"X:\Code\Hub", true, git ?? Main, null, null, sessions, Now) { GitUnanswered = unanswered };

    private static Session Session(string id, SessionState state = SessionState.Working, string project = "hub") =>
        new(id, "Titel", "signal-abo", "signal", project, @"X:\Code\Hub", state, Now, null, StateSource.Signal, false, 1, null,
            Now, Now, null, null, null);

    /// <summary>Eine Ansicht, die das Projekt gesehen und seine Worktrees geladen hat.</summary>
    private static WorktreeLoad Loaded(Project project)
    {
        var load = new WorktreeLoad();
        load.Seen(project, []).ShouldBe(WorktreeStep.LoadEmpty);
        load.Loaded(load.Begin()).ShouldBeTrue();
        return load;
    }

    /// <summary>Eine Ansicht, deren Laden für das Projekt mit diesem Fehler endete.</summary>
    private static WorktreeLoad Failed(Project project, int code, string message, bool tableShown = false)
    {
        var load = new WorktreeLoad();
        load.Seen(project, []);
        load.Failed(load.Begin(), code, message, tableShown).ShouldBe(WorktreeStep.Keep);
        return load;
    }

    [Fact]
    public void A_project_seen_for_the_first_time_is_loaded_with_an_empty_table()
    {
        var load = Loaded(Project());

        load.Seen(Project("anderes"), []).ShouldBe(WorktreeStep.LoadEmpty);
    }

    [Fact]
    public void Nothing_is_loaded_again_while_the_project_stays_as_it_is()
    {
        var load = Loaded(Project());

        load.Seen(Project(), []).ShouldBe(WorktreeStep.Keep);
        load.Note.ShouldBeNull();
    }

    [Fact]
    public void A_change_of_the_git_state_or_of_the_running_sessions_loads_again_and_keeps_the_table()
    {
        var load = Loaded(Project());

        load.Seen(Project(git: Main with { Branch = "tnn/neu" }), []).ShouldBe(WorktreeStep.Load);
        load.Loaded(load.Begin());
        load.Seen(Project(git: Main with { Branch = "tnn/neu" }), [Session("s1")]).ShouldBe(WorktreeStep.Load);
        load.Loaded(load.Begin());
        load.Seen(Project(git: Main with { Branch = "tnn/neu" }, sessions: 1), [Session("s1")]).ShouldBe(WorktreeStep.Load);
    }

    [Fact]
    public void Sessions_that_ended_or_belong_to_another_project_do_not_count()
    {
        var load = Loaded(Project());

        load.Seen(Project(), [Session("s1", SessionState.Exited), Session("s2", project: "anderes")]).ShouldBe(WorktreeStep.Keep);
    }

    /// <summary>Schweigt git, bleibt die geladene Tabelle stehen, statt dass ein Laden an demselben git scheitert (N53).</summary>
    [Fact]
    public void That_git_falls_silent_or_answers_again_is_no_reason_to_load_a_table_that_stands()
    {
        var load = Loaded(Project());

        load.Seen(Project(unanswered: true), []).ShouldBe(WorktreeStep.Keep);
        load.Seen(Project(), []).ShouldBe(WorktreeStep.Keep);
    }

    /// <summary>Plan 0006, Punkt 58: sonst bliebe die Tabelle nach einem Fehler leer.</summary>
    [Fact]
    public void After_another_error_the_next_message_loads_again_and_the_error_stands_until_then()
    {
        var load = Failed(Project(), ErrorCodes.NoGit, "Kein Git-Repo, oder git fehlt: X:\\Code\\Hub");

        load.Note.ShouldBe("Kein Git-Repo, oder git fehlt: X:\\Code\\Hub");
        load.Seen(Project(), []).ShouldBe(WorktreeStep.Load);
        load.Loaded(load.Begin()).ShouldBeTrue();
        load.Note.ShouldBeNull();
        load.Seen(Project(), []).ShouldBe(WorktreeStep.Keep);
    }

    [Fact]
    public void When_git_did_not_answer_the_view_says_so_and_not_that_there_is_no_repository()
    {
        var load = Failed(Project(unanswered: true), ErrorCodes.GitUnanswered, Silent);

        load.Note.ShouldBe("git antwortet gerade nicht. Die Worktrees lassen sich im Augenblick nicht lesen.");
        load.Note.ShouldBe(ProjectText.WorktreesUnread);
    }

    /// <summary>Den Hinweis im Kopf des Projekts gibt es dann schon (N53 g); unter der Tabelle steht nichts.</summary>
    [Fact]
    public void A_table_that_was_loaded_stays_without_a_note_when_git_does_not_answer()
    {
        var load = Loaded(Project());
        load.Seen(Project(unanswered: true, sessions: 1), []).ShouldBe(WorktreeStep.Load);

        load.Failed(load.Begin(), ErrorCodes.GitUnanswered, Silent, tableShown: true).ShouldBe(WorktreeStep.Keep);

        load.Note.ShouldBeNull();
    }

    [Fact]
    public void While_git_stays_silent_the_view_does_not_ask_again_whatever_else_changes()
    {
        var load = Failed(Project(unanswered: true), ErrorCodes.GitUnanswered, Silent);

        load.Seen(Project(unanswered: true), []).ShouldBe(WorktreeStep.Keep);
        load.Seen(Project(unanswered: true, sessions: 2), [Session("s1")]).ShouldBe(WorktreeStep.Keep);
        load.Note.ShouldBe(ProjectText.WorktreesUnread);
    }

    [Fact]
    public void When_the_project_says_git_answers_again_the_view_loads_even_with_the_same_state()
    {
        var load = Failed(Project(unanswered: true), ErrorCodes.GitUnanswered, Silent);

        load.Seen(Project(), []).ShouldBe(WorktreeStep.Load);
        load.Loaded(load.Begin()).ShouldBeTrue();
        load.Note.ShouldBeNull();
        load.Seen(Project(), []).ShouldBe(WorktreeStep.Keep);
    }

    /// <summary>
    /// Plan 0006, Punkt 59: die Mitteilung, dass git wieder antwortet, kommt, während ein Laden noch läuft, und
    /// dieses Laden scheitert danach an seiner Frist. Ohne Nachladen bliebe die Meldung stehen.
    /// </summary>
    [Fact]
    public void When_git_answered_again_while_a_load_was_running_a_failed_load_is_repeated()
    {
        var load = new WorktreeLoad();
        load.Seen(Project(), []);
        var round = load.Begin();
        load.Seen(Project(unanswered: true), []).ShouldBe(WorktreeStep.Keep);
        load.Seen(Project(), []).ShouldBe(WorktreeStep.Keep);

        load.Failed(round, ErrorCodes.GitUnanswered, Silent, tableShown: false).ShouldBe(WorktreeStep.Load);
    }

    /// <summary>
    /// Plan 0006, Punkt 60: das Fenster reicht mehrere Mitteilungen am Stück herein und zeichnet erst danach.
    /// Von „schweigt" und „antwortet wieder" in einem Schub sieht die Ansicht nur den Stand am Ende – oder gar
    /// nichts, wenn der Dienst die Mitteilung nicht loswurde. Sie darf danach nicht auf eine Mitteilung warten,
    /// die schon gekommen ist.
    /// </summary>
    [Fact]
    public void When_the_project_last_said_that_git_answers_a_load_git_did_not_answer_is_repeated()
    {
        var load = new WorktreeLoad();
        load.Seen(Project(), []);
        var round = load.Begin();
        load.Seen(Project(), []).ShouldBe(WorktreeStep.Keep);

        load.Failed(round, ErrorCodes.GitUnanswered, Silent, tableShown: false).ShouldBe(WorktreeStep.Load);
        load.Note.ShouldBe(ProjectText.WorktreesUnread);
    }

    /// <summary>
    /// Plan 0006, Punkt 64: verdeckt fragt die Ansicht den Dienst nicht, auch nicht zum Nachladen. Das Laden
    /// geht dabei nicht verloren: der nächste Blick auf dasselbe Projekt holt es nach, einmal.
    /// </summary>
    [Fact]
    public void A_repeat_the_view_does_not_start_is_asked_for_again_at_the_next_look()
    {
        var load = new WorktreeLoad();
        load.Seen(Project(), []);
        load.Failed(load.Begin(), ErrorCodes.GitUnanswered, Silent, tableShown: false).ShouldBe(WorktreeStep.Load);

        load.Seen(Project(), []).ShouldBe(WorktreeStep.Load);

        load.Loaded(load.Begin()).ShouldBeTrue();
        load.Seen(Project(), []).ShouldBe(WorktreeStep.Keep);
    }

    /// <summary>Sagt das Projekt beim nächsten Blick „ohne Antwort", wartet die Ansicht auch mit dem gemerkten Laden.</summary>
    [Fact]
    public void A_repeat_the_view_does_not_start_waits_while_the_project_says_git_does_not_answer()
    {
        var load = new WorktreeLoad();
        load.Seen(Project(), []);
        load.Failed(load.Begin(), ErrorCodes.GitUnanswered, Silent, tableShown: false).ShouldBe(WorktreeStep.Load);

        load.Seen(Project(unanswered: true), []).ShouldBe(WorktreeStep.Keep);
        load.Seen(Project(), []).ShouldBe(WorktreeStep.Load);
    }

    /// <summary>Das wiederholte Laden ist ein Laden wie jedes: sagt das Projekt inzwischen „ohne Antwort", wartet die Ansicht.</summary>
    [Fact]
    public void A_repeated_load_that_fails_waits_once_the_project_says_git_does_not_answer()
    {
        var load = new WorktreeLoad();
        load.Seen(Project(), []);
        load.Failed(load.Begin(), ErrorCodes.GitUnanswered, Silent, tableShown: false).ShouldBe(WorktreeStep.Load);
        var again = load.Begin();
        load.Seen(Project(unanswered: true), []).ShouldBe(WorktreeStep.Keep);

        load.Failed(again, ErrorCodes.GitUnanswered, Silent, tableShown: false).ShouldBe(WorktreeStep.Keep);

        load.Seen(Project(unanswered: true), []).ShouldBe(WorktreeStep.Keep);
        load.Seen(Project(), []).ShouldBe(WorktreeStep.Load);
    }

    [Fact]
    public void A_load_git_did_not_answer_is_not_repeated_while_the_project_says_so()
    {
        var load = new WorktreeLoad();
        load.Seen(Project(), []);
        var round = load.Begin();
        load.Seen(Project(), []).ShouldBe(WorktreeStep.Keep);
        load.Seen(Project(unanswered: true), []).ShouldBe(WorktreeStep.Keep);

        load.Failed(round, ErrorCodes.GitUnanswered, Silent, tableShown: false).ShouldBe(WorktreeStep.Keep);
    }

    [Fact]
    public void The_result_of_a_load_that_was_overtaken_does_not_count()
    {
        var load = Loaded(Project());
        load.Seen(Project(sessions: 1), []);
        var old = load.Begin();
        load.Seen(Project(sessions: 2), []).ShouldBe(WorktreeStep.Load);
        var current = load.Begin();

        load.Loaded(old).ShouldBeFalse();
        load.Failed(old, ErrorCodes.NoGit, "zu spät", tableShown: true).ShouldBe(WorktreeStep.Keep);

        load.Note.ShouldBeNull();
        load.Loaded(current).ShouldBeTrue();
    }

    /// <summary>Nach einer neuen Verbindung, nach dem Anlegen oder Entfernen eines Worktrees, und wenn das Projekt kein Repo mehr ist.</summary>
    [Fact]
    public void After_forgetting_the_project_is_loaded_again_and_an_earlier_load_does_not_count()
    {
        var load = Failed(Project(unanswered: true), ErrorCodes.GitUnanswered, Silent);
        var running = load.Begin();

        load.Forget();

        load.Note.ShouldBeNull();
        load.Loaded(running).ShouldBeFalse();
        load.Seen(Project(unanswered: true), []).ShouldBe(WorktreeStep.LoadEmpty);
    }

    [Fact]
    public void Another_project_starts_without_the_note_of_the_one_before()
    {
        var load = Failed(Project(unanswered: true), ErrorCodes.GitUnanswered, Silent);

        load.Seen(Project("anderes"), []).ShouldBe(WorktreeStep.LoadEmpty);

        load.Note.ShouldBeNull();
    }
}
