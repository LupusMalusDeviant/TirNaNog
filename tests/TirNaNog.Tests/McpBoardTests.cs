using TirNaNog.App.Model;
using TirNaNog.Core;

namespace TirNaNog.Tests;

/// <summary>
/// Tests für das Modell des MCP-Teils der Ansicht „Abgleich" (Vertrag 0006, Oberfläche): was je CLI in der
/// Zeile steht, welcher Befehl sich ausführen oder kopieren lässt und was vor einem Befehl gefragt wird. Den
/// Stand bestimmt der Dienst; das Modell benennt ihn nur.
/// </summary>
public sealed class McpBoardTests
{
    private const string Url = "https://gateway.example/mcp";

    private static readonly Dictionary<string, string> Names = new()
    {
        ["claude"] = "Claude Code",
        ["codex"] = "Codex",
        ["opencode"] = "OpenCode",
        ["agy"] = "AGY",
    };

    private static McpEntry Entry(
        string id, McpState state, string[]? command = null, string? manual = null, string? problem = null, params string[] others) =>
        new(id, state, command, manual, others, problem);

    /// <summary>Ein Stand mit jedem Zustand einmal.</summary>
    private static McpBoard Board(string? variable = "GATEWAY_VAR")
    {
        var board = new McpBoard();
        board.Replace(
            new McpReport(
                new McpTarget("mcpmcp", Url, variable),
                [
                    Entry("claude", McpState.Present, others: ["zweiter", "dritter"]),
                    Entry("codex", McpState.Absent, ["codex", "mcp", "add", "mcpmcp", "--url", Url, "--bearer-token-env-var", "GATEWAY_VAR"]),
                    Entry("opencode", McpState.Unknown, manual: $"opencode mcp add --global mcpmcp --url {Url} --header 'Authorization=Bearer <TOKEN>'", problem: "Der Hub liest den Stand hier deshalb nicht."),
                    Entry("agy", McpState.Differs, ["agy", "mcp", "add", "mcpmcp", Url]),
                    Entry("generic", McpState.Unsupported),
                ]),
            Names);
        return board;
    }

    private static McpLine Line(McpBoard board, string id) => board.Lines().Single(line => line.HarnessId == id);

    [Fact]
    public void Without_a_report_the_board_is_empty()
    {
        var board = new McpBoard();

        board.Lines().ShouldBeEmpty();
        board.TargetText().ShouldBeEmpty();
        board.Summary().ShouldBeEmpty();
        board.CanCheck.ShouldBeFalse();
        board.Selection("codex").ShouldBeNull();
        board.AskApply("codex").ShouldBeNull();
        board.AskRemove("codex").ShouldBeNull();
    }

    [Fact]
    public void Without_a_target_the_board_says_how_to_set_one_and_offers_nothing()
    {
        var board = new McpBoard();
        board.Replace(new McpReport(null, [Entry("codex", McpState.Unknown, problem: "Noch kein Eintrag festgelegt: tirnanog mcp set <url>.")]), Names);

        board.TargetText().ShouldContain("tirnanog mcp set <url>");
        board.CanCheck.ShouldBeFalse();
        board.Summary().ShouldBeEmpty();
        Line(board, "codex").ApplyText.ShouldBeNull();
        Line(board, "codex").Command.ShouldBeNull();
        board.AskApply("codex").ShouldBeNull();
    }

    [Fact]
    public void The_target_stands_in_one_line_with_the_name_of_its_variable()
    {
        Board().TargetText().ShouldBe($"Eintrag mcpmcp  →  {Url}  ·  Token aus der Variable GATEWAY_VAR");
        Board(variable: null).TargetText().ShouldEndWith("ohne Token");
        Board().CanCheck.ShouldBeTrue();
    }

    [Fact]
    public void There_is_one_line_for_each_cli_that_knows_mcp_under_its_name()
    {
        var board = Board();

        board.Lines().Select(line => line.Name).ShouldBe(["Claude Code", "Codex", "OpenCode", "AGY"]);
        board.Lines().Select(line => line.State).ShouldBe(["eingetragen", "fehlt", "unbekannt", "anders eingetragen"]);
    }

    [Fact]
    public void A_cli_the_board_has_no_name_for_stands_under_its_id()
    {
        var board = new McpBoard();
        board.Replace(new McpReport(new McpTarget("mcpmcp", Url), [Entry("neu", McpState.Absent, ["neu", "mcp", "add"])]));

        board.Lines().Single().Name.ShouldBe("neu");
    }

    [Fact]
    public void The_tone_follows_the_state()
    {
        var board = Board();

        Line(board, "claude").Tone.ShouldBe(SkillTone.Done);
        Line(board, "codex").Tone.ShouldBe(SkillTone.Working);
        Line(board, "opencode").Tone.ShouldBe(SkillTone.Idle);
        Line(board, "agy").Tone.ShouldBe(SkillTone.Blocked);
    }

    [Fact]
    public void A_present_entry_with_a_problem_is_not_done()
    {
        var board = new McpBoard();
        board.Replace(new McpReport(new McpTarget("mcpmcp", Url), [Entry("codex", McpState.Present, problem: "Der Eintrag ist in Codex abgeschaltet.")]), Names);

        Line(board, "codex").Tone.ShouldBe(SkillTone.Blocked);
        Line(board, "codex").Note.ShouldContain("abgeschaltet");
    }

    [Fact]
    public void The_summary_counts_the_states_and_leaves_the_shell_out()
    {
        Board().Summary().ShouldBe("1 eingetragen · 1 anders eingetragen · 1 fehlt · 1 unbekannt");
    }

    [Fact]
    public void Other_entries_and_the_note_stand_in_words()
    {
        var board = Board();

        Line(board, "claude").Others.ShouldBe("zweiter, dritter");
        Line(board, "codex").Others.ShouldBe("–");
        Line(board, "codex").Note.ShouldBe("–");
        Line(board, "opencode").Note.ShouldBe("Der Hub liest den Stand hier deshalb nicht.");
        Line(board, "claude").Spoken.ShouldBe("Claude Code, eingetragen");
        Line(board, "opencode").Spoken.ShouldBe("OpenCode, unbekannt, Der Hub liest den Stand hier deshalb nicht.");
    }

    [Fact]
    public void What_the_hub_would_run_can_be_applied_and_what_the_user_must_run_can_only_be_copied()
    {
        var board = Board();

        Line(board, "codex").Command.ShouldBe($"codex mcp add mcpmcp --url {Url} --bearer-token-env-var GATEWAY_VAR");
        Line(board, "codex").ByHand.ShouldBeFalse();
        Line(board, "codex").ApplyText.ShouldBe("Eintragen …");
        Line(board, "agy").ApplyText.ShouldBe("Ersetzen …");
        Line(board, "opencode").ByHand.ShouldBeTrue();
        Line(board, "opencode").ApplyText.ShouldBeNull();
        Line(board, "opencode").Command.ShouldNotBeNull().ShouldContain("<TOKEN>");
        Line(board, "claude").Command.ShouldBeNull();
        Line(board, "claude").ApplyText.ShouldBeNull();
    }

    [Fact]
    public void Only_a_present_entry_can_be_removed()
    {
        Board().Lines().Where(line => line.CanRemove).Select(line => line.HarnessId).ShouldBe(["claude"]);
    }

    [Fact]
    public void The_selection_stays_while_its_line_is_there()
    {
        var board = Board();

        board.Selection("agy").ShouldBe("agy");
        board.Selection("generic").ShouldBe("claude");
        board.Selection(null).ShouldBe("claude");
    }

    [Fact]
    public void Before_applying_the_question_shows_the_exact_command_line()
    {
        var ask = Board().AskApply("codex").ShouldNotBeNull();

        ask.Title.ShouldBe("MCP-Eintrag anlegen");
        ask.Text.ShouldContain($"codex mcp add mcpmcp --url {Url} --bearer-token-env-var GATEWAY_VAR");
        ask.Text.ShouldContain("Diesen Befehl von Codex ausführen?");
        ask.Text.ShouldContain("Andere Einträge bleiben");
        (ask.HarnessId, ask.Replace, ask.Remove).ShouldBe(("codex", false, false));
    }

    [Fact]
    public void The_question_carries_what_it_shows_so_the_call_can_name_it()
    {
        // Befund 10: der Aufruf nach dem Ja nennt die gezeigte Befehlszeile oder den gezeigten Eintrag.
        var board = Board();
        var apply = board.AskApply("codex").ShouldNotBeNull();
        var remove = board.AskRemove("claude").ShouldNotBeNull();

        apply.Command.ShouldBe(["codex", "mcp", "add", "mcpmcp", "--url", Url, "--bearer-token-env-var", "GATEWAY_VAR"]);
        apply.Text.ShouldContain(McpRules.Line(apply.Command!));
        apply.Entry.ShouldBeNull();
        remove.Entry.ShouldBe(new McpTarget("mcpmcp", Url, "GATEWAY_VAR"));
        remove.Command.ShouldBeNull();
    }

    [Fact]
    public void Replacing_an_entry_that_differs_says_so_and_asks_for_it()
    {
        var ask = Board().AskApply("agy").ShouldNotBeNull();

        ask.Title.ShouldBe("MCP-Eintrag ersetzen");
        ask.Text.ShouldContain("mit einer anderen Adresse. Er wird ersetzt.");
        ask.Replace.ShouldBeTrue();
    }

    [Fact]
    public void Applying_to_a_state_nobody_can_read_says_that_an_entry_there_would_be_replaced()
    {
        var board = new McpBoard();
        board.Replace(
            new McpReport(new McpTarget("mcpmcp", Url), [Entry("opencode", McpState.Unknown, ["opencode", "mcp", "add", "--global", "mcpmcp", "--url", Url], problem: "Nicht lesbar.")]),
            Names);

        var ask = board.AskApply("opencode").ShouldNotBeNull();

        ask.Text.ShouldContain("Der Stand von OpenCode ist nicht lesbar.");
        ask.Replace.ShouldBeTrue();
    }

    [Fact]
    public void There_is_no_question_where_the_hub_runs_nothing()
    {
        var board = Board();

        board.AskApply("claude").ShouldBeNull();
        board.AskApply("opencode").ShouldBeNull();
        board.AskApply("generic").ShouldBeNull();
        board.AskApply("gibtsnicht").ShouldBeNull();
    }

    [Fact]
    public void Removing_is_asked_only_for_a_present_entry()
    {
        var board = Board();
        var ask = board.AskRemove("claude").ShouldNotBeNull();

        ask.Text.ShouldContain("Den Eintrag „mcpmcp“ aus Claude Code entfernen?");
        (ask.HarnessId, ask.Replace, ask.Remove).ShouldBe(("claude", false, true));
        board.AskRemove("codex").ShouldBeNull();
        board.AskRemove("agy").ShouldBeNull();
    }

    [Fact]
    public void A_new_report_keeps_the_names_and_clear_forgets_the_report()
    {
        var board = Board();
        board.Replace(new McpReport(new McpTarget("mcpmcp", Url), [Entry("codex", McpState.Present)]));

        board.Lines().Single().Name.ShouldBe("Codex");
        board.Clear();
        board.Lines().ShouldBeEmpty();
    }
}
