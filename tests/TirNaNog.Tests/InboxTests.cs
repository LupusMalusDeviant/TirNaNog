using TirNaNog.App.Model;
using TirNaNog.Core;

namespace TirNaNog.Tests;

/// <summary>
/// Tests für die Logik der Oberfläche ohne Fenster: der Posteingang des gewählten Layouts „Leitstand" ordnet
/// nach Dringlichkeit, und Zustände heißen überall gleich.
/// </summary>
public sealed class InboxTests
{
    private static readonly DateTimeOffset T0 = new(2026, 12, 9, 10, 0, 0, TimeSpan.Zero);

    private static Session Make(
        string id, SessionState state, bool attention = false, int sinceMinutes = 0, int? endedMinutes = null, string? detail = null) =>
        new(
            id, $"Sitzung {id}", "claude-abo", "claude", null, @"C:\projekt", state, T0.AddMinutes(sinceMinutes), detail,
            StateSource.Signal, attention, 1, null, T0, T0, endedMinutes is { } m ? T0.AddMinutes(m) : null, null);

    [Theory]
    [InlineData(SessionState.Blocked, true, InboxGroup.NeedsYou)]
    [InlineData(SessionState.Blocked, false, InboxGroup.NeedsYou)]
    [InlineData(SessionState.Done, true, InboxGroup.NeedsYou)]
    [InlineData(SessionState.Starting, false, InboxGroup.Running)]
    [InlineData(SessionState.Working, false, InboxGroup.Running)]
    [InlineData(SessionState.Idle, false, InboxGroup.Resting)]
    [InlineData(SessionState.Exited, false, InboxGroup.Ended)]
    [InlineData(SessionState.Failed, false, InboxGroup.Ended)]
    public void Every_state_has_its_place_in_the_inbox(SessionState state, bool attention, InboxGroup expected)
    {
        Inbox.GroupOf(Make("a", state, attention)).ShouldBe(expected);
    }

    [Fact]
    public void A_seen_approval_still_waits_for_the_user()
    {
        // markSeen nimmt bei blocked nur den Hinweis weg; die CLI wartet weiter (Vertrag 0002).
        Inbox.GroupOf(Make("a", SessionState.Blocked, attention: false)).ShouldBe(InboxGroup.NeedsYou);
    }

    [Fact]
    public void The_groups_come_in_order_of_urgency()
    {
        var ordered = Inbox.Order(
        [
            Make("1", SessionState.Exited, endedMinutes: 1),
            Make("2", SessionState.Idle),
            Make("3", SessionState.Working),
            Make("4", SessionState.Blocked, attention: true),
        ]);

        ordered.Select(s => s.Id).ShouldBe(["4", "3", "2", "1"]);
    }

    [Fact]
    public void Who_waits_longest_stands_first()
    {
        var ordered = Inbox.Order(
        [
            Make("neu", SessionState.Blocked, attention: true, sinceMinutes: 9),
            Make("alt", SessionState.Done, attention: true, sinceMinutes: 2),
        ]);

        ordered.Select(s => s.Id).ShouldBe(["alt", "neu"]);
    }

    [Fact]
    public void Running_and_resting_sessions_keep_their_place_when_their_state_is_refreshed()
    {
        var before = Inbox.Order([Make("1", SessionState.Working, sinceMinutes: 0), Make("2", SessionState.Working, sinceMinutes: 1)]);
        var after = Inbox.Order([Make("1", SessionState.Working, sinceMinutes: 5), Make("2", SessionState.Working, sinceMinutes: 1)]);

        after.Select(s => s.Id).ShouldBe(before.Select(s => s.Id));
    }

    [Fact]
    public void The_most_recently_ended_session_stands_before_older_ones()
    {
        var ordered = Inbox.Order(
        [
            Make("alt", SessionState.Exited, endedMinutes: 1),
            Make("neu", SessionState.Failed, endedMinutes: 8),
        ]);

        ordered.Select(s => s.Id).ShouldBe(["neu", "alt"]);
    }

    [Fact]
    public void Every_group_has_a_german_title()
    {
        Enum.GetValues<InboxGroup>().Select(Inbox.Title).ShouldBe(["Braucht dich", "Läuft", "Ruht", "Beendet"]);
    }

    [Fact]
    public void Every_state_has_a_name_and_a_tone()
    {
        foreach (var state in Enum.GetValues<SessionState>())
        {
            Labels.State(state).ShouldNotBeNullOrWhiteSpace();
            Enum.IsDefined(Labels.ToneOf(state)).ShouldBeTrue();
        }

        Enum.GetValues<SessionState>().Select(Labels.State).Distinct().Count().ShouldBe(Enum.GetValues<SessionState>().Length);
        Labels.ToneOf(SessionState.Blocked).ShouldBe(Tone.Blocked);
        Labels.ToneOf(SessionState.Failed).ShouldBe(Tone.Failed);
    }

    [Fact]
    public void The_state_is_shown_with_its_reason()
    {
        Labels.StateWithDetail(Make("a", SessionState.Blocked, detail: "Freigabe")).ShouldBe("wartet auf dich: Freigabe");
        Labels.StateWithDetail(Make("a", SessionState.Idle)).ShouldBe("bereit");
    }

    [Theory]
    [InlineData(0, "gerade eben")]
    [InlineData(59, "gerade eben")]
    [InlineData(60, "1 min")]
    [InlineData(12 * 60, "12 min")]
    [InlineData(3 * 3600 + 5 * 60, "3 h 05 min")]
    [InlineData(24 * 3600, "1 Tag")]
    [InlineData(2 * 24 * 3600 + 100, "2 Tage")]
    public void Durations_read_the_way_one_says_them(int seconds, string expected)
    {
        Labels.Elapsed(TimeSpan.FromSeconds(seconds)).ShouldBe(expected);
    }

    [Fact]
    public void The_board_follows_the_notifications_of_the_service()
    {
        var board = new SessionBoard();
        board.Replace([Make("1", SessionState.Working), Make("2", SessionState.Idle)]);

        board.Apply(Make("2", SessionState.Blocked, attention: true));
        board.Apply(Make("3", SessionState.Starting));
        board.Remove("1");

        board.Count.ShouldBe(2);
        board.Ordered().Select(s => s.Id).ShouldBe(["2", "3"]);
        board.Find("2")!.State.ShouldBe(SessionState.Blocked);
        board.Find("1").ShouldBeNull();
        board.Find(null).ShouldBeNull();
    }

    [Fact]
    public void A_fresh_list_replaces_everything_known_before()
    {
        var board = new SessionBoard();
        board.Replace([Make("1", SessionState.Working)]);

        board.Replace([Make("2", SessionState.Idle)]);

        board.Ordered().Select(s => s.Id).ShouldBe(["2"]);
    }

    [Fact]
    public void The_selection_stays_while_its_session_exists_and_falls_to_the_most_urgent_otherwise()
    {
        var board = new SessionBoard();
        board.Selection(null).ShouldBeNull();
        board.Replace([Make("1", SessionState.Idle), Make("2", SessionState.Blocked, attention: true)]);

        board.Selection("1").ShouldBe("1");
        board.Selection("weg").ShouldBe("2");
        board.Selection(null).ShouldBe("2");
    }
}
