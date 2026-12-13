using System.Text.Json;
using TirNaNog.Adapters;
using TirNaNog.Core;
using TirNaNog.Dienst;
using TirNaNog.Protocol;
using TirNaNog.Tests.Support;

namespace TirNaNog.Tests;

/// <summary>
/// Tests für das, was der Dienst seit Stufe B für die Adapter tut (Vertrag 0003, B1, B2 und B5): Startdateien
/// ablegen, tirnanog in den PATH stellen, den Terminal-Strom mitlesen, Signale aufzeichnen. Ein Test prüft
/// genau ein Verhalten.
/// </summary>
public sealed class SignalWaysTests
{
    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    private static string SessionDir(HubFixture hub, Session session) => Path.Combine(hub.DataDir, "sessions", session.Id);

    private static Task<Session> StateAsync(HubFixture hub, Session session, SessionState state) =>
        hub.Notifications.WaitForSessionAsync(s => s.Id == session.Id && s.State == state);

    private static Task SignalAsync(HubClient client, HubFixture hub, Session session, string name, string? payload = null)
    {
        var token = hub.Ptys.Started.Single(p => p.Start.Environment["TIRNANOG_SESSION"] == session.Id)
            .Start.Environment["TIRNANOG_TOKEN"]!;
        JsonElement? element = null;
        if (payload is not null)
        {
            using var document = JsonDocument.Parse(payload);
            element = document.RootElement.Clone();
        }

        return client.ReportSignalAsync(new SignalReportParams(session.Id, token, name, element), Cancel);
    }

    [Fact]
    public async Task The_adapter_is_told_where_tirnanog_is_and_where_the_files_of_the_session_go()
    {
        await using var hub = new HubFixture();
        var client = await hub.ConnectAsync();

        var session = await hub.CreateAsync(client);

        var request = hub.Signals.LastRequest!;
        request.SignalProgram.ShouldBe(hub.Options.SignalProgram);
        request.SessionDir.ShouldBe(SessionDir(hub, session));
    }

    [Fact]
    public async Task Files_the_adapter_asks_for_lie_in_the_folder_of_the_session_before_the_cli_starts()
    {
        var signals = new SignalAdapter
        {
            Files = [new LaunchFile("einstellungen.json", """{"hooks":{}}"""), new LaunchFile(Path.Combine("tief", "b.txt"), "ä")],
        };
        await using var hub = new HubFixture(signals: signals);
        var client = await hub.ConnectAsync();

        var session = await hub.CreateAsync(client);

        var folder = SessionDir(hub, session);
        File.ReadAllBytes(Path.Combine(folder, "einstellungen.json")).ShouldBe("""{"hooks":{}}"""u8.ToArray());
        File.ReadAllBytes(Path.Combine(folder, "tief", "b.txt")).ShouldBe("ä"u8.ToArray());
    }

    [Theory]
    [InlineData("../draussen.txt")]
    [InlineData("tief/../../draussen.txt")]
    public async Task A_file_outside_the_folder_of_the_session_fails_the_start_and_nothing_is_written(string path)
    {
        var signals = new SignalAdapter { Files = [new LaunchFile(path, "x")] };
        await using var hub = new HubFixture(signals: signals);
        var client = await hub.ConnectAsync();

        var failure = await Should.ThrowAsync<RpcException>(() => hub.CreateAsync(client));

        failure.Code.ShouldBe(ErrorCodes.LaunchFailed);
        hub.Ptys.Started.ShouldBeEmpty();
        Directory.EnumerateFiles(hub.DataDir, "draussen.txt", SearchOption.AllDirectories).ShouldBeEmpty();
        (await client.ListSessionsAsync(includeEnded: true, Cancel)).ShouldBeEmpty();
    }

    [Fact]
    public async Task An_absolute_path_is_refused_as_well()
    {
        var target = Path.Combine(Path.GetTempPath(), "tirnanog-absolut-" + Guid.NewGuid().ToString("N") + ".txt");
        var signals = new SignalAdapter { Files = [new LaunchFile(target, "x")] };
        await using var hub = new HubFixture(signals: signals);
        var client = await hub.ConnectAsync();

        (await Should.ThrowAsync<RpcException>(() => hub.CreateAsync(client))).Code.ShouldBe(ErrorCodes.LaunchFailed);

        File.Exists(target).ShouldBeFalse();
    }

    [Fact]
    public async Task The_folder_of_tirnanog_is_first_in_the_path_of_every_session()
    {
        await using var hub = new HubFixture();
        var client = await hub.ConnectAsync();

        await hub.CreateAsync(client, "generic-shell");

        var path = hub.Ptys.Last.Start.Environment["PATH"]!;
        var folder = Path.GetDirectoryName(hub.Options.SignalProgram)!;
        path.Split(Path.PathSeparator)[0].ShouldBe(folder);
        path.Length.ShouldBeGreaterThan(folder.Length, "der bisherige PATH bleibt dahinter erhalten");
    }

    [Fact]
    public async Task A_session_id_the_adapter_chose_is_known_from_the_first_moment()
    {
        await using var hub = new HubFixture(signals: new SignalAdapter { PresetSession = "cli-9" });
        var client = await hub.ConnectAsync();

        var session = await hub.CreateAsync(client);

        session.HarnessSessionId.ShouldBe("cli-9");
        session.State.ShouldBe(SessionState.Starting);
    }

    [Fact]
    public async Task What_the_cli_says_about_itself_in_its_output_counts_as_a_signal()
    {
        await using var hub = new HubFixture(signals: new SignalAdapter { Stream = () => new MarkerSignals() });
        var client = await hub.ConnectAsync();
        var session = await hub.CreateAsync(client);

        await hub.Ptys.Last.WriteAsync("Ausgabe\n#working\n");
        var working = await StateAsync(hub, session, SessionState.Working);
        await hub.Ptys.Last.WriteAsync("#done\n");
        var done = await StateAsync(hub, session, SessionState.Done);

        working.StateSource.ShouldBe(StateSource.Signal);
        done.Attention.ShouldBeTrue();
    }

    [Fact]
    public async Task The_output_still_reaches_the_terminal_unchanged()
    {
        await using var hub = new HubFixture(signals: new SignalAdapter { Stream = () => new MarkerSignals() });
        var client = await hub.ConnectAsync();
        var session = await hub.CreateAsync(client);
        await hub.Ptys.Last.WriteAsync("vorher\n#working\nnachher");
        await StateAsync(hub, session, SessionState.Working);

        var attached = await client.AttachAsync(session.Id, 80, 24, Cancel);

        attached.ReplayBytes.ShouldBe("vorher\n#working\nnachher".Length);
    }

    [Fact]
    public async Task Once_the_stream_reported_more_than_waiting_the_output_is_no_longer_interpreted()
    {
        await using var hub = new HubFixture(signals: new SignalAdapter { Stream = () => new MarkerSignals(), Heuristic = SignalAdapter.QuietHeuristic() });
        var client = await hub.ConnectAsync();
        var session = await hub.CreateAsync(client);
        await hub.Ptys.Last.WriteAsync("#working\n");
        await StateAsync(hub, session, SessionState.Working);

        hub.Time.Advance(TimeSpan.FromMinutes(2));
        hub.Hub.Sessions.Tick();

        var later = await client.GetSessionAsync(session.Id, Cancel);
        later.State.ShouldBe(SessionState.Working);
        later.StateSource.ShouldBe(StateSource.Signal);
    }

    [Fact]
    public async Task A_stream_that_only_ever_says_waiting_does_not_leave_the_session_blocked_forever()
    {
        await using var hub = new HubFixture(signals: new SignalAdapter { Stream = () => new MarkerSignals(), Heuristic = SignalAdapter.QuietHeuristic() });
        var client = await hub.ConnectAsync();
        var session = await hub.CreateAsync(client);
        await hub.Ptys.Last.WriteAsync("#blocked\n");
        await StateAsync(hub, session, SessionState.Blocked);

        // Kein Hook hat sich gemeldet: nach der Wartezeit gilt wieder, was die Ausgabe zeigt.
        hub.Time.Advance(TimeSpan.FromSeconds(31));
        await hub.Ptys.Last.WriteAsync("es geht weiter");
        var working = await StateAsync(hub, session, SessionState.Working);

        working.StateSource.ShouldBe(StateSource.Output);
    }

    [Fact]
    public async Task Done_is_not_ended_by_a_later_idle_but_by_the_user_looking()
    {
        await using var hub = new HubFixture();
        var client = await hub.ConnectAsync();
        var session = await hub.CreateAsync(client);
        await SignalAsync(client, hub, session, "working");
        await SignalAsync(client, hub, session, "done");

        await SignalAsync(client, hub, session, "idle", """{"session":"cli-neu"}""");
        var still = await client.GetSessionAsync(session.Id, Cancel);
        var seen = await client.MarkSeenAsync(session.Id, Cancel);

        still.State.ShouldBe(SessionState.Done);
        still.Attention.ShouldBeTrue();
        still.HarnessSessionId.ShouldBe("cli-neu");
        seen.State.ShouldBe(SessionState.Idle);
    }

    [Fact]
    public async Task Signals_are_recorded_only_when_that_is_switched_on_and_only_with_what_the_hub_evaluates()
    {
        await using var hub = new HubFixture(
            signals: new SignalAdapter { Stream = () => new MarkerSignals() }, recordSignals: true);
        var client = await hub.ConnectAsync();
        var session = await hub.CreateAsync(client);

        await SignalAsync(client, hub, session, "working", """{"detail":"Bash","prompt":"geheimer Auftrag"}""");
        await hub.Ptys.Last.WriteAsync("#done\n");
        await StateAsync(hub, session, SessionState.Done);

        var lines = File.ReadAllLines(Path.Combine(SessionDir(hub, session), SessionManager.RecordFile));
        lines.Length.ShouldBe(2);
        using var first = JsonDocument.Parse(lines[0]);
        first.RootElement.GetProperty("way").GetString().ShouldBe("hook");
        first.RootElement.GetProperty("event").GetString().ShouldBe("working");
        first.RootElement.GetProperty("payload").GetProperty("detail").GetString().ShouldBe("Bash");
        first.RootElement.GetProperty("payload").GetProperty("prompt").GetString().ShouldBe(SignalRecording.TextKind);
        lines[0].ShouldNotContain("geheimer Auftrag");
        first.RootElement.GetProperty("at").GetDateTimeOffset().ShouldBe(hub.Time.GetUtcNow());
        using var second = JsonDocument.Parse(lines[1]);
        second.RootElement.GetProperty("way").GetString().ShouldBe("stream");
        second.RootElement.GetProperty("event").GetString().ShouldBe("done");
        second.RootElement.TryGetProperty("payload", out _).ShouldBeFalse();
    }

    [Fact]
    public async Task Without_the_switch_no_payload_is_written_anywhere()
    {
        await using var hub = new HubFixture();
        var client = await hub.ConnectAsync();
        var session = await hub.CreateAsync(client);

        await SignalAsync(client, hub, session, "working", """{"detail":"Bash","prompt":"geheimer Auftrag"}""");
        await SignalAsync(client, hub, session, "unbekannt", """{"prompt":"geheimer Auftrag"}""");

        File.Exists(Path.Combine(SessionDir(hub, session), SessionManager.RecordFile)).ShouldBeFalse();
        File.ReadAllText(Path.Combine(hub.DataDir, "logs", "dienst.log")).ShouldNotContain("geheimer Auftrag");
    }

    [Fact]
    public async Task A_recording_reads_back_as_test_data()
    {
        await using var hub = new HubFixture(recordSignals: true);
        var client = await hub.ConnectAsync();
        var session = await hub.CreateAsync(client);
        await SignalAsync(client, hub, session, "working", """{"detail":"Bash"}""");
        await SignalAsync(client, hub, session, "done");

        var target = Path.Combine(AppContext.BaseDirectory, "Signale", "signal");
        var copy = Path.Combine(target, session.Id + ".jsonl");
        Directory.CreateDirectory(target);
        File.Copy(Path.Combine(SessionDir(hub, session), SessionManager.RecordFile), copy);
        try
        {
            Recording.Replay(hub.Signals, Recording.Load("signal", session.Id)).ShouldBe(["working [Bash]", "done"]);
        }
        finally
        {
            File.Delete(copy);
        }
    }

    [Fact]
    public async Task Removing_an_ended_session_removes_its_folder()
    {
        var signals = new SignalAdapter { Files = [new LaunchFile("einstellungen.json", "{}")] };
        await using var hub = new HubFixture(signals: signals);
        var client = await hub.ConnectAsync();
        var session = await hub.CreateAsync(client);
        await client.StopAsync(session.Id, StopMode.Kill, Cancel);
        Directory.Exists(SessionDir(hub, session)).ShouldBeTrue();

        await client.RemoveAsync(session.Id, Cancel);

        Directory.Exists(SessionDir(hub, session)).ShouldBeFalse();
    }

    [Fact]
    public async Task The_real_adapters_get_their_files_through_the_service()
    {
        await using var hub = new HubFixture();
        var client = await hub.ConnectAsync();

        var session = await hub.CreateAsync(client, "claude-abo");

        var settings = Path.Combine(SessionDir(hub, session), ClaudeAdapter.SettingsFile);
        // Eine Sitzung über das Abo bekommt dazu die Statuszeile des Hubs (Vertrag 0005, Regel 3).
        File.ReadAllText(settings).ShouldBe(ClaudeAdapter.Settings(statusLine: true));
        var arguments = hub.Ptys.Last.Start.Arguments;
        arguments.Take(3).ShouldBe(["--settings", settings, "--session-id"]);
        session.HarnessSessionId.ShouldBe(arguments[3]);
    }
}
