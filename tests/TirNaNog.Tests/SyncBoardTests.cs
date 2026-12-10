using TirNaNog.App.Model;
using TirNaNog.Core;

namespace TirNaNog.Tests;

/// <summary>
/// Tests für das Modell der Ansicht „Abgleich" (Vertrag 0006, Oberfläche, gewählte Variante A): was in der
/// Tabelle steht, was die Filter zählen, was die Plan-Zeile sagt und was vor dem Schreiben gefragt wird. Den
/// Stand bestimmt der Dienst; das Modell benennt ihn nur.
/// </summary>
public sealed class SyncBoardTests
{
    private static SkillEntry Entry(
        string name, SkillState state, SkillAction action, string? problem = null, params string[] hints) =>
        new(name, state, action, Files: 2, Bytes: 100, hints, problem);

    private static SkillReport Report(string? problem, params SkillEntry[] entries) => new(
        @"C:\Nutzer\.claude\skills",
        @"C:\Nutzer\.agents\skills",
        "plan-1",
        entries,
        [
            new SkillReader("claude", SkillReads.Source),
            new SkillReader("codex", SkillReads.Target),
            new SkillReader("opencode", SkillReads.Both),
            new SkillReader("signal", SkillReads.None),
        ],
        problem);

    /// <summary>Ein Stand mit jedem Zustand einmal.</summary>
    private static SyncBoard Board(string? problem = null)
    {
        var board = new SyncBoard();
        board.Replace(Report(
            problem,
            Entry("brokkr", SkillState.Touched, SkillAction.Conflict),
            Entry("fremd", SkillState.Foreign, SkillAction.Conflict),
            Entry("geht", SkillState.Orphan, SkillAction.Remove),
            Entry("hausstil-video", SkillState.Same, SkillAction.None),
            Entry("kopflos", SkillState.Invalid, SkillAction.Conflict, "SKILL.md hat keinen Kopf."),
            Entry("release", SkillState.Changed, SkillAction.Update, null, SkillRules.HintSlashCommands),
            Entry("sign-binary", SkillState.Missing, SkillAction.Copy, null, SkillRules.HintPaths, SkillRules.HintSettings),
            Entry("whiskers-mcp", SkillState.Excluded, SkillAction.None, null, SkillRules.HintMcpToolNames)));
        return board;
    }

    private static SkillLine Line(SyncBoard board, string name) => board.Lines(SkillFilter.All).Single(line => line.Name == name);

    // ---- Ohne Stand -------------------------------------------------------------------------------

    [Fact]
    public void Without_a_report_there_is_nothing_to_show_and_nothing_to_write()
    {
        var board = new SyncBoard();

        board.Lines(SkillFilter.All).ShouldBeEmpty();
        board.Chips().Select(chip => chip.Text).ShouldBe(["Alle 0", "Zu schreiben 0", "Konflikte 0", "Ausgenommen 0"]);
        board.PlanText().ShouldBe("Noch kein Stand.");
        board.CanWrite.ShouldBeFalse();
        board.AskWrite().ShouldBeNull();
        board.Where().ShouldBeEmpty();
        board.Readers().ShouldBeEmpty();
    }

    [Fact]
    public void Clearing_forgets_the_report()
    {
        var board = Board();

        board.Clear();

        board.Report.ShouldBeNull();
        board.Lines(SkillFilter.All).ShouldBeEmpty();
    }

    // ---- Tabelle ----------------------------------------------------------------------------------

    [Fact]
    public void The_table_keeps_the_order_of_the_report()
    {
        Board().Lines(SkillFilter.All).Select(line => line.Name).ShouldBe(
            ["brokkr", "fremd", "geht", "hausstil-video", "kopflos", "release", "sign-binary", "whiskers-mcp"]);
    }

    [Theory]
    [InlineData("sign-binary", "fehlt im Ziel", SkillTone.Working, "kopieren")]
    [InlineData("release", "Quelle geändert", SkillTone.Working, "erneuern")]
    [InlineData("geht", "nicht mehr gewollt", SkillTone.Working, "entfernen")]
    [InlineData("brokkr", "im Ziel geändert", SkillTone.Blocked, "Konflikt")]
    [InlineData("fremd", "fremder Ordner im Ziel", SkillTone.Blocked, "Konflikt")]
    [InlineData("kopflos", "taugt nicht", SkillTone.Failed, "Konflikt")]
    [InlineData("hausstil-video", "gleich", SkillTone.Done, "-")]
    [InlineData("whiskers-mcp", "ausgenommen", SkillTone.Idle, "-")]
    public void Each_state_has_its_words_its_tone_and_its_action(string name, string state, SkillTone tone, string action)
    {
        var line = Line(Board(), name);

        (line.State, line.Tone, line.Action).ShouldBe((state, tone, action));
    }

    [Fact]
    public void The_note_names_the_hints_in_words_or_a_dash()
    {
        var board = Board();

        Line(board, "sign-binary").Note.ShouldBe("Pfad unter ~/.claude, Einstellungen von Claude Code");
        Line(board, "sign-binary").NoteIsProblem.ShouldBeFalse();
        Line(board, "hausstil-video").Note.ShouldBe("–");
    }

    [Fact]
    public void A_problem_takes_the_place_of_the_hints()
    {
        var line = Line(Board(), "kopflos");

        line.Note.ShouldBe("SKILL.md hat keinen Kopf.");
        line.NoteIsProblem.ShouldBeTrue();
    }

    [Fact]
    public void Only_a_skill_changed_by_hand_can_be_overwritten()
    {
        Board().Lines(SkillFilter.All).Where(line => line.CanForce).Select(line => line.Name).ShouldBe(["brokkr"]);
    }

    [Fact]
    public void What_the_hub_would_sync_can_be_excluded_and_an_excluded_skill_can_be_taken_back()
    {
        var board = Board();

        board.Lines(SkillFilter.All).Where(line => line.CanExclude).Select(line => line.Name)
            .ShouldBe(["hausstil-video", "release", "sign-binary", "whiskers-mcp"]);
        board.Lines(SkillFilter.All).Where(line => line.Excluded).Select(line => line.Name).ShouldBe(["whiskers-mcp"]);
    }

    [Fact]
    public void An_excluded_skill_that_still_lies_in_the_target_says_so_and_can_be_taken_back()
    {
        var board = new SyncBoard();
        board.Replace(Report(
            null,
            new SkillEntry("liegt-noch", SkillState.Orphan, SkillAction.Remove, 1, 10, [SkillRules.HintPaths], Excluded: true),
            new SkillEntry("angefasst", SkillState.Touched, SkillAction.Conflict, 1, 10, [], Excluded: true),
            Entry("quelle-weg", SkillState.Orphan, SkillAction.Remove)));

        var line = Line(board, "liegt-noch");
        (line.CanExclude, line.Excluded).ShouldBe((true, true));
        line.Note.ShouldBe("ausgenommen, liegt noch im Ziel, Pfad unter ~/.claude");
        Line(board, "angefasst").Note.ShouldBe("ausgenommen, liegt noch im Ziel");
        (Line(board, "quelle-weg").CanExclude, Line(board, "quelle-weg").Excluded).ShouldBe((false, false));
        board.Lines(SkillFilter.Excluded).Select(shown => shown.Name).ShouldBe(["liegt-noch", "angefasst"]);
        board.Chips()[3].Text.ShouldBe("Ausgenommen 2");
    }

    [Fact]
    public void A_row_is_spoken_with_state_action_and_note()
    {
        var board = Board();

        Line(board, "release").Spoken.ShouldBe("release, Quelle geändert, Aktion erneuern, Schrägstrich-Befehl");
        Line(board, "hausstil-video").Spoken.ShouldBe("hausstil-video, gleich, –");
    }

    // ---- Filter -----------------------------------------------------------------------------------

    [Fact]
    public void The_filters_count_what_they_show()
    {
        var board = Board();

        board.Chips().ShouldBe(
        [
            new SkillChip(SkillFilter.All, "Alle 8"),
            new SkillChip(SkillFilter.ToWrite, "Zu schreiben 3"),
            new SkillChip(SkillFilter.Conflicts, "Konflikte 3"),
            new SkillChip(SkillFilter.Excluded, "Ausgenommen 1"),
        ]);
        board.Lines(SkillFilter.ToWrite).Select(line => line.Name).ShouldBe(["geht", "release", "sign-binary"]);
        board.Lines(SkillFilter.Conflicts).Select(line => line.Name).ShouldBe(["brokkr", "fremd", "kopflos"]);
        board.Lines(SkillFilter.Excluded).Select(line => line.Name).ShouldBe(["whiskers-mcp"]);
    }

    [Fact]
    public void The_selection_stays_while_its_row_is_shown_and_else_falls_to_the_first_row()
    {
        var board = Board();

        board.Selection("release", SkillFilter.All).ShouldBe("release");
        board.Selection("release", SkillFilter.Conflicts).ShouldBe("brokkr");
        board.Selection(null, SkillFilter.Excluded).ShouldBe("whiskers-mcp");
        new SyncBoard().Selection("release", SkillFilter.All).ShouldBeNull();
    }

    // ---- Plan -------------------------------------------------------------------------------------

    [Fact]
    public void The_plan_line_counts_what_would_be_written_and_what_stays()
    {
        Board().PlanText().ShouldBe("Plan: 1 kopieren, 1 erneuern, 1 entfernen · 3 Konflikte bleiben liegen");
    }

    [Fact]
    public void The_plan_line_leaves_out_what_does_not_happen()
    {
        var board = new SyncBoard();
        board.Replace(Report(
            null,
            Entry("a", SkillState.Missing, SkillAction.Copy),
            Entry("b", SkillState.Missing, SkillAction.Copy),
            Entry("c", SkillState.Touched, SkillAction.Conflict)));

        board.PlanText().ShouldBe("Plan: 2 kopieren · 1 Konflikt bleibt liegen");
        board.CanWrite.ShouldBeTrue();
    }

    [Fact]
    public void With_everything_in_sync_there_is_nothing_to_write()
    {
        var board = new SyncBoard();
        board.Replace(Report(null, Entry("a", SkillState.Same, SkillAction.None)));

        board.PlanText().ShouldBe("Nichts zu schreiben");
        board.CanWrite.ShouldBeFalse();
        board.AskWrite().ShouldBeNull();
    }

    [Fact]
    public void A_problem_of_the_report_blocks_writing()
    {
        var board = Board("Das Verzeichnis der gelegten Skills ist nicht lesbar.");

        board.CanWrite.ShouldBeFalse();
        board.AskWrite().ShouldBeNull();
        board.AskForce("brokkr").ShouldBeNull();
        board.PlanText().ShouldStartWith("Geschrieben wird nicht");
    }

    [Fact]
    public void Source_target_and_readers_stand_in_two_lines()
    {
        var board = Board();

        board.Where().ShouldBe(@"Quelle C:\Nutzer\.claude\skills  →  Ziel C:\Nutzer\.agents\skills");
        board.Readers().ShouldBe("Aus der Quelle liest: claude, opencode · Aus dem Ziel liest: codex, opencode");
    }

    // ---- Rückfragen -------------------------------------------------------------------------------

    [Fact]
    public void Before_writing_the_question_names_the_target_and_every_skill_by_action()
    {
        var ask = Board().AskWrite().ShouldNotBeNull();

        ask.PlanId.ShouldBe("plan-1");
        ask.Only.ShouldBeNull();
        ask.Force.ShouldBeNull();
        ask.Text.ShouldStartWith(@"3 Skills nach C:\Nutzer\.agents\skills schreiben?");
        ask.Text.ShouldContain("Kopieren: sign-binary\nErneuern: release\nEntfernen: geht");
        ask.Text.ShouldNotContain("brokkr");
    }

    [Fact]
    public void One_skill_is_asked_for_in_the_singular()
    {
        var board = new SyncBoard();
        board.Replace(Report(null, Entry("a", SkillState.Missing, SkillAction.Copy)));

        board.AskWrite().ShouldNotBeNull().Text.ShouldStartWith("1 Skill nach ");
    }

    [Fact]
    public void Overwriting_asks_for_exactly_that_skill_and_says_what_is_lost()
    {
        var ask = Board().AskForce("brokkr").ShouldNotBeNull();

        ask.PlanId.ShouldBe("plan-1");
        ask.Only.ShouldBe(["brokkr"]);
        ask.Force.ShouldBe(["brokkr"]);
        ask.Text.ShouldContain("geht verloren");
    }

    [Theory]
    [InlineData("fremd")]
    [InlineData("sign-binary")]
    [InlineData("gibtsnicht")]
    public void What_is_not_changed_by_hand_cannot_be_overwritten(string name)
    {
        Board().AskForce(name).ShouldBeNull();
    }
}
