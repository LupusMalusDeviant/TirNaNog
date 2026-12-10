using System.Text.Json;
using TirNaNog.Adapters;
using TirNaNog.Core;
using TirNaNog.Tests.Support;

namespace TirNaNog.Tests;

/// <summary>Tests für ClaudeAdapter gegen Vertrag 0003, B3. Ein Test prüft genau ein Verhalten, und sein Name sagt, welches.</summary>
public sealed class ClaudeAdapterTests
{
    private static readonly ClaudeAdapter Adapter = new(new FakeHost());

    private static string SettingsPath => Path.Combine(Recording.Request().SessionDir, "claude-settings.json");

    private static Signal Hook(string name, string payload)
    {
        using var document = JsonDocument.Parse(payload);
        return new Signal(name, document.RootElement.Clone());
    }

    [Fact]
    public void It_reports_signals_and_can_resume()
    {
        Adapter.Capabilities.ShouldBe(new HarnessCapabilities(Signals: true, Resume: true, Usage: true, Skills: true, Mcp: true));
    }

    [Fact]
    public void A_launch_passes_a_settings_file_of_its_own_and_a_session_id_it_chose()
    {
        var spec = Adapter.BuildLaunch(Recording.Request());

        spec.Program.ShouldBe("claude");
        spec.Arguments.Count.ShouldBe(4);
        spec.Arguments[0].ShouldBe("--settings");
        spec.Arguments[1].ShouldBe(SettingsPath);
        spec.Arguments[2].ShouldBe("--session-id");
        Guid.TryParseExact(spec.Arguments[3], "D", out _).ShouldBeTrue();
        spec.HarnessSessionId.ShouldBe(spec.Arguments[3]);
        spec.Files.Select(f => f.RelativePath).ShouldBe(["claude-settings.json"]);
    }

    [Fact]
    public void Two_launches_get_two_session_ids()
    {
        Adapter.BuildLaunch(Recording.Request()).HarnessSessionId
            .ShouldNotBe(Adapter.BuildLaunch(Recording.Request()).HarnessSessionId);
    }

    [Fact]
    public void The_settings_file_holds_nothing_but_hooks_that_call_tirnanog_signal_without_a_path()
    {
        using var settings = JsonDocument.Parse(ClaudeAdapter.Settings());

        settings.RootElement.EnumerateObject().Select(p => p.Name).ShouldBe(["hooks"]);
        var hooks = settings.RootElement.GetProperty("hooks");
        hooks.EnumerateObject().Select(p => p.Name).ShouldBe(ClaudeAdapter.Events);
        foreach (var entry in hooks.EnumerateObject())
        {
            var hook = entry.Value[0].GetProperty("hooks")[0];
            hook.GetProperty("type").GetString().ShouldBe("command");
            hook.GetProperty("command").GetString().ShouldBe($"tirnanog signal --event {entry.Name}");
            hook.GetProperty("timeout").GetInt32().ShouldBe(10);
        }
    }

    [Fact]
    public void Resume_passes_the_settings_again_and_the_session_id_of_the_ended_session()
    {
        const string id = "3f6c2a9e-5b1d-4c7a-9e2f-0a1b2c3d4e5f";

        var spec = Adapter.BuildResume(Recording.Ended("claude", id), Recording.Request())!;

        spec.Arguments.ShouldBe(["--settings", SettingsPath, "--resume", id]);
        spec.HarnessSessionId.ShouldBe(id);
        spec.Files.Count.ShouldBe(1);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("--dangerously-skip-permissions")]
    [InlineData("cli-1")]
    public void Resume_is_impossible_without_a_session_id_that_looks_like_one(string? id)
    {
        Adapter.BuildResume(Recording.Ended("claude", id), Recording.Request()).ShouldBeNull();
    }

    [Fact]
    public void A_turn_with_a_permission_request_runs_through_the_expected_states()
    {
        var tracker = new SessionTracker(DateTimeOffset.UnixEpoch);

        var states = Recording.Replay(Adapter, Recording.Load("claude", "zug-mit-freigabe"), tracker);

        states.ShouldBe(
        [
            "idle",
            "working",
            "working [Read]",
            "working [Bash]",
            "blocked [Bash]",
            "blocked [Claude needs your permission to use Bash]",
            "working [Bash]",
            "done",
        ]);
        tracker.HarnessSessionId.ShouldBe("3f6c2a9e-5b1d-4c7a-9e2f-0a1b2c3d4e5f");
        tracker.Attention.ShouldBeTrue();
    }

    [Fact]
    public void An_interrupted_turn_is_done_by_the_idle_notification_and_a_failed_one_names_the_error()
    {
        var states = Recording.Replay(Adapter, Recording.Load("claude", "abbruch-und-fehler"));

        states.ShouldBe(["idle", "working", "working [Grep]", "done", "working", "done [rate_limit]"]);
    }

    [Fact]
    public void The_idle_notification_does_not_bring_back_a_done_the_user_has_already_seen()
    {
        var tracker = new SessionTracker(DateTimeOffset.UnixEpoch);
        var now = DateTimeOffset.UnixEpoch;
        tracker.Apply(Adapter.Interpret(new Signal("UserPromptSubmit", null))!, StateSource.Signal, now);
        tracker.Apply(Adapter.Interpret(new Signal("Stop", null))!, StateSource.Signal, now);
        tracker.MarkSeen(now);

        var result = tracker.Apply(
            Adapter.Interpret(Hook("Notification", """{"notification_type":"idle_prompt"}"""))!, StateSource.Signal, now);

        result.ShouldBe(ApplyResult.Rejected);
        tracker.State.ShouldBe(SessionState.Idle);
        tracker.Attention.ShouldBeFalse();
    }

    [Theory]
    [InlineData("permission_prompt")]
    [InlineData("elicitation_dialog")]
    [InlineData("agent_needs_input")]
    public void Notifications_that_wait_for_the_user_mean_blocked(string type)
    {
        var change = Adapter.Interpret(Hook("Notification", $$"""{"notification_type":"{{type}}","message":"Bitte"}"""))!;

        change.State.ShouldBe(SessionState.Blocked);
        change.Detail.ShouldBe("Bitte");
    }

    [Theory]
    [InlineData("SubagentStop", "{}")]
    [InlineData("SessionEnd", """{"reason":"other"}""")]
    [InlineData("PreCompact", "{}")]
    [InlineData("Notification", """{"notification_type":"auth_success"}""")]
    [InlineData("Notification", "{}")]
    [InlineData("osc9", """{"text":"Approval requested: x"}""")]
    public void Everything_else_changes_nothing(string name, string payload)
    {
        Adapter.Interpret(Hook(name, payload)).ShouldBeNull();
    }

    [Fact]
    public void A_session_id_that_is_no_uuid_is_not_taken_over()
    {
        var change = Adapter.Interpret(Hook("SessionStart", """{"session_id":"--print"}"""))!;

        change.State.ShouldBe(SessionState.Idle);
        change.HarnessSessionId.ShouldBeNull();
    }

    [Fact]
    public void The_detail_is_one_line_of_at_most_120_characters()
    {
        var message = "Erste Zeile\nzweite\tZeile " + new string('x', 300);

        var change = Adapter.Interpret(Hook(
            "Notification", JsonSerializer.Serialize(new Dictionary<string, string>
            {
                ["notification_type"] = "permission_prompt",
                ["message"] = message,
            })))!;

        change.Detail!.Length.ShouldBe(120);
        change.Detail.ShouldStartWith("Erste Zeile zweite Zeile xxx");
        change.Detail.ShouldEndWith("…");
    }

    [Fact]
    public void Signals_without_a_payload_still_mean_their_state()
    {
        Adapter.Interpret(new Signal("PermissionRequest", null))!.ShouldBe(new StateChange(SessionState.Blocked));
        Adapter.Interpret(new Signal("SessionStart", null))!.ShouldBe(new StateChange(SessionState.Idle));
    }

    [Fact]
    public void Claude_sends_nothing_in_the_terminal_stream_and_has_no_event_feed()
    {
        Adapter.CreateStreamSignals().ShouldBeNull();
        Adapter.Feed.ShouldBeNull();
    }
}
