using System.Text;
using TirNaNog.Adapters;
using TirNaNog.Core;
using TirNaNog.Tests.Support;

namespace TirNaNog.Tests;

/// <summary>Tests für CodexAdapter gegen Vertrag 0003, B3. Ein Test prüft genau ein Verhalten, und sein Name sagt, welches.</summary>
public sealed class CodexAdapterTests
{
    private const string SessionId = "0199a1b2-c3d4-7e5f-8a6b-7c8d9e0f1a2b";

    private static readonly CodexAdapter Adapter = new(new FakeHost());

    [Fact]
    public void It_reports_signals_and_can_resume()
    {
        Adapter.Capabilities.ShouldBe(new HarnessCapabilities(Signals: true, Resume: true, Usage: true, Skills: true, Mcp: true));
    }

    [Fact]
    public void Before_a_submit_it_asks_for_the_end_key_so_that_the_enter_is_not_read_as_part_of_a_paste()
    {
        Adapter.BeforeSubmit.ShouldBe("\u001b[F");
    }

    [Fact]
    public void A_launch_runs_without_the_shared_daemon_and_brings_one_hook_per_event()
    {
        var spec = Adapter.BuildLaunch(Recording.Request("codex"));

        spec.Program.ShouldBe("codex");
        spec.Arguments[0].ShouldBe("--no-daemon");
        foreach (var name in CodexAdapter.Events)
        {
            var at = spec.Arguments.ToList().IndexOf(
                $"hooks.{name}=[{{hooks=[{{type='command',command='tirnanog signal --event {name}',timeout=10}}]}}]");
            at.ShouldBeGreaterThan(0, name);
            spec.Arguments[at - 1].ShouldBe("-c");
        }

        spec.Files.ShouldBeEmpty();
        spec.HarnessSessionId.ShouldBeNull();
    }

    [Fact]
    public void A_launch_turns_on_the_terminal_notifications_and_leaves_notify_alone()
    {
        var arguments = Adapter.BuildLaunch(Recording.Request("codex")).Arguments;

        arguments.ShouldContain("tui.notifications=true");
        arguments.ShouldContain("tui.notification_method='osc9'");
        arguments.ShouldContain("tui.notification_condition='always'");
        arguments.ShouldNotContain(a => a.StartsWith("notify", StringComparison.Ordinal));
        arguments.ShouldNotContain("--dangerously-bypass-hook-trust");
    }

    [Fact]
    public void No_switch_needs_double_quotes_so_every_shell_passes_it_unchanged()
    {
        CodexAdapter.Switches().ShouldAllBe(a => !a.Contains('"'));
    }

    [Fact]
    public void Resume_puts_the_subcommand_first_and_repeats_the_switches()
    {
        var spec = Adapter.BuildResume(Recording.Ended("codex", SessionId), Recording.Request("codex"))!;

        spec.Arguments.Take(2).ShouldBe(["resume", SessionId]);
        spec.Arguments.Skip(2).ShouldBe(CodexAdapter.Switches());
        spec.HarnessSessionId.ShouldBe(SessionId);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("--last")]
    [InlineData("mein-name")]
    public void Resume_is_impossible_without_a_session_id_that_looks_like_one(string? id)
    {
        Adapter.BuildResume(Recording.Ended("codex", id), Recording.Request("codex")).ShouldBeNull();
    }

    [Fact]
    public void A_turn_with_an_approval_runs_through_the_expected_states()
    {
        var tracker = new SessionTracker(DateTimeOffset.UnixEpoch);

        var states = Recording.Replay(Adapter, Recording.Load("codex", "zug-mit-freigabe"), tracker);

        states.ShouldBe(
        [
            "idle",
            "working",
            "working [Bash]",
            "blocked [Bash]",
            "blocked [Approval requested: git push origin main]",
            "working [Bash]",
            "done",
        ]);
        tracker.HarnessSessionId.ShouldBe(SessionId);
    }

    [Fact]
    public void Plan_prompts_and_questions_block_through_the_terminal_and_an_interrupt_means_idle()
    {
        var states = Recording.Replay(Adapter, Recording.Load("codex", "rueckfrage-und-abbruch"));

        states.ShouldBe(
        [
            "idle",
            "working",
            "blocked [Plan mode prompt: Implement this plan?]",
            "working",
            "blocked [Question: Welche Datenbank soll es sein?]",
            "working [apply_patch]",
            "idle",
        ]);
    }

    [Theory]
    [InlineData("Approval requested: rm -rf build")]
    [InlineData("Codex wants to edit src/app.rs")]
    [InlineData("Plan mode prompt: Implement this plan?")]
    [InlineData("Question: Wirklich?")]
    public void The_four_waiting_notifications_mean_blocked(string text)
    {
        var change = Adapter.Interpret(new Signal("osc9", System.Text.Json.JsonSerializer.SerializeToElement(
            new Dictionary<string, string> { ["text"] = text })))!;

        change.State.ShouldBe(SessionState.Blocked);
        change.Detail.ShouldBe(text);
    }

    [Theory]
    [InlineData("Der Stand ist auf main.")]
    [InlineData("4;1;50")]
    [InlineData("")]
    public void Any_other_notification_changes_nothing(string text)
    {
        Adapter.Interpret(new Signal("osc9", System.Text.Json.JsonSerializer.SerializeToElement(
            new Dictionary<string, string> { ["text"] = text }))).ShouldBeNull();
    }

    [Fact]
    public void The_stream_reader_turns_osc_9_into_signals_and_ignores_everything_else()
    {
        var reader = Adapter.CreateStreamSignals();

        var signals = reader.Read(Encoding.UTF8.GetBytes(
            "Text\u001b]0;Fenstertitel\u0007mehr\u001b]9;Approval requested: git push\u0007Rest\u001b[31m"));

        signals.Count.ShouldBe(1);
        signals[0].Event.ShouldBe("osc9");
        signals[0].Payload!.Value.GetProperty("text").GetString().ShouldBe("Approval requested: git push");
    }

    [Fact]
    public void Each_session_reads_its_own_stream()
    {
        var one = Adapter.CreateStreamSignals();
        var other = Adapter.CreateStreamSignals();

        one.Read("\u001b]9;Question: halb"u8).ShouldBeEmpty();

        other.Read(" fertig\u0007"u8).ShouldBeEmpty();
        one.Read(" fertig\u0007"u8).Count.ShouldBe(1);
    }

    [Fact]
    public void Codex_has_no_event_feed()
    {
        Adapter.Feed.ShouldBeNull();
    }
}
