using TirNaNog.Core;

namespace TirNaNog.Tests;

/// <summary>Tests für SessionTracker: Vorrang der Quellen, Aufmerksamkeit, Ansehen (Vertrag 0003).</summary>
public sealed class SessionTrackerTests
{
    private static readonly DateTimeOffset T0 = new(2026, 12, 9, 10, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Starts_in_starting_without_attention()
    {
        var tracker = new SessionTracker(T0);

        tracker.State.ShouldBe(SessionState.Starting);
        tracker.Source.ShouldBe(StateSource.Process);
        tracker.Attention.ShouldBeFalse();
    }

    [Fact]
    public void Allowed_change_sets_state_source_detail_and_time()
    {
        var tracker = new SessionTracker(T0);

        var result = tracker.Apply(new StateChange(SessionState.Working, "Bash"), StateSource.Signal, T0.AddSeconds(3));

        result.ShouldBe(ApplyResult.Changed);
        tracker.State.ShouldBe(SessionState.Working);
        tracker.Source.ShouldBe(StateSource.Signal);
        tracker.Detail.ShouldBe("Bash");
        tracker.StateSince.ShouldBe(T0.AddSeconds(3));
    }

    [Fact]
    public void Forbidden_change_is_rejected_and_leaves_the_state()
    {
        var tracker = new SessionTracker(T0);
        tracker.Apply(new StateChange(SessionState.Idle), StateSource.Signal, T0);

        var result = tracker.Apply(new StateChange(SessionState.Done), StateSource.Signal, T0.AddSeconds(1));

        result.ShouldBe(ApplyResult.Rejected);
        tracker.State.ShouldBe(SessionState.Idle);
    }

    [Theory]
    [InlineData(SessionState.Blocked)]
    [InlineData(SessionState.Done)]
    public void Blocked_and_done_raise_attention(SessionState state)
    {
        var tracker = new SessionTracker(T0);
        tracker.Apply(new StateChange(SessionState.Working), StateSource.Signal, T0);

        tracker.Apply(new StateChange(state), StateSource.Signal, T0.AddSeconds(1));

        tracker.Attention.ShouldBeTrue();
    }

    [Fact]
    public void Leaving_blocked_clears_attention()
    {
        var tracker = new SessionTracker(T0);
        tracker.Apply(new StateChange(SessionState.Blocked), StateSource.Signal, T0);

        tracker.Apply(new StateChange(SessionState.Working), StateSource.Signal, T0.AddSeconds(1));

        tracker.Attention.ShouldBeFalse();
    }

    [Fact]
    public void Mark_seen_turns_done_into_idle()
    {
        var tracker = new SessionTracker(T0);
        tracker.Apply(new StateChange(SessionState.Working), StateSource.Signal, T0);
        tracker.Apply(new StateChange(SessionState.Done), StateSource.Signal, T0.AddSeconds(1));

        var changed = tracker.MarkSeen(T0.AddSeconds(2));

        changed.ShouldBeTrue();
        tracker.State.ShouldBe(SessionState.Idle);
        tracker.Attention.ShouldBeFalse();
    }

    [Fact]
    public void Mark_seen_keeps_blocked_but_clears_attention()
    {
        var tracker = new SessionTracker(T0);
        tracker.Apply(new StateChange(SessionState.Blocked), StateSource.Signal, T0);

        tracker.MarkSeen(T0.AddSeconds(1)).ShouldBeTrue();

        tracker.State.ShouldBe(SessionState.Blocked);
        tracker.Attention.ShouldBeFalse();
    }

    [Fact]
    public void Mark_seen_without_attention_changes_nothing()
    {
        var tracker = new SessionTracker(T0);

        tracker.MarkSeen(T0).ShouldBeFalse();
    }

    [Fact]
    public void Lower_source_is_superseded_within_thirty_seconds()
    {
        var tracker = new SessionTracker(T0);
        tracker.Apply(new StateChange(SessionState.Working), StateSource.Signal, T0);

        var result = tracker.Apply(new StateChange(SessionState.Idle), StateSource.Output, T0.AddSeconds(29));

        result.ShouldBe(ApplyResult.Superseded);
        tracker.State.ShouldBe(SessionState.Working);
    }

    [Fact]
    public void Lower_source_takes_over_after_thirty_seconds()
    {
        var tracker = new SessionTracker(T0);
        tracker.Apply(new StateChange(SessionState.Working), StateSource.Signal, T0);

        var result = tracker.Apply(new StateChange(SessionState.Idle), StateSource.Output, T0.AddSeconds(30));

        result.ShouldBe(ApplyResult.Changed);
        tracker.Source.ShouldBe(StateSource.Output);
    }

    [Fact]
    public void Higher_source_takes_over_at_once()
    {
        var tracker = new SessionTracker(T0);
        tracker.Apply(new StateChange(SessionState.Idle), StateSource.Output, T0);

        var result = tracker.Apply(new StateChange(SessionState.Working), StateSource.Signal, T0.AddSeconds(1));

        result.ShouldBe(ApplyResult.Changed);
        tracker.Source.ShouldBe(StateSource.Signal);
    }

    [Fact]
    public void Process_always_applies_at_once()
    {
        var tracker = new SessionTracker(T0);
        tracker.Apply(new StateChange(SessionState.Working), StateSource.Signal, T0);

        var result = tracker.Apply(new StateChange(SessionState.Exited), StateSource.Process, T0.AddSeconds(1));

        result.ShouldBe(ApplyResult.Changed);
        tracker.State.ShouldBe(SessionState.Exited);
    }

    [Fact]
    public void Nothing_applies_after_a_final_state()
    {
        var tracker = new SessionTracker(T0);
        tracker.Apply(new StateChange(SessionState.Failed), StateSource.Process, T0);

        tracker.Apply(new StateChange(SessionState.Working), StateSource.Signal, T0.AddMinutes(5))
            .ShouldBe(ApplyResult.Rejected);
    }

    [Fact]
    public void Same_state_with_new_detail_is_a_refresh()
    {
        var tracker = new SessionTracker(T0);
        tracker.Apply(new StateChange(SessionState.Working, "Bash"), StateSource.Signal, T0);

        var result = tracker.Apply(new StateChange(SessionState.Working, "Edit"), StateSource.Signal, T0.AddSeconds(1));

        result.ShouldBe(ApplyResult.Refreshed);
        tracker.Detail.ShouldBe("Edit");
        tracker.StateSince.ShouldBe(T0);
    }

    [Fact]
    public void Same_state_same_detail_is_unchanged()
    {
        var tracker = new SessionTracker(T0);
        tracker.Apply(new StateChange(SessionState.Working), StateSource.Output, T0);

        tracker.Apply(new StateChange(SessionState.Working), StateSource.Output, T0.AddSeconds(1))
            .ShouldBe(ApplyResult.Unchanged);
    }

    [Fact]
    public void Harness_session_id_is_kept_once_reported()
    {
        var tracker = new SessionTracker(T0);
        tracker.Apply(new StateChange(SessionState.Idle, HarnessSessionId: "abc"), StateSource.Signal, T0);

        tracker.Apply(new StateChange(SessionState.Working), StateSource.Signal, T0.AddSeconds(1));

        tracker.HarnessSessionId.ShouldBe("abc");
    }

    [Fact]
    public void A_change_without_a_state_only_names_the_session_of_the_cli()
    {
        var tracker = new SessionTracker(T0);
        tracker.Apply(new StateChange(SessionState.Working, "Bash"), StateSource.Signal, T0);

        var result = tracker.Apply(new StateChange(null, HarnessSessionId: "abc"), StateSource.Signal, T0.AddSeconds(5));

        result.ShouldBe(ApplyResult.Refreshed);
        tracker.HarnessSessionId.ShouldBe("abc");
        tracker.State.ShouldBe(SessionState.Working);
        tracker.Detail.ShouldBe("Bash");
        tracker.StateSince.ShouldBe(T0);
    }

    [Fact]
    public void A_change_without_a_state_is_taken_from_any_source_at_any_time()
    {
        var tracker = new SessionTracker(T0);
        tracker.Apply(new StateChange(SessionState.Working), StateSource.Signal, T0);

        var result = tracker.Apply(new StateChange(null, HarnessSessionId: "abc"), StateSource.Process, T0.AddSeconds(1));

        result.ShouldBe(ApplyResult.Refreshed);
        tracker.Source.ShouldBe(StateSource.Signal);
    }

    [Fact]
    public void A_change_without_a_state_and_without_news_changes_nothing()
    {
        var tracker = new SessionTracker(T0);
        tracker.Apply(new StateChange(null, HarnessSessionId: "abc"), StateSource.Signal, T0);

        tracker.Apply(new StateChange(null, HarnessSessionId: "abc"), StateSource.Signal, T0).ShouldBe(ApplyResult.Unchanged);
        tracker.Apply(new StateChange(null), StateSource.Signal, T0).ShouldBe(ApplyResult.Unchanged);
        tracker.Apply(new StateChange(null, "nur ein Detail"), StateSource.Signal, T0).ShouldBe(ApplyResult.Unchanged);
        tracker.Detail.ShouldBeNull();
    }

    [Fact]
    public void Done_is_not_ended_by_a_signal_that_says_idle()
    {
        var tracker = new SessionTracker(T0);
        tracker.Apply(new StateChange(SessionState.Working), StateSource.Signal, T0);
        tracker.Apply(new StateChange(SessionState.Done, "fertig"), StateSource.Signal, T0.AddSeconds(1));

        var result = tracker.Apply(new StateChange(SessionState.Idle), StateSource.Signal, T0.AddSeconds(2));

        result.ShouldBe(ApplyResult.Unchanged);
        tracker.State.ShouldBe(SessionState.Done);
        tracker.Detail.ShouldBe("fertig");
        tracker.Attention.ShouldBeTrue();
        tracker.StateSince.ShouldBe(T0.AddSeconds(1));
    }

    [Fact]
    public void An_idle_after_done_still_delivers_the_session_of_the_cli()
    {
        var tracker = new SessionTracker(T0);
        tracker.Apply(new StateChange(SessionState.Working), StateSource.Signal, T0);
        tracker.Apply(new StateChange(SessionState.Done), StateSource.Signal, T0);

        tracker.Apply(new StateChange(SessionState.Idle, HarnessSessionId: "abc"), StateSource.Signal, T0)
            .ShouldBe(ApplyResult.Refreshed);

        tracker.State.ShouldBe(SessionState.Done);
        tracker.HarnessSessionId.ShouldBe("abc");
    }

    [Fact]
    public void Done_ends_when_new_work_begins()
    {
        var tracker = new SessionTracker(T0);
        tracker.Apply(new StateChange(SessionState.Working), StateSource.Signal, T0);
        tracker.Apply(new StateChange(SessionState.Done), StateSource.Signal, T0);

        tracker.Apply(new StateChange(SessionState.Working), StateSource.Signal, T0.AddSeconds(1)).ShouldBe(ApplyResult.Changed);

        tracker.Attention.ShouldBeFalse();
    }

    [Fact]
    public void The_same_state_without_a_detail_keeps_the_detail_it_had()
    {
        var tracker = new SessionTracker(T0);
        tracker.Apply(new StateChange(SessionState.Working), StateSource.Signal, T0);
        tracker.Apply(new StateChange(SessionState.Blocked, "permission: git push"), StateSource.Signal, T0);

        var result = tracker.Apply(new StateChange(SessionState.Blocked), StateSource.Signal, T0.AddSeconds(1));

        result.ShouldBe(ApplyResult.Unchanged);
        tracker.Detail.ShouldBe("permission: git push");
    }

    [Fact]
    public void A_new_state_without_a_detail_drops_the_old_detail()
    {
        var tracker = new SessionTracker(T0);
        tracker.Apply(new StateChange(SessionState.Working, "Bash"), StateSource.Signal, T0);

        tracker.Apply(new StateChange(SessionState.Blocked), StateSource.Signal, T0.AddSeconds(1));

        tracker.Detail.ShouldBeNull();
    }

    [Fact]
    public void A_call_for_attention_outlives_the_state_changes_that_follow_it()
    {
        // Nach einer Abweisung schreibt die CLI etwas: die Sitzung arbeitet kurz und ruht wieder. Der Hinweis
        // muss das überstehen, sonst ist er weg, bevor ihn jemand sieht (Vertrag 0007, Regel 6 und N4).
        var tracker = new SessionTracker(T0);
        tracker.Apply(new StateChange(SessionState.Idle), StateSource.Signal, T0);

        tracker.CallAttention().ShouldBeTrue();
        tracker.Apply(new StateChange(SessionState.Working), StateSource.Signal, T0.AddSeconds(1));
        tracker.Apply(new StateChange(SessionState.Idle), StateSource.Signal, T0.AddSeconds(2));

        tracker.State.ShouldBe(SessionState.Idle);
        tracker.Attention.ShouldBeTrue();
    }

    [Fact]
    public void Looking_at_the_session_ends_a_call_for_attention_for_good()
    {
        var tracker = new SessionTracker(T0);
        tracker.Apply(new StateChange(SessionState.Idle), StateSource.Signal, T0);
        tracker.CallAttention();

        tracker.MarkSeen(T0.AddSeconds(1)).ShouldBeTrue();
        tracker.Apply(new StateChange(SessionState.Working), StateSource.Signal, T0.AddSeconds(2));
        tracker.Apply(new StateChange(SessionState.Idle), StateSource.Signal, T0.AddSeconds(3));

        tracker.Attention.ShouldBeFalse();
    }

    [Fact]
    public void A_call_for_attention_while_the_state_already_asks_stays_after_the_state_moves_on()
    {
        var tracker = new SessionTracker(T0);
        tracker.Apply(new StateChange(SessionState.Working), StateSource.Signal, T0);
        tracker.Apply(new StateChange(SessionState.Blocked), StateSource.Signal, T0.AddSeconds(1));

        tracker.CallAttention().ShouldBeFalse();
        tracker.Apply(new StateChange(SessionState.Working), StateSource.Signal, T0.AddSeconds(2));

        tracker.Attention.ShouldBeTrue();
    }
}
