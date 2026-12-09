using TirNaNog.App.Model;
using TirNaNog.Core;

namespace TirNaNog.Tests;

/// <summary>
/// Tests für AttentionWatch: der Hinweis in Taskleiste und Fenstertitel (Vertrag 0003, E3). Ein Test prüft
/// genau ein Verhalten, und sein Name sagt, welches.
/// </summary>
public sealed class AttentionWatchTests
{
    private static readonly DateTimeOffset T0 = new(2026, 12, 9, 10, 0, 0, TimeSpan.Zero);

    private static Session Make(string id, SessionState state, bool attention) => new(
        id, $"Sitzung {id}", "claude-abo", "claude", null, @"C:\projekt", state, T0, null, StateSource.Signal, attention,
        1, null, T0, T0, null, null);

    [Fact]
    public void Nothing_waits_at_first()
    {
        new AttentionWatch().Count.ShouldBe(0);
    }

    [Fact]
    public void A_session_that_starts_waiting_is_counted_and_reported_as_new()
    {
        var watch = new AttentionWatch();

        var added = watch.Observe([Make("a", SessionState.Blocked, true), Make("b", SessionState.Working, false)]);

        added.ShouldBeTrue();
        watch.Count.ShouldBe(1);
    }

    [Fact]
    public void The_same_waiting_session_is_not_new_a_second_time()
    {
        var watch = new AttentionWatch();
        watch.Observe([Make("a", SessionState.Blocked, true)]);

        var added = watch.Observe([Make("a", SessionState.Blocked, true)]);

        added.ShouldBeFalse();
        watch.Count.ShouldBe(1);
    }

    [Fact]
    public void A_second_session_that_starts_waiting_is_new_again()
    {
        var watch = new AttentionWatch();
        watch.Observe([Make("a", SessionState.Blocked, true)]);

        var added = watch.Observe([Make("a", SessionState.Blocked, true), Make("b", SessionState.Done, true)]);

        added.ShouldBeTrue();
        watch.Count.ShouldBe(2);
    }

    [Fact]
    public void One_session_seen_while_another_starts_waiting_keeps_the_count_but_is_new()
    {
        var watch = new AttentionWatch();
        watch.Observe([Make("a", SessionState.Done, true), Make("b", SessionState.Working, false)]);

        var added = watch.Observe([Make("a", SessionState.Idle, false), Make("b", SessionState.Blocked, true)]);

        added.ShouldBeTrue();
        watch.Count.ShouldBe(1);
    }

    [Fact]
    public void A_session_the_user_has_seen_no_longer_counts()
    {
        var watch = new AttentionWatch();
        watch.Observe([Make("a", SessionState.Blocked, true)]);

        // markSeen lässt "blocked" stehen und nimmt nur den Hinweis weg (Vertrag 0002).
        var added = watch.Observe([Make("a", SessionState.Blocked, false)]);

        added.ShouldBeFalse();
        watch.Count.ShouldBe(0);
    }

    [Fact]
    public void A_session_that_waits_again_after_being_seen_is_new_again()
    {
        var watch = new AttentionWatch();
        watch.Observe([Make("a", SessionState.Done, true)]);
        watch.Observe([Make("a", SessionState.Idle, false)]);

        watch.Observe([Make("a", SessionState.Done, true)]).ShouldBeTrue();
    }

    [Fact]
    public void A_removed_session_no_longer_counts()
    {
        var watch = new AttentionWatch();
        watch.Observe([Make("a", SessionState.Done, true)]);

        watch.Observe([]).ShouldBeFalse();

        watch.Count.ShouldBe(0);
    }

    [Theory]
    [InlineData(0, "Tír na nÓg")]
    [InlineData(1, "(1) Tír na nÓg")]
    [InlineData(12, "(12) Tír na nÓg")]
    [InlineData(-1, "Tír na nÓg")]
    public void The_window_title_leads_with_the_number_of_waiting_sessions(int waiting, string expected)
    {
        AttentionWatch.WindowTitle(waiting).ShouldBe(expected);
    }
}
