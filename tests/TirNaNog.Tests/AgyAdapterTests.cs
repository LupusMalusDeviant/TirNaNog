using System.Text;
using System.Text.Json;
using TirNaNog.Adapters;
using TirNaNog.Core;
using TirNaNog.Tests.Support;

namespace TirNaNog.Tests;

/// <summary>Tests für AgyAdapter gegen Vertrag 0003, B3. Ein Test prüft genau ein Verhalten, und sein Name sagt, welches.</summary>
public sealed class AgyAdapterTests
{
    private const string Conversation = "b7e1c2d3-4f5a-4b6c-8d7e-9f0a1b2c3d4e";

    private static readonly AgyAdapter Adapter = new(new FakeHost());

    private static string SettingsPath => Path.Combine(Recording.Request("agy").SessionDir, "agy-settings.json");

    private static string Osc(string body) => $"\u001b]7501;{body}\u001b\\";

    private static string Base64(string text) => Convert.ToBase64String(Encoding.UTF8.GetBytes(text));

    [Fact]
    public void It_reports_signals_and_can_resume()
    {
        Adapter.Capabilities.ShouldBe(new HarnessCapabilities(Signals: true, Resume: true, Usage: true, Skills: true, Mcp: true));
    }

    [Fact]
    public void A_launch_passes_a_settings_file_of_its_own_and_switches_the_status_reports_on()
    {
        var spec = Adapter.BuildLaunch(Recording.Request("agy"));

        spec.Program.ShouldBe("agy");
        spec.Arguments.ShouldBe(["--settings", SettingsPath]);
        spec.Environment["AGY_CLI_OSC7501"].ShouldBe("on");
        spec.Environment["TIRNANOG_SESSION"].ShouldBe("01JE0000000000ABCDEFGHJKMN");
        spec.Files.Select(f => f.RelativePath).ShouldBe(["agy-settings.json"]);
        spec.HarnessSessionId.ShouldBeNull();
    }

    [Fact]
    public void The_settings_file_holds_nothing_but_the_title_command()
    {
        using var settings = JsonDocument.Parse(AgyAdapter.Settings());

        settings.RootElement.EnumerateObject().Select(p => p.Name).ShouldBe(["title"]);
        var title = settings.RootElement.GetProperty("title");
        title.GetProperty("type").GetString().ShouldBe("command");
        title.GetProperty("command").GetString().ShouldBe("tirnanog signal --event title");
    }

    [Fact]
    public void Resume_names_the_conversation_and_passes_the_settings_again()
    {
        var spec = Adapter.BuildResume(Recording.Ended("agy", Conversation), Recording.Request("agy"))!;

        spec.Arguments.ShouldBe(["--settings", SettingsPath, "--conversation", Conversation]);
        spec.HarnessSessionId.ShouldBe(Conversation);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("--print")]
    [InlineData("zwei worte")]
    public void Resume_is_impossible_without_a_conversation_id_that_looks_like_one(string? id)
    {
        Adapter.BuildResume(Recording.Ended("agy", id), Recording.Request("agy")).ShouldBeNull();
    }

    [Fact]
    public void A_turn_with_a_permission_request_runs_through_the_expected_states()
    {
        var tracker = new SessionTracker(DateTimeOffset.UnixEpoch);

        var states = Recording.Replay(Adapter, Recording.Load("agy", "zug-mit-freigabe"), tracker);

        // Das letzte "idle" beendet "done" nicht (Regel 8), und der Titel-Befehl löscht kein Detail.
        states.ShouldBe(
        [
            "idle",
            "working [Lese README.md]",
            "blocked [permission: git push origin main]",
            "working",
            "done",
        ]);
        tracker.HarnessSessionId.ShouldBe(Conversation);
        tracker.Attention.ShouldBeTrue();
    }

    [Fact]
    public void Questions_block_with_their_kind_and_an_error_ends_the_turn_with_its_message()
    {
        var states = Recording.Replay(Adapter, Recording.Load("agy", "rueckfrage-und-fehler"));

        states.ShouldBe(
        [
            "working",
            "blocked [question: Welche Datenbank soll es sein?]",
            "working",
            "done [Kontingent erschöpft]",
            "blocked [auth]",
        ]);
    }

    [Fact]
    public void The_title_command_alone_blocks_while_a_confirmation_is_pending()
    {
        using var payload = JsonDocument.Parse($$"""{"tool_confirmation_pending":true,"conversation_id":"{{Conversation}}"}""");

        var change = Adapter.Interpret(new Signal("title", payload.RootElement.Clone()))!;

        change.ShouldBe(new StateChange(SessionState.Blocked, null, Conversation));
    }

    [Fact]
    public void The_title_command_otherwise_only_names_the_conversation()
    {
        using var payload = JsonDocument.Parse($$"""{"agent_state":"working","session_id":"{{Conversation}}"}""");

        Adapter.Interpret(new Signal("title", payload.RootElement.Clone()))!
            .ShouldBe(new StateChange(null, null, Conversation));
    }

    [Theory]
    [InlineData("""{"agent_state":"idle","conversation_id":""}""")]
    [InlineData("""{"agent_state":"idle","conversation_id":"--print"}""")]
    [InlineData("{}")]
    public void A_title_report_without_a_usable_conversation_changes_nothing(string payload)
    {
        using var document = JsonDocument.Parse(payload);

        Adapter.Interpret(new Signal("title", document.RootElement.Clone())).ShouldBeNull();
    }

    [Fact]
    public void The_stream_reader_reads_state_kind_and_the_base64_message()
    {
        var reader = Adapter.CreateStreamSignals();

        var signals = reader.Read(Encoding.UTF8.GetBytes(
            "Ausgabe" + Osc($"state=blocked:kind=permission:msg={Base64("git push origin main")}") + "weiter"));

        signals.Count.ShouldBe(1);
        signals[0].Event.ShouldBe("osc7501");
        var payload = signals[0].Payload!.Value;
        payload.GetProperty("state").GetString().ShouldBe("blocked");
        payload.GetProperty("kind").GetString().ShouldBe("permission");
        payload.GetProperty("msg").GetString().ShouldBe("git push origin main");
    }

    [Fact]
    public void What_the_stream_reader_reads_is_what_the_adapter_understands()
    {
        var reader = Adapter.CreateStreamSignals();
        var output = Osc("state=working") + Osc($"state=error:msg={Base64("Kontingent erschöpft")}");

        var changes = reader.Read(Encoding.UTF8.GetBytes(output)).Select(Adapter.Interpret).ToList();

        changes.ShouldBe(
        [
            new StateChange(SessionState.Working),
            new StateChange(SessionState.Done, "Kontingent erschöpft"),
        ]);
    }

    [Fact]
    public void The_program_asking_whether_the_terminal_understands_is_no_report()
    {
        Adapter.CreateStreamSignals().Read(Encoding.UTF8.GetBytes(Osc("?"))).ShouldBeEmpty();
    }

    [Fact]
    public void A_message_that_is_no_base64_is_kept_as_it_is()
    {
        var signals = Adapter.CreateStreamSignals().Read(Encoding.UTF8.GetBytes(Osc("state=working:msg=nur text!")));

        signals[0].Payload!.Value.GetProperty("msg").GetString().ShouldBe("nur text!");
    }

    [Fact]
    public void An_unknown_state_changes_nothing()
    {
        var signals = Adapter.CreateStreamSignals().Read(Encoding.UTF8.GetBytes(Osc("state=sleeping")));

        Adapter.Interpret(signals[0]).ShouldBeNull();
    }

    [Fact]
    public void Agy_has_no_event_feed()
    {
        Adapter.Feed.ShouldBeNull();
    }
}
