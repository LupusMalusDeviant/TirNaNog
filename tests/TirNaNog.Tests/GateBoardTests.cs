using TirNaNog.App.Model;
using TirNaNog.Core;

namespace TirNaNog.Tests;

/// <summary>
/// Tests für GateBoard gegen Vertrag 0007, Abschnitt Oberfläche: was Liste und Kontext zu einer Sperre sagen,
/// ohne Fenster. Ein Test prüft genau ein Verhalten, und sein Name sagt, welches.
/// </summary>
public sealed class GateBoardTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 11, 10, 0, 0, TimeSpan.Zero);

    private static GateBlock Block(
        string gate, GateDecision decision = GateDecision.Deny, int minutesAgo = 5, string reason = "kein Review",
        GateWay way = GateWay.GitHook, string? subject = null) =>
        new(gate, decision, reason, way, subject, Now.AddMinutes(-minutesAgo));

    private static Session Make(params GateBlock[] gates) =>
        new(
            "s1", "Vertrag schreiben", "codex-abo", "codex", null, @"C:\projekt", SessionState.Working, Now, null,
            StateSource.Signal, false, 1, null, Now, Now, null, null)
        {
            Gates = gates,
        };

    [Fact]
    public void A_session_without_blocks_has_nothing_to_show()
    {
        var session = Make();

        GateBoard.Leading(session).ShouldBeNull();
        GateBoard.RowText(session).ShouldBeNull();
        GateBoard.Spoken(session).ShouldBeNull();
        GateBoard.Views(session, Now).ShouldBeEmpty();
    }

    [Fact]
    public void The_row_names_the_gate_and_its_answer()
    {
        GateBoard.RowText(Make(Block("codex-gate"))).ShouldBe("codex-gate · abgewiesen");
    }

    [Fact]
    public void The_row_says_how_many_more_gates_block()
    {
        var session = Make(Block("verify-gate"), Block("codex-gate"), Block("policy-guard", GateDecision.Ask));

        GateBoard.RowText(session).ShouldBe("verify-gate · abgewiesen +2");
    }

    [Fact]
    public void A_deny_leads_the_row_even_when_an_ask_is_newer()
    {
        var session = Make(Block("policy-guard", GateDecision.Ask, minutesAgo: 1), Block("codex-gate", minutesAgo: 9));

        GateBoard.Leading(session)!.Gate.ShouldBe("codex-gate");
    }

    [Fact]
    public void Among_asks_the_newest_leads_the_row()
    {
        var session = Make(Block("policy-guard", GateDecision.Ask, minutesAgo: 1), Block("anderes-gate", GateDecision.Ask, minutesAgo: 9));

        GateBoard.RowText(session).ShouldBe("policy-guard · fragt nach +1");
    }

    [Fact]
    public void A_screen_reader_hears_every_gate_with_its_answer()
    {
        var session = Make(Block("codex-gate"), Block("policy-guard", GateDecision.Ask));

        GateBoard.Spoken(session).ShouldBe("gesperrt von codex-gate, abgewiesen und policy-guard, fragt nach");
    }

    [Fact]
    public void The_context_shows_headline_answer_reason_subject_way_and_age()
    {
        var block = Block("codex-gate", reason: "Für abc123 liegt kein Codex-Review vor.", subject: "git push origin main");

        GateBoard.View(block, Now).ShouldBe(new GateView(
            "codex-gate", GateTone.Deny, "codex-gate hat abgewiesen", "abgewiesen",
            "Für abc123 liegt kein Codex-Review vor.", "git push origin main", "Git-Hook · vor 5 min"));
    }

    [Fact]
    public void An_ask_has_its_own_tone_and_headline()
    {
        var view = GateBoard.View(Block("policy-guard", GateDecision.Ask, way: GateWay.CliHook), Now);

        view.Tone.ShouldBe(GateTone.Ask);
        view.Headline.ShouldBe("policy-guard fragt nach");
        view.Meta.ShouldBe("Hook der CLI · vor 5 min");
    }

    [Fact]
    public void A_block_without_reason_says_that_none_was_given()
    {
        GateBoard.View(Block("codex-gate", reason: string.Empty), Now).Reason.ShouldBe(GateBoard.NoReason);
    }

    [Theory]
    [InlineData(0, "Git-Hook · gerade eben")]
    [InlineData(1, "Git-Hook · vor 1 min")]
    [InlineData(125, "Git-Hook · vor 2 h 05 min")]
    [InlineData(1440, "Git-Hook · vor 1 Tag")]
    [InlineData(2880, "Git-Hook · vor 2 Tagen")]
    public void The_age_reads_like_every_other_duration_in_the_window(int minutesAgo, string meta)
    {
        GateBoard.View(Block("codex-gate", minutesAgo: minutesAgo), Now).Meta.ShouldBe(meta);
    }

    [Fact]
    public void A_block_from_a_clock_ahead_of_the_window_is_just_now()
    {
        GateBoard.View(Block("codex-gate", minutesAgo: -3), Now).Meta.ShouldBe("Git-Hook · gerade eben");
    }

    [Fact]
    public void The_context_lists_the_blocks_in_the_order_of_the_service()
    {
        var session = Make(Block("verify-gate"), Block("codex-gate"));

        GateBoard.Views(session, Now).Select(view => view.Gate).ShouldBe(["verify-gate", "codex-gate"]);
    }
}
