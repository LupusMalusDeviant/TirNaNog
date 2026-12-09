using System.IO.Pipes;
using System.Text.Json;
using TirNaNog.Core;
using TirNaNog.Protocol;
using TirNaNog.Tests.Support;

namespace TirNaNog.Tests;

/// <summary>
/// Tests für die Befehlszeile gegen Vertrag 0002: jeder Befehl ist ein Protokollaufruf an einen Dienst,
/// der hier mit Attrappen läuft. Geprüft wird, was der Nutzer sieht und was beim Dienst ankommt.
/// </summary>
public sealed class CliTests
{
    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Version_is_printed()
    {
        var (code, output, _) = await CliRunner.RunAsync(CliRunner.HostWithoutService(), "--version");

        code.ShouldBe(ExitCode.Ok);
        output.Trim().ShouldStartWith("0.1.0");
    }

    [Fact]
    public async Task Help_names_every_command_of_the_contract_under_the_chosen_name()
    {
        var (code, output, _) = await CliRunner.RunAsync(CliRunner.HostWithoutService(), "--help");

        code.ShouldBe(ExitCode.Ok);
        foreach (var command in (string[])["serve", "ls", "new", "send", "stop", "signal"])
        {
            output.ShouldContain($"tirnanog {command}");
        }

        output.ShouldNotContain("tir-na-nog");
    }

    [Theory]
    [InlineData]
    [InlineData("gibts-nicht")]
    [InlineData("ls", "zu-viel")]
    [InlineData("ls", "--unbekannt")]
    [InlineData("new")]
    [InlineData("new", "--profile")]
    [InlineData("send", "nur-die-sitzung")]
    [InlineData("stop")]
    [InlineData("serve", "zu-viel")]
    public async Task Wrong_calls_exit_with_usage_and_reach_no_service(params string[] args)
    {
        var (code, output, _) = await CliRunner.RunAsync(CliRunner.HostWithoutService(), args);

        code.ShouldBe(ExitCode.Usage);
        if (args.Length > 0)
        {
            output.ShouldBeEmpty();
        }
    }

    [Fact]
    public async Task Without_a_service_the_command_says_so_and_fails()
    {
        var host = CliRunner.HostWithoutService();

        var (code, output, error) = await CliRunner.RunAsync(host, "ls");

        code.ShouldBe(ExitCode.Failed);
        output.ShouldBeEmpty();
        error.ShouldContain("nicht erreichbar");
        error.ShouldContain(host.PipeName);
    }

    [Fact]
    public async Task A_missing_service_is_started_and_the_command_goes_through()
    {
        var pipeName = HubFixture.NewPipeName();
        HubFixture? started = null;
        try
        {
            var host = CliRunner.HostWithoutService() with { PipeName = pipeName, StartService = () => started = new HubFixture(pipeName: pipeName) };

            var (code, output, error) = await CliRunner.RunAsync(host, "ls");

            error.ShouldBeEmpty();
            code.ShouldBe(ExitCode.Ok);
            output.ShouldContain("Keine Sitzungen");
            started.ShouldNotBeNull();
        }
        finally
        {
            if (started is not null)
            {
                await started.DisposeAsync();
            }
        }
    }

    [Fact]
    public async Task A_service_that_cannot_be_started_is_reported_with_the_reason()
    {
        var host = CliRunner.HostWithoutService() with
        {
            StartService = () => throw new InvalidOperationException("Der Dienst ließ sich nicht starten (tirnanog.exe): Zugriff verweigert"),
        };

        var (code, _, error) = await CliRunner.RunAsync(host, "ls");

        code.ShouldBe(ExitCode.Failed);
        error.ShouldContain("Zugriff verweigert");
    }

    [Fact]
    public async Task A_service_with_another_protocol_is_refused_and_the_older_side_is_named()
    {
        var host = CliRunner.HostWithoutService();
        await using var pipe = new NamedPipeServerStream(
            host.PipeName, PipeDirection.InOut, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous);
        var newer = ProtocolVersion.Current + 1;
        var serving = Task.Run(
            async () =>
            {
                await pipe.WaitForConnectionAsync(Cancel);
                await using var connection = new RpcConnection(pipe, (_, _, _) => throw new RpcException(
                    ErrorCodes.ProtocolMismatch,
                    "passt nicht",
                    RpcConnection.ToElement(new MismatchData(ProtocolVersion.Current, newer), ProtocolJson.Default.MismatchData)));
                await connection.RunAsync(Cancel);
            },
            Cancel);

        var (code, _, error) = await CliRunner.RunAsync(host, "ls");

        code.ShouldBe(ExitCode.Failed);
        error.ShouldContain($"Befehlszeile {ProtocolVersion.Current}");
        error.ShouldContain($"Dienst {newer}");
        error.ShouldContain("Älter ist die Befehlszeile");
        await serving.WaitAsync(HubFixture.Limit, Cancel);
    }

    [Fact]
    public async Task Ls_says_when_there_is_nothing()
    {
        await using var hub = new HubFixture();

        var (code, output, _) = await CliRunner.RunAsync(CliRunner.HostFor(hub), "ls");

        code.ShouldBe(ExitCode.Ok);
        output.Trim().ShouldBe("Keine Sitzungen.");
    }

    [Fact]
    public async Task Ls_shows_id_state_profile_and_title_and_marks_sessions_that_wait()
    {
        await using var hub = new HubFixture();
        var client = await hub.ConnectAsync();
        var session = await client.CreateSessionAsync(
            new SessionCreateParams("signal-abo", hub.DataDir, 80, 24, Title: "Vertrag schreiben"), Cancel);
        var token = hub.Ptys.Last.Start.Environment["TIRNANOG_TOKEN"]!;
        await client.ReportSignalAsync(new SignalReportParams(session.Id, token, "blocked"), Cancel);

        var (code, output, _) = await CliRunner.RunAsync(CliRunner.HostFor(hub), "ls");

        code.ShouldBe(ExitCode.Ok);
        var lines = output.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        lines.Length.ShouldBe(2);
        lines[0].ShouldStartWith("SITZUNG");
        lines[1].ShouldStartWith(session.Id);
        lines[1].ShouldContain("blocked !");
        lines[1].ShouldContain("signal-abo");
        lines[1].ShouldEndWith("Vertrag schreiben");
    }

    [Fact]
    public async Task Ls_hides_ended_sessions_unless_all_is_given()
    {
        await using var hub = new HubFixture();
        var client = await hub.ConnectAsync();
        var ended = await hub.CreateAsync(client);
        await client.StopAsync(ended.Id, StopMode.Kill, Cancel);

        var (_, without, _) = await CliRunner.RunAsync(CliRunner.HostFor(hub), "ls");
        var (_, with, _) = await CliRunner.RunAsync(CliRunner.HostFor(hub), "ls", "--all");

        without.ShouldNotContain(ended.Id);
        with.ShouldContain(ended.Id);
    }

    [Fact]
    public async Task Json_prints_the_raw_answer_of_the_service()
    {
        await using var hub = new HubFixture();
        var client = await hub.ConnectAsync();
        var session = await hub.CreateAsync(client);

        var (code, output, _) = await CliRunner.RunAsync(CliRunner.HostFor(hub), "ls", "--json");

        code.ShouldBe(ExitCode.Ok);
        var sessions = JsonSerializer.Deserialize(output, ProtocolJson.Default.IReadOnlyListSession)!;
        sessions.Single().Id.ShouldBe(session.Id);
    }

    [Fact]
    public async Task New_starts_a_session_in_the_callers_folder_and_prints_only_its_id()
    {
        await using var hub = new HubFixture();
        var client = await hub.ConnectAsync();

        var (code, output, error) = await CliRunner.RunAsync(
            CliRunner.HostFor(hub), "new", "--profile", "signal-abo", "--title", "Aus der Befehlszeile");

        error.ShouldBeEmpty();
        code.ShouldBe(ExitCode.Ok);
        var session = await client.GetSessionAsync(output.Trim(), Cancel);
        session.Title.ShouldBe("Aus der Befehlszeile");
        session.ProfileId.ShouldBe("signal-abo");
        session.Cwd.ShouldBe(hub.DataDir);
    }

    [Fact]
    public async Task New_resolves_a_relative_folder_against_the_callers_folder()
    {
        await using var hub = new HubFixture();
        var client = await hub.ConnectAsync();
        var sub = Directory.CreateDirectory(Path.Combine(hub.DataDir, "unterordner")).FullName;

        var (code, output, _) = await CliRunner.RunAsync(
            CliRunner.HostFor(hub), "new", "--profile", "signal-abo", "--cwd", "unterordner");

        code.ShouldBe(ExitCode.Ok);
        (await client.GetSessionAsync(output.Trim(), Cancel)).Cwd.ShouldBe(sub);
    }

    [Fact]
    public async Task New_with_a_profile_that_cannot_start_fails_with_the_reason()
    {
        await using var hub = new HubFixture();

        var (code, output, error) = await CliRunner.RunAsync(CliRunner.HostFor(hub), "new", "--profile", "codex-abo");

        code.ShouldBe(ExitCode.Failed);
        output.ShouldBeEmpty();
        error.ShouldContain("Codex");
        error.ShouldContain("nicht installiert");
    }

    [Fact]
    public async Task New_in_a_missing_folder_fails()
    {
        await using var hub = new HubFixture();

        var (code, _, error) = await CliRunner.RunAsync(
            CliRunner.HostFor(hub), "new", "--profile", "signal-abo", "--cwd", "gibt-es-nicht");

        code.ShouldBe(ExitCode.Failed);
        error.ShouldContain("Ordner fehlt");
        hub.Ptys.Started.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_failed_call_with_json_prints_the_error_as_json_too()
    {
        await using var hub = new HubFixture();

        var (code, output, _) = await CliRunner.RunAsync(
            CliRunner.HostFor(hub), "new", "--profile", "gibt-es-nicht", "--json");

        code.ShouldBe(ExitCode.Failed);
        using var answer = JsonDocument.Parse(output);
        answer.RootElement.GetProperty("error").GetProperty("code").GetInt32().ShouldBe(ErrorCodes.ProfileNotStartable);
    }

    [Fact]
    public async Task Send_types_the_text_and_presses_enter()
    {
        await using var hub = new HubFixture();
        var session = await hub.CreateAsync(await hub.ConnectAsync());

        var (code, output, error) = await CliRunner.RunAsync(CliRunner.HostFor(hub), "send", session.Id, "prüfe den Vertrag");

        error.ShouldBeEmpty();
        code.ShouldBe(ExitCode.Ok);
        output.ShouldBeEmpty();
        hub.Ptys.Last.Typed.ShouldBe("prüfe den Vertrag\r");
    }

    [Fact]
    public async Task Send_with_no_submit_leaves_the_text_in_the_input_line()
    {
        await using var hub = new HubFixture();
        var session = await hub.CreateAsync(await hub.ConnectAsync());

        var (code, _, _) = await CliRunner.RunAsync(CliRunner.HostFor(hub), "send", session.Id, "noch nicht", "--no-submit");

        code.ShouldBe(ExitCode.Ok);
        hub.Ptys.Last.Typed.ShouldBe("noch nicht");
    }

    [Fact]
    public async Task Send_can_type_a_text_that_starts_with_dashes()
    {
        await using var hub = new HubFixture();
        var session = await hub.CreateAsync(await hub.ConnectAsync());

        var (code, _, _) = await CliRunner.RunAsync(CliRunner.HostFor(hub), "send", "--no-submit", "--", session.Id, "--help");

        code.ShouldBe(ExitCode.Ok);
        hub.Ptys.Last.Typed.ShouldBe("--help");
    }

    [Fact]
    public async Task Send_to_an_unknown_session_fails_and_says_so()
    {
        await using var hub = new HubFixture();

        var (code, _, error) = await CliRunner.RunAsync(CliRunner.HostFor(hub), "send", "01JEXAMPE00000000000000000", "hallo");

        code.ShouldBe(ExitCode.Failed);
        error.ShouldContain("Sitzung unbekannt");
    }

    [Fact]
    public async Task Stop_with_kill_ends_the_session_and_prints_its_state()
    {
        await using var hub = new HubFixture();
        var session = await hub.CreateAsync(await hub.ConnectAsync());

        var (code, output, _) = await CliRunner.RunAsync(CliRunner.HostFor(hub), "stop", session.Id, "--kill");

        code.ShouldBe(ExitCode.Ok);
        // Vom Nutzer beendet ist "exited", gleich mit welchem Exitcode (Vertrag 0002, Aus Stufe A, Punkt 6).
        output.Trim().ShouldBe($"{session.Id}  exited");
        hub.Ptys.Last.Killed.ShouldBeTrue();
    }

    [Fact]
    public async Task Stop_without_kill_sends_ctrl_c_first()
    {
        await using var hub = new HubFixture();
        var session = await hub.CreateAsync(await hub.ConnectAsync());
        var pty = hub.Ptys.Last;

        var stopping = CliRunner.RunAsync(CliRunner.HostFor(hub), "stop", session.Id);
        while (pty.Typed != "\u0003")
        {
            await Task.Delay(20, Cancel);
        }

        pty.Exit(0);
        var (code, output, _) = await stopping;

        code.ShouldBe(ExitCode.Ok);
        output.Trim().ShouldBe($"{session.Id}  exited");
        pty.Killed.ShouldBeFalse();
    }

    [Fact]
    public async Task The_cli_and_the_service_agree_on_the_state_names()
    {
        // Die Befehlszeile zeigt den Zustand so, wie er über die Leitung geht (Vertrag 0002).
        await using var hub = new HubFixture();
        var session = await hub.CreateAsync(await hub.ConnectAsync());

        var (_, output, _) = await CliRunner.RunAsync(CliRunner.HostFor(hub), "ls");

        session.State.ShouldBe(SessionState.Starting);
        output.ShouldContain("starting");
    }
}
