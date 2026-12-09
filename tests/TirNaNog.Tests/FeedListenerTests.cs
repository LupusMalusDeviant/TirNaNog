using System.Text.Json;
using TirNaNog.Core;
using TirNaNog.Dienst;
using TirNaNog.Protocol;
using TirNaNog.Tests.Support;

namespace TirNaNog.Tests;

/// <summary>
/// Tests für den Ereignisstrom (Vertrag 0003, B1 und E2 a): ein ganzer Dienst mit dem OpenCode-Adapter, der
/// Server von OpenCode ist ein Strom aus dem Speicher. Ein Test prüft genau ein Verhalten.
/// </summary>
public sealed class FeedListenerTests
{
    /// <summary>Der Zugang des gedachten Servers: je Testlauf ein neuer Zufallswert, nichts Festes im Quelltext.</summary>
    private static readonly string Password = Guid.NewGuid().ToString("N");

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    private static FakeHost WithOpenCode() => new FakeHost().Install("opencode", "2.2.5");

    private static HubFixture Start(FakeFeedTransport feeds, string url = "http://127.0.0.1:28894")
    {
        var hub = new HubFixture(host: WithOpenCode(), feeds: feeds);
        var registration = Path.Combine(hub.Options.HomeDir, ".local", "state", "opencode", "service.json");
        Directory.CreateDirectory(Path.GetDirectoryName(registration)!);
        File.WriteAllText(registration, JsonSerializer.Serialize(new Dictionary<string, string>
        {
            ["version"] = "2.2.5",
            ["url"] = url,
            ["password"] = Password,
        }));
        return hub;
    }

    private static Task<Session> CreateAsync(HubFixture hub, HubClient client) => hub.CreateAsync(client, "opencode-abo");

    private static string Event(string type, string session, string more = "") =>
        $$"""{"id":"evt","type":"{{type}}","data":{"sessionID":"{{session}}"{{more}} } }""";

    private static Task<Session> StateAsync(HubFixture hub, Session session, SessionState state) =>
        hub.Notifications.WaitForSessionAsync(s => s.Id == session.Id && s.State == state);

    [Fact]
    public async Task The_service_connects_to_the_address_in_the_registration_file_with_the_local_password()
    {
        var feeds = new FakeFeedTransport();
        await using var hub = Start(feeds);
        var client = await hub.ConnectAsync();
        await CreateAsync(hub, client);

        var endpoint = await feeds.WaitForOpenAsync();

        endpoint.Events.Host.ShouldBe("127.0.0.1");
        endpoint.Events.Port.ShouldBe(28894);
        endpoint.Events.AbsolutePath.ShouldBe("/api/event");
        endpoint.User.ShouldBe("opencode");
        endpoint.Password.ShouldBe(Password);
    }

    [Fact]
    public async Task Without_a_session_of_that_cli_the_service_listens_to_nobody()
    {
        var feeds = new FakeFeedTransport();
        await using var hub = Start(feeds);
        var client = await hub.ConnectAsync();
        await hub.CreateAsync(client);

        await Task.Delay(200, Cancel);

        feeds.Opened.ShouldBeEmpty();
    }

    [Fact]
    public async Task An_event_for_the_session_id_the_hub_chose_changes_that_session()
    {
        var feeds = new FakeFeedTransport();
        await using var hub = Start(feeds);
        var client = await hub.ConnectAsync();
        var session = await CreateAsync(hub, client);
        session.HarnessSessionId.ShouldStartWith("ses_");
        await feeds.WaitForOpenAsync();

        await feeds.SendAsync(Event("session.execution.started", session.HarnessSessionId!));
        var working = await StateAsync(hub, session, SessionState.Working);
        await feeds.SendAsync(Event(
            "permission.asked", session.HarnessSessionId!, ""","id":"per_1","action":"shell","resources":["git push"]"""));
        var blocked = await StateAsync(hub, session, SessionState.Blocked);

        working.StateSource.ShouldBe(StateSource.Signal);
        blocked.StateDetail.ShouldBe("shell: git push");
        blocked.Attention.ShouldBeTrue();
    }

    [Fact]
    public async Task Events_of_other_sessions_change_nothing()
    {
        var feeds = new FakeFeedTransport();
        await using var hub = Start(feeds);
        var client = await hub.ConnectAsync();
        var session = await CreateAsync(hub, client);
        await feeds.WaitForOpenAsync();

        await feeds.SendAsync(Event("session.execution.succeeded", "ses_fremd1"));
        await feeds.SendAsync(Event("session.execution.started", session.HarnessSessionId!));
        await StateAsync(hub, session, SessionState.Working);

        NeverDone(hub);
    }

    [Fact]
    public async Task A_question_in_a_child_session_blocks_the_session_that_started_it()
    {
        var feeds = new FakeFeedTransport();
        await using var hub = Start(feeds);
        var client = await hub.ConnectAsync();
        var session = await CreateAsync(hub, client);
        var root = session.HarnessSessionId!;
        await feeds.WaitForOpenAsync();
        await feeds.SendAsync(Event("session.execution.started", root));
        await StateAsync(hub, session, SessionState.Working);

        await feeds.SendAsync(Event("session.created", "ses_kind1", $$""","parentID":"{{root}}" """));
        await feeds.SendAsync(Event("session.created", "ses_enkel1", ""","parentID":"ses_kind1" """));
        await feeds.SendAsync(Event("permission.asked", "ses_enkel1", ""","id":"per_2","action":"edit","resources":["a.cs"]"""));

        (await StateAsync(hub, session, SessionState.Blocked)).StateDetail.ShouldBe("edit: a.cs");
    }

    [Fact]
    public async Task A_child_session_that_finishes_does_not_finish_its_parent()
    {
        var feeds = new FakeFeedTransport();
        await using var hub = Start(feeds);
        var client = await hub.ConnectAsync();
        var session = await CreateAsync(hub, client);
        var root = session.HarnessSessionId!;
        await feeds.WaitForOpenAsync();
        await feeds.SendAsync(Event("session.execution.started", root));
        await StateAsync(hub, session, SessionState.Working);

        await feeds.SendAsync(Event("session.created", "ses_kind1", $$""","parentID":"{{root}}" """));
        await feeds.SendAsync(Event("session.execution.succeeded", "ses_kind1"));
        await feeds.SendAsync(Event("permission.asked", root, ""","id":"per_3","action":"shell" """));
        await StateAsync(hub, session, SessionState.Blocked);

        NeverDone(hub);
    }

    [Fact]
    public async Task The_stream_may_carry_comments_other_fields_and_broken_messages()
    {
        var feeds = new FakeFeedTransport();
        await using var hub = Start(feeds);
        var client = await hub.ConnectAsync();
        var session = await CreateAsync(hub, client);
        await feeds.WaitForOpenAsync();

        await feeds.SendRawAsync(": Lebenszeichen\n\nevent: message\nid: 7\ndata: kein json\n\ndata:\n\n");
        await feeds.SendRawAsync("retry: 100\r\ndata: " + Event("session.execution.started", session.HarnessSessionId!) + "\r\n\r\n");

        await StateAsync(hub, session, SessionState.Working);
    }

    [Fact]
    public async Task An_address_outside_this_machine_is_never_connected_to()
    {
        var feeds = new FakeFeedTransport();
        await using var hub = Start(feeds, url: "http://opencode.example.org:28894");
        var client = await hub.ConnectAsync();
        await CreateAsync(hub, client);

        await WaitForLogAsync(hub, "außerhalb dieses Rechners");

        feeds.Opened.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("http://127.0.0.1:28894/api/event", true)]
    [InlineData("http://localhost:28894/api/event", true)]
    [InlineData("http://[::1]:28894/api/event", true)]
    [InlineData("https://127.0.0.1:28894/api/event", false)]
    [InlineData("http://192.168.1.20:28894/api/event", false)]
    [InlineData("http://opencode.example.org/api/event", false)]
    public async Task The_real_transport_refuses_everything_but_plain_http_on_this_machine(string address, bool local)
    {
        using var transport = new HttpFeedTransport();
        var endpoint = new TirNaNog.Adapters.FeedEndpoint(new Uri(address), "opencode", Password);
        using var soon = CancellationTokenSource.CreateLinkedTokenSource(Cancel);
        await soon.CancelAsync();

        // Mit schon abgebrochenem Auftrag: eine erlaubte Adresse scheitert am Abbruch, bevor irgendetwas
        // gesendet wird; eine verbotene wird davor schon abgewiesen.
        var failure = await Should.ThrowAsync<Exception>(() => transport.OpenAsync(endpoint, soon.Token));

        (failure is IOException).ShouldBe(!local);
        failure.Message.ShouldNotContain(Password);
    }

    [Fact]
    public async Task A_stream_that_cannot_be_opened_leaves_the_session_alone_and_is_logged_without_the_password()
    {
        var feeds = new FakeFeedTransport { FailWith = "Der Ereignisstrom antwortet mit 401." };
        await using var hub = Start(feeds);
        var client = await hub.ConnectAsync();
        var session = await CreateAsync(hub, client);
        await feeds.WaitForOpenAsync();

        var log = await WaitForLogAsync(hub, "antwortet mit 401");

        (await client.GetSessionAsync(session.Id, Cancel)).State.ShouldBe(SessionState.Starting);
        log.ShouldNotContain(Password);
    }

    [Fact]
    public async Task The_password_reaches_neither_the_log_nor_the_stored_session_nor_any_notification()
    {
        var feeds = new FakeFeedTransport();
        await using var hub = Start(feeds);
        var client = await hub.ConnectAsync();
        var session = await CreateAsync(hub, client);
        await feeds.WaitForOpenAsync();
        await feeds.SendAsync(Event("session.execution.started", session.HarnessSessionId!));
        await StateAsync(hub, session, SessionState.Working);

        foreach (var file in Directory.EnumerateFiles(hub.DataDir, "*", SearchOption.AllDirectories))
        {
            // Die Anmeldedatei selbst gehört dem gedachten OpenCode, nicht dem Dienst.
            if (file.StartsWith(hub.Options.HomeDir, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            (await ReadSharedAsync(file)).ShouldNotContain(Password, Case.Sensitive, file);
        }

        hub.Notifications.All.ShouldAllBe(n => n.Params == null || !n.Params.Value.GetRawText().Contains(Password));
        hub.Ptys.Last.Start.Environment.Values.ShouldAllBe(v => v == null || !v.Contains(Password));
        hub.Ptys.Last.Start.Arguments.ShouldAllBe(a => !a.Contains(Password));
    }

    private static void NeverDone(HubFixture hub) =>
        hub.Notifications.All
            .Where(n => n.Method == Methods.SessionChanged)
            .Select(n => n.Params!.Value.Deserialize(ProtocolJson.Default.Session)!.State)
            .ShouldNotContain(SessionState.Done);

    private static async Task<string> ReadSharedAsync(string file)
    {
        await using var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var reader = new StreamReader(stream);
        return await reader.ReadToEndAsync(Cancel);
    }

    private static async Task<string> WaitForLogAsync(HubFixture hub, string text)
    {
        var file = Path.Combine(hub.DataDir, "logs", "dienst.log");
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(Cancel);
        timeout.CancelAfter(HubFixture.Limit);
        while (true)
        {
            if (File.Exists(file) && await ReadSharedAsync(file) is { } log && log.Contains(text, StringComparison.Ordinal))
            {
                return log;
            }

            await Task.Delay(15, timeout.Token);
        }
    }
}
