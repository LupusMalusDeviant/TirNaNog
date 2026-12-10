using TirNaNog.Adapters;
using TirNaNog.Core;
using TirNaNog.Tests.Support;

namespace TirNaNog.Tests;

/// <summary>Tests für OpenCodeAdapter gegen Vertrag 0003, B3. Ein Test prüft genau ein Verhalten, und sein Name sagt, welches.</summary>
public sealed class OpenCodeAdapterTests
{
    private const string SessionId = "ses_19ae0c4d8000ABCDEFGHJKMNPQ";

    private static readonly OpenCodeAdapter Adapter = new(new FakeHost());

    /// <summary>Spielt eine Aufzeichnung so ab, wie der Dienst es tut: erst liest der Ereignisstrom, dann deutet der Adapter.</summary>
    private static IReadOnlyList<string> Replay(string name)
    {
        var routed = Recording.Load("opencode", name)
            .Select(r => Adapter.Feed.Read(r.Signal.Payload!.Value.GetRawText()))
            .Select(e => new Recorded("feed", e!.Signal!));
        return Recording.Replay(Adapter, routed);
    }

    [Fact]
    public void It_reports_signals_and_can_resume()
    {
        Adapter.Capabilities.ShouldBe(new HarnessCapabilities(Signals: true, Resume: true, Usage: false, Skills: true, Mcp: true));
    }

    [Fact]
    public void A_launch_names_the_session_id_the_hub_chose_and_the_folder()
    {
        var spec = Adapter.BuildLaunch(Recording.Request("opencode"));

        spec.Program.ShouldBe("opencode");
        spec.Arguments.ShouldBe(["--session", spec.HarnessSessionId!, @"C:\projekt"]);
        spec.HarnessSessionId.ShouldBe(OpenCodeAdapter.SessionIdFor("01JE0000000000ABCDEFGHJKMN"));
        spec.Files.ShouldBeEmpty();
    }

    [Fact]
    public void The_session_id_has_the_shape_opencode_gives_its_own_and_carries_the_time_of_the_hub_session()
    {
        // 2026-12-09T10:00:00Z in Millisekunden, als Kennung des Hubs und so, wie OpenCode die Zeit ablegt.
        var at = new DateTimeOffset(2026, 12, 9, 10, 0, 0, TimeSpan.Zero);
        var hub = Ulid.Create(at.ToUnixTimeMilliseconds(), [1, 2, 3, 4, 5, 6, 7, 8, 9, 10]);

        var id = OpenCodeAdapter.SessionIdFor(hub);

        var time = ((ulong)at.ToUnixTimeMilliseconds() * 0x1000) & 0xFFFF_FFFF_FFFF;
        id.ShouldBe($"ses_{time:x12}{hub[12..]}");
        id.Length.ShouldBe(4 + 12 + 14);
        OpenCodeAdapter.IsSessionId(id).ShouldBeTrue();
    }

    [Fact]
    public void A_later_hub_session_sorts_after_an_earlier_one()
    {
        var early = OpenCodeAdapter.SessionIdFor(Ulid.Create(1_765_274_400_000, new byte[10]));
        var late = OpenCodeAdapter.SessionIdFor(Ulid.Create(1_765_274_400_001, new byte[10]));

        string.CompareOrdinal(early, late).ShouldBeLessThan(0);
    }

    [Fact]
    public void Resume_names_the_same_session_again()
    {
        var spec = Adapter.BuildResume(Recording.Ended("opencode", SessionId), Recording.Request("opencode"))!;

        spec.Arguments.ShouldBe(["--session", SessionId, @"C:\projekt"]);
        spec.HarnessSessionId.ShouldBe(SessionId);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("ses_")]
    [InlineData("--continue")]
    [InlineData("ses_mit leerzeichen")]
    [InlineData("msg_19ae0c4d8000ABCDEFGHJKMNPQ")]
    public void Resume_is_impossible_without_a_session_id_that_looks_like_one(string? id)
    {
        Adapter.BuildResume(Recording.Ended("opencode", id), Recording.Request("opencode")).ShouldBeNull();
    }

    [Fact]
    public void A_turn_with_a_permission_request_and_a_question_runs_through_the_expected_states()
    {
        Replay("zug-mit-freigabe").ShouldBe(
        [
            "working",
            "blocked [shell: git push origin main]",
            "working",
            "blocked [Welche Datenbank soll es sein?]",
            "working",
            "done",
        ]);
    }

    [Fact]
    public void A_failed_turn_names_the_error_and_an_interrupted_one_means_idle()
    {
        Replay("fehler-und-abbruch").ShouldBe(["working", "done [Kontingent erschöpft]", "working", "idle"]);
    }

    [Fact]
    public void The_feed_is_found_through_the_registration_file_of_the_background_service()
    {
        Adapter.Feed.RegistrationFile.ShouldBe(Path.Combine(".local", "state", "opencode", "service.json"));

        var endpoint = Adapter.Feed.Locate(
            """{"id":"svc","version":"2.2.5","url":"http://127.0.0.1:28894","pid":4711,"password":"nur-lokal"}""")!;

        endpoint.Events.GetLeftPart(UriPartial.Path).ShouldBe("http://127.0.0.1:28894/api/event");
        endpoint.Events.Query.ShouldBe("?types=" + string.Join(',', OpenCodeAdapter.Events));
        endpoint.User.ShouldBe("opencode");
        endpoint.Password.ShouldBe("nur-lokal");
    }

    [Fact]
    public void The_endpoint_never_shows_the_password_when_printed()
    {
        var endpoint = Adapter.Feed.Locate("""{"url":"http://127.0.0.1:28894","password":"nur-lokal"}""")!;

        endpoint.ToString().ShouldBe("http://127.0.0.1:28894");
    }

    [Theory]
    [InlineData("")]
    [InlineData("kein json")]
    [InlineData("[]")]
    [InlineData("""{"password":"x"}""")]
    [InlineData("""{"url":"nur ein wort"}""")]
    public void A_registration_file_without_an_address_gives_no_endpoint(string registration)
    {
        Adapter.Feed.Locate(registration).ShouldBeNull();
    }

    [Fact]
    public void A_child_session_is_announced_with_its_parent_and_carries_no_signal()
    {
        var created = Adapter.Feed.Read(
            """{"type":"session.created","data":{"sessionID":"ses_kind1","parentID":"ses_eltern1","projectID":"p"}}""")!;

        created.ShouldBe(new FeedEvent("ses_kind1", "ses_eltern1", null, OwnOnly: false));
    }

    [Fact]
    public void Start_and_end_of_a_turn_count_only_for_the_session_itself_but_questions_for_its_parent_too()
    {
        Adapter.Feed.Read("""{"type":"session.execution.succeeded","data":{"sessionID":"ses_kind1"}}""")!
            .OwnOnly.ShouldBeTrue();
        Adapter.Feed.Read("""{"type":"permission.asked","data":{"id":"per_1","sessionID":"ses_kind1","action":"shell"}}""")!
            .OwnOnly.ShouldBeFalse();
        Adapter.Feed.Read("""{"type":"form.created","data":{"form":{"id":"frm_1","sessionID":"ses_kind1","title":"?"}}}""")!
            .HarnessSessionId.ShouldBe("ses_kind1");
    }

    [Theory]
    [InlineData("""{"type":"server.connected","data":{}}""")]
    [InlineData("""{"type":"session.created","data":{"sessionID":"ses_wurzel1"}}""")]
    [InlineData("""{"type":"session.status","data":{"sessionID":"ses_a1","status":{"type":"busy"}}}""")]
    [InlineData("""{"type":"session.execution.started","data":{}}""")]
    [InlineData("""{"type":"session.execution.started","data":{"sessionID":"../etc"}}""")]
    [InlineData("kein json")]
    public void Messages_that_concern_no_session_are_dropped(string message)
    {
        Adapter.Feed.Read(message).ShouldBeNull();
    }

    [Fact]
    public void Opencode_sends_nothing_in_the_terminal_stream()
    {
        Adapter.CreateStreamSignals().ShouldBeNull();
    }
}
