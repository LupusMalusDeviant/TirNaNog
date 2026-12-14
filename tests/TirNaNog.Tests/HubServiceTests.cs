using System.Text;
using System.Text.Json;
using TirNaNog.Core;
using TirNaNog.Dienst;
using TirNaNog.Protocol;
using TirNaNog.Tests.Support;

namespace TirNaNog.Tests;

/// <summary>
/// Tests für den Dienst gegen Vertrag 0002: über die echte Pipe, mit dem echten Client, ohne Oberfläche.
/// Pseudo-Terminals und Rechner sind Attrappen, damit die Tests auf jedem System laufen.
/// </summary>
public sealed class HubServiceTests
{
    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    private static async Task<RpcException> FailsAsync(Func<Task> call) => await Should.ThrowAsync<RpcException>(call);

    private static JsonElement Json(string text)
    {
        using var document = JsonDocument.Parse(text);
        return document.RootElement.Clone();
    }

    /// <summary>Meldet ein Signal so, wie es tirnanog signal aus der Sitzung heraus täte.</summary>
    private static Task SignalAsync(HubClient client, HubFixture hub, Session session, string name, string? payload = null)
    {
        var token = hub.Ptys.Started.Single(p => p.Start.Environment["TIRNANOG_SESSION"] == session.Id)
            .Start.Environment["TIRNANOG_TOKEN"]!;
        return client.ReportSignalAsync(
            new SignalReportParams(session.Id, token, name, payload is null ? null : Json(payload)), Cancel);
    }

    [Fact]
    public async Task Hello_reports_version_and_protocol()
    {
        await using var hub = new HubFixture();

        var client = await hub.ConnectAsync();

        client.Hub.Version.ShouldBe("0.1.0-test");
        client.Hub.Protocol.ShouldBe(ProtocolVersion.Current);
        client.Hub.Pid.ShouldBe(Environment.ProcessId);
    }

    [Fact]
    public async Task Wrong_protocol_is_refused_with_both_versions_and_the_connection_closes()
    {
        await using var hub = new HubFixture();
        await using var pipe = new System.IO.Pipes.NamedPipeClientStream(
            ".", hub.Options.PipeName, System.IO.Pipes.PipeDirection.InOut, System.IO.Pipes.PipeOptions.Asynchronous);
        await pipe.ConnectAsync(HubFixture.Limit, Cancel);
        await using var connection = new RpcConnection(pipe);
        var reading = connection.RunAsync(Cancel);

        var failure = await FailsAsync(() => connection.CallAsync(
            Methods.HubHello, new HelloParams("alt", 99), ProtocolJson.Default.HelloParams,
            ProtocolJson.Default.HelloResult, Cancel));

        failure.Code.ShouldBe(ErrorCodes.ProtocolMismatch);
        var data = failure.Data!.Value.Deserialize(ProtocolJson.Default.MismatchData)!;
        data.ShouldBe(new MismatchData(Client: 99, Server: ProtocolVersion.Current));
        await reading.WaitAsync(HubFixture.Limit, Cancel);
    }

    [Fact]
    public async Task Any_call_before_hello_is_an_invalid_request()
    {
        await using var hub = new HubFixture();
        await using var pipe = new System.IO.Pipes.NamedPipeClientStream(
            ".", hub.Options.PipeName, System.IO.Pipes.PipeDirection.InOut, System.IO.Pipes.PipeOptions.Asynchronous);
        await pipe.ConnectAsync(HubFixture.Limit, Cancel);
        await using var connection = new RpcConnection(pipe);
        _ = connection.RunAsync(Cancel);

        var failure = await FailsAsync(() => connection.CallAsync(Methods.SessionList, null, Cancel));

        failure.Code.ShouldBe(ErrorCodes.InvalidRequest);
    }

    [Fact]
    public async Task Unknown_method_is_method_not_found()
    {
        await using var hub = new HubFixture();
        var client = await hub.ConnectAsync();

        var failure = await FailsAsync(() => client.CallAsync("gibt.es.nicht", null, Cancel));

        failure.Code.ShouldBe(ErrorCodes.MethodNotFound);
    }

    [Fact]
    public async Task Missing_parameters_are_invalid_params()
    {
        await using var hub = new HubFixture();
        var client = await hub.ConnectAsync();

        var failure = await FailsAsync(() => client.CallAsync(Methods.SessionGet, null, Cancel));

        failure.Code.ShouldBe(ErrorCodes.InvalidParams);
    }

    [Fact]
    public async Task Harnesses_show_what_is_installed_with_version_and_path()
    {
        await using var hub = new HubFixture();
        var client = await hub.ConnectAsync();

        var harnesses = await client.ListHarnessesAsync(Cancel);

        var claude = harnesses.Single(h => h.Id == "claude");
        claude.Installed.ShouldBeTrue();
        claude.Version.ShouldBe("2.1.340");
        claude.Path.ShouldBe(@"C:\fake\claude.exe");
        harnesses.Single(h => h.Id == "codex").Installed.ShouldBeFalse();
        harnesses.Select(h => h.Id).ShouldBe(["claude", "codex", "opencode", "agy", "generic", "signal"]);
    }

    [Fact]
    public async Task Profiles_are_one_per_harness_and_say_why_they_cannot_start()
    {
        await using var hub = new HubFixture();
        var client = await hub.ConnectAsync();

        var profiles = await client.ListProfilesAsync(Cancel);

        var claude = profiles.Single(p => p.Id == "claude-abo");
        claude.Billing.ShouldBe(Billing.Subscription);
        claude.Startable.ShouldBeTrue();
        var codex = profiles.Single(p => p.Id == "codex-abo");
        codex.Startable.ShouldBeFalse();
        codex.Reason.ShouldNotBeNullOrWhiteSpace();
        profiles.Single(p => p.Id == "generic-shell").Billing.ShouldBe(Billing.Local);
    }

    [Fact]
    public async Task Create_with_unknown_profile_is_refused()
    {
        await using var hub = new HubFixture();
        var client = await hub.ConnectAsync();

        var failure = await FailsAsync(() => hub.CreateAsync(client, "gibt-es-nicht"));

        failure.Code.ShouldBe(ErrorCodes.ProfileNotStartable);
    }

    [Fact]
    public async Task Create_with_a_profile_that_is_not_installed_is_refused_with_the_reason()
    {
        await using var hub = new HubFixture();
        var client = await hub.ConnectAsync();

        var failure = await FailsAsync(() => hub.CreateAsync(client, "codex-abo"));

        failure.Code.ShouldBe(ErrorCodes.ProfileNotStartable);
        failure.Data!.Value.Deserialize(ProtocolJson.Default.ReasonData)!.Reason.ShouldContain("Codex");
    }

    [Fact]
    public async Task Create_in_a_missing_folder_is_refused()
    {
        await using var hub = new HubFixture();
        var client = await hub.ConnectAsync();
        var missing = Path.Combine(hub.DataDir, "gibt-es-nicht");

        var failure = await FailsAsync(() => client.CreateSessionAsync(
            new SessionCreateParams("signal-abo", missing, 80, 24), Cancel));

        failure.Code.ShouldBe(ErrorCodes.FolderMissing);
        hub.Ptys.Started.ShouldBeEmpty();
    }

    [Fact]
    public async Task Create_reports_a_failed_start_with_the_detail()
    {
        await using var hub = new HubFixture();
        var client = await hub.ConnectAsync();
        hub.Ptys.FailWith = "CreateProcess: Zugriff verweigert";

        var failure = await FailsAsync(() => hub.CreateAsync(client));

        failure.Code.ShouldBe(ErrorCodes.LaunchFailed);
        failure.Data!.Value.Deserialize(ProtocolJson.Default.DetailData)!.Detail.ShouldBe("CreateProcess: Zugriff verweigert");
    }

    [Theory]
    [InlineData(0, 24)]
    [InlineData(80, 0)]
    [InlineData(1001, 24)]
    public async Task Create_with_an_impossible_size_is_invalid_params(int cols, int rows)
    {
        await using var hub = new HubFixture();
        var client = await hub.ConnectAsync();

        var failure = await FailsAsync(() => client.CreateSessionAsync(
            new SessionCreateParams("signal-abo", hub.DataDir, cols, rows), Cancel));

        failure.Code.ShouldBe(ErrorCodes.InvalidParams);
    }

    [Fact]
    public async Task Create_starts_the_cli_at_once_and_returns_the_session_as_starting()
    {
        await using var hub = new HubFixture();
        var client = await hub.ConnectAsync();

        // Seit Vertrag 0004 ist projectId kein freier Text mehr: das Projekt muss es geben.
        await client.AddProjectAsync(hub.DataDir, "tirnanog", Cancel);

        var session = await client.CreateSessionAsync(
            new SessionCreateParams("signal-abo", hub.DataDir, 120, 40, Title: "Vertrag schreiben", ProjectId: "tirnanog"),
            Cancel);

        Ulid.IsValid(session.Id).ShouldBeTrue();
        session.State.ShouldBe(SessionState.Starting);
        session.Title.ShouldBe("Vertrag schreiben");
        session.ProfileId.ShouldBe("signal-abo");
        session.HarnessId.ShouldBe("signal");
        session.ProjectId.ShouldBe("tirnanog");
        session.Cwd.ShouldBe(hub.DataDir);
        session.Pid.ShouldBe(4711);
        session.EndedAt.ShouldBeNull();
        var start = hub.Ptys.Last.Start;
        start.Program.ShouldBe("signal");
        start.Cwd.ShouldBe(hub.DataDir);
        (start.Cols, start.Rows).ShouldBe((120, 40));
    }

    [Fact]
    public async Task Create_without_title_names_the_session_after_profile_and_folder()
    {
        await using var hub = new HubFixture();
        var client = await hub.ConnectAsync();

        var session = await hub.CreateAsync(client);

        session.Title.ShouldBe($"Signal-CLI (Abo) · {Path.GetFileName(hub.DataDir)}");
    }

    [Fact]
    public async Task Create_is_announced_to_every_client()
    {
        await using var hub = new HubFixture();
        var first = await hub.ConnectAsync();
        var secondLog = new NotificationLog();
        await hub.ConnectAsync(secondLog);

        var session = await hub.CreateAsync(first);

        (await hub.Notifications.WaitForSessionAsync(s => s.Id == session.Id)).State.ShouldBe(SessionState.Starting);
        (await secondLog.WaitForSessionAsync(s => s.Id == session.Id)).Id.ShouldBe(session.Id);
    }

    [Fact]
    public async Task The_session_environment_carries_session_token_and_pipe()
    {
        await using var hub = new HubFixture();
        var client = await hub.ConnectAsync();

        var session = await hub.CreateAsync(client);

        var environment = hub.Ptys.Last.Start.Environment;
        environment["TIRNANOG_SESSION"].ShouldBe(session.Id);
        environment["TIRNANOG_TOKEN"].ShouldNotBeNullOrWhiteSpace();
        environment["TIRNANOG_PIPE"].ShouldBe(hub.Options.PipeName);
    }

    [Fact]
    public async Task A_subscription_session_loses_api_keys_and_the_user_is_told()
    {
        var host = new FakeHost().Install("claude", "2.1.340");
        host.Variables["ANTHROPIC_API_KEY"] = "sk-geheim";
        await using var hub = new HubFixture(host: host);
        var client = await hub.ConnectAsync();

        var session = await hub.CreateAsync(client, "claude-abo");

        var environment = hub.Ptys.Last.Start.Environment;
        foreach (var name in SubscriptionGuard.KeyVariables)
        {
            environment.ShouldContainKeyAndValue(name, null);
        }

        var notice = (await hub.Notifications.WaitForAsync(Methods.HubNotice)).Deserialize(ProtocolJson.Default.HubNotice)!;
        notice.Level.ShouldBe(NoticeLevel.Warn);
        notice.SessionId.ShouldBe(session.Id);
        notice.Text.ShouldContain("ANTHROPIC_API_KEY");
        notice.Text.ShouldNotContain("sk-geheim");
    }

    [Theory]
    [InlineData("-p")]
    [InlineData("--print")]
    [InlineData("exec")]
    [InlineData("run")]
    public async Task An_adapter_asking_for_a_headless_start_is_refused(string headless)
    {
        await using var hub = new HubFixture();
        var client = await hub.ConnectAsync();
        hub.Signals.Arguments = [headless, "tu etwas"];

        var failure = await FailsAsync(() => hub.CreateAsync(client));

        failure.Code.ShouldBe(ErrorCodes.InternalError);
        hub.Ptys.Started.ShouldBeEmpty();
    }

    [Fact]
    public async Task An_adapter_checked_against_another_major_version_is_flagged()
    {
        var host = new FakeHost().Install("claude", "3.0.0 (Claude Code)");
        await using var hub = new HubFixture(host: host);
        var client = await hub.ConnectAsync();

        await hub.CreateAsync(client, "claude-abo");

        var notice = (await hub.Notifications.WaitForAsync(Methods.HubNotice)).Deserialize(ProtocolJson.Default.HubNotice)!;
        notice.Text.ShouldContain("3.0.0");
    }

    [Fact]
    public async Task Attach_delivers_the_buffer_first_and_then_the_running_output()
    {
        await using var hub = new HubFixture();
        var client = await hub.ConnectAsync();
        var session = await hub.CreateAsync(client);
        await hub.Ptys.Last.WriteAsync("vorher\r\n");
        await hub.Notifications.WaitForSessionAsync(s => s.Id == session.Id && s.LastActivityAt >= session.CreatedAt && hub.Hub.Sessions.Get(s.Id) is not null);
        await WaitUntilAsync(() => BufferedAsync(client, session, "vorher"));

        var attached = await client.AttachAsync(session.Id, 80, 24, Cancel);
        await using var data = await HubClient.OpenDataPipeAsync(attached.DataPipe, HubFixture.Limit, Cancel);
        await hub.Ptys.Last.WriteAsync("nachher");

        attached.ReplayBytes.ShouldBe(Encoding.UTF8.GetByteCount("vorher\r\n"));
        (await ReadTextAsync(data, "vorher\r\nnachher".Length)).ShouldBe("vorher\r\nnachher");
    }

    [Fact]
    public async Task Typing_into_the_data_channel_reaches_the_terminal()
    {
        await using var hub = new HubFixture();
        var client = await hub.ConnectAsync();
        var session = await hub.CreateAsync(client);
        var attached = await client.AttachAsync(session.Id, 80, 24, Cancel);
        await using var data = await HubClient.OpenDataPipeAsync(attached.DataPipe, HubFixture.Limit, Cancel);

        await data.WriteAsync("ls\r"u8.ToArray(), Cancel);
        await data.FlushAsync(Cancel);

        await WaitUntilAsync(() => Task.FromResult(hub.Ptys.Last.Typed == "ls\r"));
    }

    [Fact]
    public async Task Attach_with_another_size_resizes_the_terminal()
    {
        await using var hub = new HubFixture();
        var client = await hub.ConnectAsync();
        var session = await hub.CreateAsync(client);

        await client.AttachAsync(session.Id, 132, 50, Cancel);

        hub.Ptys.Last.Size.ShouldBe((132, 50));
    }

    [Fact]
    public async Task Resize_reaches_the_terminal()
    {
        await using var hub = new HubFixture();
        var client = await hub.ConnectAsync();
        var session = await hub.CreateAsync(client);

        await client.ResizeAsync(session.Id, 100, 30, Cancel);

        hub.Ptys.Last.Size.ShouldBe((100, 30));
    }

    [Fact]
    public async Task Detach_closes_the_data_channel()
    {
        await using var hub = new HubFixture();
        var client = await hub.ConnectAsync();
        var session = await hub.CreateAsync(client);
        var attached = await client.AttachAsync(session.Id, 80, 24, Cancel);
        await using var data = await HubClient.OpenDataPipeAsync(attached.DataPipe, HubFixture.Limit, Cancel);

        await client.DetachAsync(session.Id, Cancel);

        (await ReadToEndAsync(data)).ShouldBeEmpty();
    }

    [Fact]
    public async Task Send_text_types_the_text_and_submits_with_enter()
    {
        await using var hub = new HubFixture();
        var client = await hub.ConnectAsync();
        var session = await hub.CreateAsync(client);

        await client.SendTextAsync(session.Id, "prüfe den Vertrag", submit: true, Cancel);

        hub.Ptys.Last.Typed.ShouldBe("prüfe den Vertrag\r");
    }

    [Fact]
    public async Task Send_text_sends_the_enter_on_its_own_and_later_than_a_cli_takes_for_part_of_a_paste()
    {
        // Codex liest ein Enter bis 120 ms nach schnell getipptem Text als Zeilenwechsel, nicht als Absenden.
        // Verlangt ist das Doppelte; der Dienst wartet länger.
        var pasteWindow = TimeSpan.FromMilliseconds(120);
        await using var hub = new HubFixture();
        var client = await hub.ConnectAsync();
        var session = await hub.CreateAsync(client);

        await client.SendTextAsync(session.Id, "prüfe den Vertrag", submit: true, Cancel);

        var writes = hub.Ptys.Last.Writes;
        writes.Select(write => write.Text).ShouldBe(["prüfe den Vertrag", "\r"]);
        (writes[1].At - writes[0].At).ShouldBeGreaterThanOrEqualTo(pasteWindow * 2);
    }

    [Fact]
    public async Task Send_text_with_only_a_submit_sends_just_the_enter()
    {
        await using var hub = new HubFixture();
        hub.Signals.BeforeSubmit = "\u001b[F";
        var client = await hub.ConnectAsync();
        var session = await hub.CreateAsync(client);

        await client.SendTextAsync(session.Id, string.Empty, submit: true, Cancel);

        hub.Ptys.Last.Writes.Select(write => write.Text).ShouldBe(["\r"]);
    }

    [Fact]
    public async Task Send_text_puts_the_keys_of_the_adapter_right_behind_the_text_and_before_the_enter()
    {
        await using var hub = new HubFixture();
        hub.Signals.BeforeSubmit = "\u001b[F";
        var client = await hub.ConnectAsync();
        var session = await hub.CreateAsync(client);

        await client.SendTextAsync(session.Id, "prüfe den Vertrag", submit: true, Cancel);

        hub.Ptys.Last.Writes.Select(write => write.Text).ShouldBe(["prüfe den Vertrag\u001b[F", "\r"]);
    }

    [Fact]
    public async Task Send_text_without_submit_leaves_out_the_keys_of_the_adapter()
    {
        await using var hub = new HubFixture();
        hub.Signals.BeforeSubmit = "\u001b[F";
        var client = await hub.ConnectAsync();
        var session = await hub.CreateAsync(client);

        await client.SendTextAsync(session.Id, "noch nicht", submit: false, Cancel);

        hub.Ptys.Last.Writes.Select(write => write.Text).ShouldBe(["noch nicht"]);
    }

    [Fact]
    public async Task Send_text_without_submit_leaves_out_the_enter()
    {
        await using var hub = new HubFixture();
        var client = await hub.ConnectAsync();
        var session = await hub.CreateAsync(client);

        await client.SendTextAsync(session.Id, "noch nicht", submit: false, Cancel);

        hub.Ptys.Last.Typed.ShouldBe("noch nicht");
    }

    [Fact]
    public async Task Calls_for_an_unknown_session_say_so()
    {
        await using var hub = new HubFixture();
        var client = await hub.ConnectAsync();
        const string Unknown = "01JEXAMPE00000000000000000";

        (await FailsAsync(() => client.GetSessionAsync(Unknown, Cancel))).Code.ShouldBe(ErrorCodes.UnknownSession);
        (await FailsAsync(() => client.AttachAsync(Unknown, 80, 24, Cancel))).Code.ShouldBe(ErrorCodes.UnknownSession);
        (await FailsAsync(() => client.SendTextAsync(Unknown, "x", true, Cancel))).Code.ShouldBe(ErrorCodes.UnknownSession);
        (await FailsAsync(() => client.RemoveAsync(Unknown, Cancel))).Code.ShouldBe(ErrorCodes.UnknownSession);
        (await FailsAsync(() => client.ReportSignalAsync(new SignalReportParams(Unknown, "t", "done"), Cancel)))
            .Code.ShouldBe(ErrorCodes.UnknownSession);
    }

    [Fact]
    public async Task A_clean_exit_ends_the_session_as_exited()
    {
        await using var hub = new HubFixture();
        var client = await hub.ConnectAsync();
        var session = await hub.CreateAsync(client);

        hub.Ptys.Last.Exit(0);

        var ended = await hub.Notifications.WaitForSessionAsync(s => s.Id == session.Id && s.EndedAt is not null);
        ended.State.ShouldBe(SessionState.Exited);
        ended.ExitCode.ShouldBe(0);
        ended.Pid.ShouldBeNull();
        ended.StateSource.ShouldBe(StateSource.Process);
    }

    [Fact]
    public async Task Any_other_exit_code_ends_the_session_as_failed()
    {
        await using var hub = new HubFixture();
        var client = await hub.ConnectAsync();
        var session = await hub.CreateAsync(client);

        hub.Ptys.Last.Exit(3);

        var ended = await hub.Notifications.WaitForSessionAsync(s => s.Id == session.Id && s.EndedAt is not null);
        ended.State.ShouldBe(SessionState.Failed);
        ended.ExitCode.ShouldBe(3);
    }

    [Fact]
    public async Task An_ended_session_forbids_typing_and_attaching()
    {
        await using var hub = new HubFixture();
        var client = await hub.ConnectAsync();
        var session = await hub.CreateAsync(client);
        hub.Ptys.Last.Exit(0);
        await hub.Notifications.WaitForSessionAsync(s => s.Id == session.Id && s.EndedAt is not null);

        (await FailsAsync(() => client.SendTextAsync(session.Id, "x", true, Cancel))).Code.ShouldBe(ErrorCodes.StateForbids);
        (await FailsAsync(() => client.AttachAsync(session.Id, 80, 24, Cancel))).Code.ShouldBe(ErrorCodes.StateForbids);
        (await FailsAsync(() => client.ResizeAsync(session.Id, 80, 24, Cancel))).Code.ShouldBe(ErrorCodes.StateForbids);
    }

    [Fact]
    public async Task Stop_with_kill_ends_the_process_tree_at_once()
    {
        await using var hub = new HubFixture();
        var client = await hub.ConnectAsync();
        var session = await hub.CreateAsync(client);

        var stopped = await client.StopAsync(session.Id, StopMode.Kill, Cancel);

        hub.Ptys.Last.Killed.ShouldBeTrue();
        stopped.EndedAt.ShouldNotBeNull();
    }

    [Fact]
    public async Task A_session_the_user_stopped_is_exited_and_says_so_whatever_the_exit_code()
    {
        await using var hub = new HubFixture();
        var client = await hub.ConnectAsync();
        var session = await hub.CreateAsync(client);

        var stopped = await client.StopAsync(session.Id, StopMode.Kill, Cancel);

        stopped.State.ShouldBe(SessionState.Exited);
        stopped.StateDetail.ShouldBe("vom Nutzer beendet");
        stopped.ExitCode.ShouldBe(1);
    }

    [Fact]
    public async Task Shutdown_answers_with_the_running_sessions_and_then_ends_the_service()
    {
        await using var hub = new HubFixture();
        var client = await hub.ConnectAsync();
        await hub.CreateAsync(client);
        var ended = await hub.CreateAsync(client);
        await client.StopAsync(ended.Id, StopMode.Kill, Cancel);

        var result = await client.ShutdownAsync(Cancel);

        result.ShouldBe(new ShutdownResult(Sessions: 1));
        await hub.Stopped.WaitAsync(HubFixture.Limit, Cancel);
    }

    [Fact]
    public async Task A_client_that_left_before_the_service_waited_for_it_does_not_end_the_service()
    {
        // Die Pipe ist belegt, der Dienst wartet aber noch nicht auf ihr: genau die Lücke.
        await using var hub = new HubFixture(start: false);
        await ComeAndGoAsync(hub);

        hub.Start();

        var client = await hub.ConnectAsync();
        client.Hub.Pid.ShouldBe(Environment.ProcessId);
        hub.Stopped.IsCompleted.ShouldBeFalse();
        if (OperatingSystem.IsWindows())
        {
            // Nur Windows meldet den gegangenen Client als Fehler; die Zeile belegt, dass der Test die Lücke traf.
            var log = await File.ReadAllTextAsync(Path.Combine(hub.DataDir, "logs", "dienst.log"), Cancel);
            log.ShouldContain("Verbindung verworfen");
        }
    }

    [Fact]
    public async Task Clients_that_come_and_go_in_a_hurry_do_not_end_the_service()
    {
        await using var hub = new HubFixture();

        // Nach jeder angenommenen Verbindung gibt es die Lücke wieder, bis der nächste Zuhörer wartet.
        await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => Task.Run(
            async () =>
            {
                for (var i = 0; i < 100; i++)
                {
                    await ComeAndGoAsync(hub);
                }
            },
            Cancel)));

        var client = await hub.ConnectAsync();
        client.Hub.Pid.ShouldBe(Environment.ProcessId);
        hub.Stopped.IsCompleted.ShouldBeFalse();

        // Wie oft die Lücke auch getroffen wurde: im Protokoll steht das höchstens einmal.
        var log = await File.ReadAllTextAsync(Path.Combine(hub.DataDir, "logs", "dienst.log"), Cancel);
        System.Text.RegularExpressions.Regex.Count(log, "Verbindung verworfen").ShouldBeLessThanOrEqualTo(1);
    }

    [Theory]
    [InlineData("warten", "ObjectDisposedException")]
    [InlineData("anlegen", "IOException")]
    public async Task A_single_failure_of_accepting_is_logged_and_the_service_keeps_accepting(string how, string kind)
    {
        await using var hub = new HubFixture();
        BreakListeners(hub, how, number => number == 1);
        var first = await hub.ConnectAsync();
        var session = await hub.CreateAsync(first);

        // Der Zuhörer nach der ersten Verbindung taugt nicht; der danach nimmt wieder an.
        var second = await hub.ConnectAsync();

        second.Hub.Pid.ShouldBe(Environment.ProcessId);
        hub.Stopped.IsCompleted.ShouldBeFalse();
        (await second.ListSessionsAsync(includeEnded: false, Cancel)).Select(s => s.Id).ShouldContain(session.Id);
        var log = await ReadLogAsync(hub);
        AcceptFailures(log).ShouldBe(1);
        log.ShouldContain(kind);
        log.ShouldContain("nimmt weiter an");

        // Ins Protokoll geht die Art des Fehlers, nicht sein Text.
        log.ShouldNotContain(Staged);
    }

    [Fact]
    public async Task The_next_listener_stands_before_a_connection_is_served()
    {
        await using var hub = new HubFixture();
        var real = hub.Hub.Server.NextListener;
        var asked = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var go = new ManualResetEventSlim();
        hub.Hub.Server.NextListener = () =>
        {
            asked.TrySetResult();
            go.Wait(HubFixture.Limit, Cancel);
            return real();
        };

        // Solange der nächste Zuhörer nicht steht, bekommt der Client keine Antwort: wäre es umgekehrt, stünde
        // die Pipe leer, sobald ein Client sofort wieder geht.
        var connecting = hub.ConnectAsync();
        await asked.Task.WaitAsync(HubFixture.Limit, Cancel);
        var first = await Task.WhenAny(connecting, Task.Delay(TimeSpan.FromMilliseconds(400), Cancel));
        first.ShouldNotBe(connecting);

        go.Set();
        var client = await connecting;
        client.Hub.Pid.ShouldBe(Environment.ProcessId);
    }

    [Fact]
    public async Task A_listener_on_which_accepting_failed_is_closed()
    {
        await using var hub = new HubFixture();

        // Ein Zuhörer, der schon einen Client hat: das Warten auf ihm scheitert, obwohl er offen ist.
        var name = HubFixture.NewPipeName();
        using var taken = new System.IO.Pipes.NamedPipeServerStream(
            name, System.IO.Pipes.PipeDirection.InOut, 1,
            System.IO.Pipes.PipeTransmissionMode.Byte, System.IO.Pipes.PipeOptions.Asynchronous);
        using var other = new System.IO.Pipes.NamedPipeClientStream(
            ".", name, System.IO.Pipes.PipeDirection.InOut, System.IO.Pipes.PipeOptions.Asynchronous);
        var waiting = taken.WaitForConnectionAsync(Cancel);
        await other.ConnectAsync(Cancel);
        await waiting;
        var handle = taken.SafePipeHandle;
        var real = hub.Hub.Server.NextListener;
        var made = 0;
        hub.Hub.Server.NextListener = () => Interlocked.Increment(ref made) == 1 ? taken : real();
        await hub.ConnectAsync();

        // Der Dienst nimmt wieder an – und hat den Zuhörer, an dem es scheiterte, nicht offen liegen lassen.
        var second = await hub.ConnectAsync();

        second.Hub.Pid.ShouldBe(Environment.ProcessId);
        AcceptFailures(await ReadLogAsync(hub)).ShouldBe(1);
        handle.IsClosed.ShouldBeTrue();
    }

    /// <summary>
    /// Der nächste Zuhörer lässt sich nicht anlegen, die Verbindung wird trotzdem bedient – und ist damit die
    /// einzige Instanz, die dem Dienst bleibt. Geht ihr Client, darf die Pipe nicht frei werden: sonst nähme
    /// sie ein zweiter Dienst, und der erste stiege beim nächsten Versuch dazu.
    /// </summary>
    [Fact]
    public async Task While_no_listener_can_be_made_the_pipe_stays_taken_although_the_last_client_has_gone()
    {
        await using var hub = new HubFixture();
        var real = hub.Hub.Server.NextListener;
        var retrying = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var go = new ManualResetEventSlim();
        var made = 0;
        hub.Hub.Server.NextListener = () =>
        {
            if (Interlocked.Increment(ref made) == 1)
            {
                throw new IOException($"{Staged}: kein Zuhörer");
            }

            // Der zweite Versuch bleibt stehen, bis der Test ihn lässt: so lange hat der Dienst keinen Zuhörer.
            retrying.TrySetResult();
            go.Wait(HubFixture.Limit, Cancel);
            return real();
        };

        try
        {
            var client = await hub.ConnectAsync();
            await retrying.Task.WaitAsync(HubFixture.Limit, Cancel);
            await client.DisposeAsync();
            await Task.Delay(TimeSpan.FromMilliseconds(500), Cancel);

            // So fragt ein zweiter Dienst: als erste Instanz.
            var refused = Should.Throw<Exception>(() => new System.IO.Pipes.NamedPipeServerStream(
                hub.Options.PipeName, System.IO.Pipes.PipeDirection.InOut, 1, System.IO.Pipes.PipeTransmissionMode.Byte,
                System.IO.Pipes.PipeOptions.Asynchronous | System.IO.Pipes.PipeOptions.CurrentUserOnly
                    | System.IO.Pipes.PipeOptions.FirstPipeInstance).Dispose());
            (refused is UnauthorizedAccessException or IOException).ShouldBeTrue();
        }
        finally
        {
            go.Set();
        }

        (await hub.ConnectAsync()).Hub.Pid.ShouldBe(Environment.ProcessId);
    }

    [Fact]
    public async Task Four_failures_of_accepting_in_a_row_do_not_end_the_service_and_a_connection_starts_the_count_anew()
    {
        await using var hub = new HubFixture();

        // Vier schlechte Zuhörer, ein guter, wieder vier schlechte, danach nur noch gute: nie fünf in Folge.
        var made = BreakListeners(hub, "warten", number => FourBadOneGood(number, rounds: 2));
        await hub.ConnectAsync();
        await hub.ConnectAsync();

        var third = await hub.ConnectAsync();

        third.Hub.Pid.ShouldBe(Environment.ProcessId);
        hub.Stopped.IsCompleted.ShouldBeFalse();
        made().ShouldBeGreaterThanOrEqualTo(2 * HubServer.AcceptAttempts);
        AcceptFailures(await ReadLogAsync(hub)).ShouldBe(2 * (HubServer.AcceptAttempts - 1));
    }

    [Theory]
    [InlineData("warten", "ObjectDisposedException")]
    [InlineData("anlegen", "IOException")]
    public async Task After_five_failures_of_accepting_in_a_row_the_service_ends_and_says_why(string how, string kind)
    {
        var dataDir = Directory.CreateTempSubdirectory("tirnanog-test-").FullName;
        try
        {
            string id;
            await using (var hub = new HubFixture(dataDir))
            {
                BreakListeners(hub, how, _ => true);
                var watch = System.Diagnostics.Stopwatch.StartNew();
                var client = await hub.ConnectAsync();
                id = (await hub.CreateAsync(client)).Id;

                // Der Dienst endet von selbst, statt taub stehen zu bleiben.
                var error = await Should.ThrowAsync<HubAcceptFailedException>(
                    () => hub.Stopped.WaitAsync(HubFixture.Limit, Cancel));

                // Zwischen den Versuchen liegt eine Pause: ein Fehler, der sofort wiederkommt, dreht nicht heiß.
                watch.Elapsed.ShouldBeGreaterThan((HubServer.AcceptAttempts - 1) * HubServer.AcceptPause * 0.9);

                error.Message.ShouldContain($"{HubServer.AcceptAttempts}-mal in Folge");
                error.Message.ShouldContain(kind);
                error.Message.ShouldNotContain(Staged);
                var log = await ReadLogAsync(hub);
                AcceptFailures(log).ShouldBe(HubServer.AcceptAttempts);
                log.ShouldContain("der Dienst endet");
                log.ShouldContain("Dienst beendet.");
                log.ShouldNotContain(Staged);
            }

            // Seine Sitzungen stehen beim nächsten Start in der Liste wie nach hub.shutdown.
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            await using var second = new HubFixture(dataDir);
            var again = await second.ConnectAsync();
            var listed = await again.GetSessionAsync(id, Cancel);
            listed.State.ShouldBe(SessionState.Failed);
            listed.StateDetail.ShouldBe("Dienst beendet");
        }
        finally
        {
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            try
            {
                Directory.Delete(dataDir, recursive: true);
            }
            catch (IOException)
            {
                // SQLite gibt die Datei unter Windows manchmal erst nach dem Test frei.
            }
        }
    }

    [Fact]
    public async Task The_log_takes_a_fixed_number_of_failures_of_accepting_per_run_and_says_when_it_stops()
    {
        await using var hub = new HubFixture();

        // Dreimal vier schlechte Zuhörer und ein guter: nach der vierten Verbindung sind es zwölf Fehlschläge.
        BreakListeners(hub, "warten", number => FourBadOneGood(number, rounds: 3));
        for (var i = 0; i < 4; i++)
        {
            await hub.ConnectAsync();
        }

        hub.Stopped.IsCompleted.ShouldBeFalse();
        var log = await ReadLogAsync(hub);
        AcceptFailures(log).ShouldBe(HubServer.AcceptLogLines);
        System.Text.RegularExpressions.Regex.Count(log, "stehen in diesem Lauf nicht mehr hier").ShouldBe(1);
    }

    private const string Staged = "nachgestellt";

    private static Task<string> ReadLogAsync(HubFixture hub) =>
        File.ReadAllTextAsync(Path.Combine(hub.DataDir, "logs", "dienst.log"), Cancel);

    private static int AcceptFailures(string log) =>
        System.Text.RegularExpressions.Regex.Count(log, "Annehmen gescheitert");

    /// <summary>
    /// Ob der Zuhörer mit dieser Nummer ein schlechter ist: <paramref name="rounds"/>-mal folgen auf einen
    /// Fehlschlag weniger, als den Dienst beendet, ein guter Zuhörer; danach sind alle gut.
    /// </summary>
    private static bool FourBadOneGood(int number, int rounds) =>
        number <= rounds * HubServer.AcceptAttempts && number % HubServer.AcceptAttempts != 0;

    /// <summary>
    /// Lässt das Annehmen scheitern: die Zuhörer, deren Nummer <paramref name="broken"/> nennt, taugen nicht.
    /// Gezählt wird ab 1; der erste ist der, den der Dienst nach der ersten Verbindung anlegt. <c>warten</c>:
    /// der Dienst bekommt einen geschlossenen Zuhörer, das Warten auf ihm scheitert. <c>anlegen</c>: schon
    /// das Anlegen wirft. Zurück kommt, wie viele Zuhörer der Dienst bisher verlangt hat.
    /// </summary>
    private static Func<int> BreakListeners(HubFixture hub, string how, Func<int, bool> broken)
    {
        var real = hub.Hub.Server.NextListener;
        var made = 0;
        hub.Hub.Server.NextListener = () =>
        {
            var number = Interlocked.Increment(ref made);
            if (!broken(number))
            {
                return real();
            }

            if (how == "anlegen")
            {
                throw new IOException($"{Staged}: kein Zuhörer");
            }

            // Ein geschlossener Zuhörer, der nie auf der Pipe des Dienstes stand: stünde er dort auch nur
            // einen Augenblick, verbände sich ein wartender Client mit ihm und verlöre die Verbindung.
            var dead = new System.IO.Pipes.NamedPipeServerStream(
                HubFixture.NewPipeName(), System.IO.Pipes.PipeDirection.InOut, 1,
                System.IO.Pipes.PipeTransmissionMode.Byte, System.IO.Pipes.PipeOptions.Asynchronous);
            dead.Dispose();
            return dead;
        };
        return () => Volatile.Read(ref made);
    }

    /// <summary>Ein Client, der die Pipe öffnet und sofort wieder schließt, ohne ein Wort.</summary>
    private static async Task ComeAndGoAsync(HubFixture hub)
    {
        await using var gone = new System.IO.Pipes.NamedPipeClientStream(
            ".", hub.Options.PipeName, System.IO.Pipes.PipeDirection.InOut, System.IO.Pipes.PipeOptions.Asynchronous);
        await gone.ConnectAsync(HubFixture.Limit, Cancel);
    }

    [Fact]
    public async Task Sessions_ended_by_the_service_come_back_as_failed_and_can_be_resumed()
    {
        var dataDir = Directory.CreateTempSubdirectory("tirnanog-test-").FullName;
        try
        {
            string id;
            await using (var first = new HubFixture(dataDir))
            {
                var client = await first.ConnectAsync();
                var session = await first.CreateAsync(client);
                await SignalAsync(client, first, session, "working", """{"session":"cli-77"}""");
                id = session.Id;
                await client.ShutdownAsync(Cancel);
                await first.Stopped.WaitAsync(HubFixture.Limit, Cancel);
            }

            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            await using var second = new HubFixture(dataDir);
            var again = await second.ConnectAsync();

            var listed = await again.GetSessionAsync(id, Cancel);
            listed.State.ShouldBe(SessionState.Failed);
            listed.StateDetail.ShouldBe("Dienst beendet");
            var resumed = await again.ResumeAsync(id, 80, 24, Cancel);
            second.Ptys.Last.Start.Arguments.ShouldBe(["--resume", "cli-77"]);
            resumed.Id.ShouldNotBe(id);
        }
        finally
        {
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            try
            {
                Directory.Delete(dataDir, recursive: true);
            }
            catch (IOException)
            {
                // SQLite gibt die Datei unter Windows manchmal erst nach dem Test frei.
            }
        }
    }

    [Fact]
    public async Task Graceful_stop_sends_ctrl_c_and_lets_the_cli_end_itself()
    {
        await using var hub = new HubFixture();
        var client = await hub.ConnectAsync();
        var session = await hub.CreateAsync(client);
        var pty = hub.Ptys.Last;

        var stopping = client.StopAsync(session.Id, StopMode.Graceful, Cancel);
        await WaitUntilAsync(() => Task.FromResult(pty.Typed == "\u0003"));
        pty.Exit(0);
        var stopped = await stopping;

        pty.Killed.ShouldBeFalse();
        stopped.State.ShouldBe(SessionState.Exited);
    }

    [Fact]
    public async Task A_running_session_cannot_be_removed()
    {
        await using var hub = new HubFixture();
        var client = await hub.ConnectAsync();
        var session = await hub.CreateAsync(client);

        (await FailsAsync(() => client.RemoveAsync(session.Id, Cancel))).Code.ShouldBe(ErrorCodes.StateForbids);
    }

    [Fact]
    public async Task An_ended_session_can_be_removed_and_everyone_is_told()
    {
        await using var hub = new HubFixture();
        var client = await hub.ConnectAsync();
        var session = await hub.CreateAsync(client);
        await client.StopAsync(session.Id, StopMode.Kill, Cancel);

        await client.RemoveAsync(session.Id, Cancel);

        var removed = (await hub.Notifications.WaitForAsync(Methods.SessionRemoved))
            .Deserialize(ProtocolJson.Default.SessionRemovedNotice)!;
        removed.SessionId.ShouldBe(session.Id);
        (await FailsAsync(() => client.GetSessionAsync(session.Id, Cancel))).Code.ShouldBe(ErrorCodes.UnknownSession);
    }

    [Fact]
    public async Task List_hides_ended_sessions_unless_asked()
    {
        await using var hub = new HubFixture();
        var client = await hub.ConnectAsync();
        var running = await hub.CreateAsync(client);
        var ended = await hub.CreateAsync(client);
        await client.StopAsync(ended.Id, StopMode.Kill, Cancel);

        (await client.ListSessionsAsync(includeEnded: false, Cancel)).Select(s => s.Id).ShouldBe([running.Id]);
        (await client.ListSessionsAsync(includeEnded: true, Cancel)).Select(s => s.Id)
            .ShouldBe([running.Id, ended.Id], ignoreOrder: true);
    }

    [Fact]
    public async Task A_signal_with_the_right_token_changes_the_state()
    {
        await using var hub = new HubFixture();
        var client = await hub.ConnectAsync();
        var session = await hub.CreateAsync(client);

        await SignalAsync(client, hub, session, "working", """{"detail":"Bash","session":"cli-77"}""");

        var changed = await client.GetSessionAsync(session.Id, Cancel);
        changed.State.ShouldBe(SessionState.Working);
        changed.StateSource.ShouldBe(StateSource.Signal);
        changed.StateDetail.ShouldBe("Bash");
        changed.HarnessSessionId.ShouldBe("cli-77");
        changed.Attention.ShouldBeFalse();
    }

    [Fact]
    public async Task A_signal_with_a_wrong_token_is_dropped_silently()
    {
        await using var hub = new HubFixture();
        var client = await hub.ConnectAsync();
        var session = await hub.CreateAsync(client);

        await client.ReportSignalAsync(new SignalReportParams(session.Id, "falsch", "working"), Cancel);

        (await client.GetSessionAsync(session.Id, Cancel)).State.ShouldBe(SessionState.Starting);
    }

    [Fact]
    public async Task A_signal_without_meaning_changes_nothing()
    {
        await using var hub = new HubFixture();
        var client = await hub.ConnectAsync();
        var session = await hub.CreateAsync(client);

        await SignalAsync(client, hub, session, "unbekanntes-ereignis");

        (await client.GetSessionAsync(session.Id, Cancel)).State.ShouldBe(SessionState.Starting);
    }

    [Fact]
    public async Task Done_asks_for_attention_until_the_session_is_marked_seen()
    {
        await using var hub = new HubFixture();
        var client = await hub.ConnectAsync();
        var session = await hub.CreateAsync(client);
        await SignalAsync(client, hub, session, "working");
        await SignalAsync(client, hub, session, "done");
        (await client.GetSessionAsync(session.Id, Cancel)).Attention.ShouldBeTrue();

        var seen = await client.MarkSeenAsync(session.Id, Cancel);

        seen.State.ShouldBe(SessionState.Idle);
        seen.Attention.ShouldBeFalse();
    }

    [Fact]
    public async Task Blocked_stays_blocked_when_seen_but_stops_asking()
    {
        await using var hub = new HubFixture();
        var client = await hub.ConnectAsync();
        var session = await hub.CreateAsync(client);
        await SignalAsync(client, hub, session, "blocked", """{"detail":"Freigabe"}""");

        var seen = await client.MarkSeenAsync(session.Id, Cancel);

        seen.State.ShouldBe(SessionState.Blocked);
        seen.StateDetail.ShouldBe("Freigabe");
        seen.Attention.ShouldBeFalse();
    }

    [Fact]
    public async Task Without_signals_output_means_working_and_two_quiet_seconds_mean_idle()
    {
        await using var hub = new HubFixture();
        var client = await hub.ConnectAsync();
        var session = await hub.CreateAsync(client, "generic-shell");

        await hub.Ptys.Last.WriteAsync("PS C:\\> ");
        var working = await hub.Notifications.WaitForSessionAsync(s => s.Id == session.Id && s.State == SessionState.Working);
        hub.Time.Advance(TimeSpan.FromSeconds(2));
        hub.Hub.Sessions.Tick();
        var idle = await hub.Notifications.WaitForSessionAsync(s => s.Id == session.Id && s.State == SessionState.Idle);

        working.StateSource.ShouldBe(StateSource.Output);
        idle.StateSource.ShouldBe(StateSource.Output);
        idle.Attention.ShouldBeFalse();
    }

    [Fact]
    public async Task A_cli_with_signals_is_not_judged_by_its_output_in_the_first_twenty_seconds()
    {
        await using var hub = new HubFixture();
        var client = await hub.ConnectAsync();
        var session = await hub.CreateAsync(client);

        hub.Time.Advance(TimeSpan.FromSeconds(19));
        hub.Hub.Sessions.Tick();

        (await client.GetSessionAsync(session.Id, Cancel)).State.ShouldBe(SessionState.Starting);
    }

    [Fact]
    public async Task Resume_starts_a_new_session_that_continues_the_old_one()
    {
        await using var hub = new HubFixture();
        var client = await hub.ConnectAsync();
        var session = await hub.CreateAsync(client);
        await SignalAsync(client, hub, session, "idle", """{"session":"cli-77"}""");
        await client.StopAsync(session.Id, StopMode.Kill, Cancel);

        var resumed = await client.ResumeAsync(session.Id, 80, 24, Cancel);

        resumed.Id.ShouldNotBe(session.Id);
        resumed.Title.ShouldBe(session.Title);
        resumed.Cwd.ShouldBe(session.Cwd);
        hub.Ptys.Last.Start.Arguments.ShouldBe(["--resume", "cli-77"]);
    }

    [Fact]
    public async Task Resume_is_refused_while_running_and_when_the_cli_cannot_continue()
    {
        await using var hub = new HubFixture();
        var client = await hub.ConnectAsync();
        var running = await hub.CreateAsync(client);
        var withoutId = await hub.CreateAsync(client);
        await client.StopAsync(withoutId.Id, StopMode.Kill, Cancel);

        (await FailsAsync(() => client.ResumeAsync(running.Id, 80, 24, Cancel))).Code.ShouldBe(ErrorCodes.StateForbids);
        (await FailsAsync(() => client.ResumeAsync(withoutId.Id, 80, 24, Cancel))).Code.ShouldBe(ErrorCodes.StateForbids);
    }

    [Fact]
    public async Task Sessions_keep_running_when_their_client_goes_away()
    {
        await using var hub = new HubFixture();
        var first = await hub.ConnectAsync();
        var session = await hub.CreateAsync(first);
        await first.DisposeAsync();

        var second = await hub.ConnectAsync(new NotificationLog());

        (await second.ListSessionsAsync(includeEnded: false, Cancel)).Select(s => s.Id).ShouldBe([session.Id]);
        hub.Ptys.Last.Killed.ShouldBeFalse();
    }

    [Fact]
    public async Task Sessions_that_were_running_when_the_service_died_come_back_as_failed()
    {
        var dataDir = Directory.CreateTempSubdirectory("tirnanog-test-").FullName;
        try
        {
            var orphan = new Session(
                "01JE0000000000000000000000", "Verwaist", "signal-abo", "signal", null, dataDir,
                SessionState.Working, DateTimeOffset.UnixEpoch, "Bash", StateSource.Signal, false, 99, "cli-1",
                DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch, null, null);
            using (var store = new SqliteSessionStore(dataDir))
            {
                store.Save(orphan);
            }

            await using var hub = new HubFixture(dataDir);
            var client = await hub.ConnectAsync();

            var listed = (await client.ListSessionsAsync(includeEnded: true, Cancel)).Single();
            listed.Id.ShouldBe(orphan.Id);
            listed.State.ShouldBe(SessionState.Failed);
            listed.StateDetail.ShouldBe("Dienst beendet");
            listed.Pid.ShouldBeNull();
            listed.EndedAt.ShouldNotBeNull();
            listed.HarnessSessionId.ShouldBe("cli-1");
        }
        finally
        {
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            Directory.Delete(dataDir, recursive: true);
        }
    }

    [Fact]
    public async Task Ended_sessions_survive_a_restart_of_the_service()
    {
        var dataDir = Directory.CreateTempSubdirectory("tirnanog-test-").FullName;
        try
        {
            string id;
            await using (var first = new HubFixture(dataDir))
            {
                var client = await first.ConnectAsync();
                id = (await first.CreateAsync(client)).Id;
                first.Ptys.Last.Exit(0);
                await first.Notifications.WaitForSessionAsync(s => s.Id == id && s.EndedAt is not null);
            }

            await using var second = new HubFixture(dataDir);
            var again = await second.ConnectAsync();

            var listed = (await again.ListSessionsAsync(includeEnded: true, Cancel)).Single();
            listed.Id.ShouldBe(id);
            listed.State.ShouldBe(SessionState.Exited);
        }
        finally
        {
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            Directory.Delete(dataDir, recursive: true);
        }
    }

    [Fact]
    public async Task A_second_service_on_the_same_pipe_is_refused()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Die Pipe als Einzelinstanz-Sperre gibt es so nur unter Windows.");
        await using var hub = new HubFixture();
        var other = Directory.CreateTempSubdirectory("tirnanog-test-").FullName;
        try
        {
            Should.Throw<HubAlreadyRunningException>(() => Hub.Open(
                hub.Options with { DataDir = other }, hub.Ptys, [], TimeProvider.System, "0.1.0-test"));
        }
        finally
        {
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            Directory.Delete(other, recursive: true);
        }
    }

    [Fact]
    public async Task A_refused_second_service_leaves_the_sessions_of_the_running_one_alone()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Die Pipe als Einzelinstanz-Sperre gibt es so nur unter Windows.");
        var dataDir = Directory.CreateTempSubdirectory("tirnanog-test-").FullName;
        try
        {
            await using var hub = new HubFixture(dataDir);
            var session = await hub.CreateAsync(await hub.ConnectAsync());

            // Derselbe Datenordner wie der laufende Dienst: so sähe ein versehentlicher zweiter Start aus.
            Should.Throw<HubAlreadyRunningException>(() => Hub.Open(
                hub.Options, hub.Ptys, [], TimeProvider.System, "0.1.0-test"));

            using var store = new SqliteSessionStore(dataDir);
            var stored = store.LoadAll().Single();
            stored.Id.ShouldBe(session.Id);
            stored.State.ShouldBe(SessionState.Starting);
        }
        finally
        {
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            Directory.Delete(dataDir, recursive: true);
        }
    }

    private static async Task<bool> BufferedAsync(HubClient client, Session session, string text)
    {
        // Ein Anhängen auf Probe zeigt, wie viel schon im Puffer steht; danach wieder lösen.
        var probe = await client.AttachAsync(session.Id, 80, 24, Cancel);
        await client.DetachAsync(session.Id, Cancel);
        return probe.ReplayBytes >= Encoding.UTF8.GetByteCount(text);
    }

    private static async Task WaitUntilAsync(Func<Task<bool>> condition)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(Cancel);
        timeout.CancelAfter(HubFixture.Limit);
        while (!await condition())
        {
            await Task.Delay(20, timeout.Token);
        }
    }

    private static async Task<string> ReadTextAsync(Stream stream, int bytes)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(Cancel);
        timeout.CancelAfter(HubFixture.Limit);
        var buffer = new byte[bytes];
        await stream.ReadExactlyAsync(buffer, timeout.Token);
        return Encoding.UTF8.GetString(buffer);
    }

    private static async Task<byte[]> ReadToEndAsync(Stream stream)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(Cancel);
        timeout.CancelAfter(HubFixture.Limit);
        using var all = new MemoryStream();
        await stream.CopyToAsync(all, timeout.Token);
        return all.ToArray();
    }
}
