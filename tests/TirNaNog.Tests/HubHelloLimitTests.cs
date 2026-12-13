using System.Diagnostics;
using System.IO.Pipes;
using TirNaNog.Commands;
using TirNaNog.Dienst;
using TirNaNog.Protocol;
using TirNaNog.Tests.Support;

namespace TirNaNog.Tests;

/// <summary>
/// Tests dazu, dass die Anmeldung beim Dienst eine Frist hat (Vertrag 0002, Nachtrag vom 2026-12-13): hält
/// jemand die Pipe, ohne auf <c>hub.hello</c> zu antworten, endet der Versuch, statt ohne Ende zu warten.
/// Den Dienst, der hängt, stellt hier eine Pipe dar, die dem Nutzer gehört und an der niemand antwortet.
/// Jeder Test hat eine eigene Grenze: wartet der Client doch ohne Ende, wird der Test rot statt zu hängen.
/// Ein Test prüft genau ein Verhalten, und sein Name sagt, welches.
/// </summary>
public sealed class HubHelloLimitTests
{
    private const string Silent = "antwortet kein Dienst";

    private static readonly TimeSpan Short = TimeSpan.FromMilliseconds(300);

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    /// <summary>Bricht ab, was länger dauert, als es mit einer Frist dauern darf.</summary>
    private static CancellationTokenSource Guard(int seconds = 8)
    {
        var guard = CancellationTokenSource.CreateLinkedTokenSource(Cancel);
        guard.CancelAfter(TimeSpan.FromSeconds(seconds));
        return guard;
    }

    /// <summary>
    /// Hält die Pipe wie ein Dienst, der hängt. <c>nimmt-nicht-an</c>: die Pipe ist da, aber niemand wartet
    /// auf einen Client. <c>liest-und-schweigt</c>: die Verbindung kommt zustande, die Anmeldung wird
    /// gelesen, eine Antwort kommt nie. Die Aufgabe endet, wenn der Client die Verbindung schließt.
    /// </summary>
    private static async Task HoldAsync(NamedPipeServerStream pipe, string kind, CancellationToken stop)
    {
        if (kind == "nimmt-nicht-an")
        {
            return;
        }

        await pipe.WaitForConnectionAsync(stop);
        var buffer = new byte[4096];
        try
        {
            while (await pipe.ReadAsync(buffer, stop) > 0)
            {
            }
        }
        catch (IOException)
        {
            // Der Client hat geschlossen.
        }
    }

    /// <summary>Ein Dienst, der die Anmeldung erst nach <paramref name="after"/> beantwortet.</summary>
    private static async Task AnswerAsync(NamedPipeServerStream pipe, TimeSpan after, CancellationToken stop)
    {
        await pipe.WaitForConnectionAsync(stop);
        await using var connection = new RpcConnection(pipe, async (_, _, cancel) =>
        {
            await Task.Delay(after, cancel);
            return RpcConnection.ToElement(
                new HelloResult("spät", ProtocolVersion.Current, Environment.ProcessId, DateTimeOffset.UnixEpoch),
                ProtocolJson.Default.HelloResult);
        });
        await connection.RunAsync(stop);
    }

    [Theory]
    [InlineData("nimmt-nicht-an")]
    [InlineData("liest-und-schweigt")]
    public async Task Connecting_to_a_pipe_where_nobody_answers_ends_after_the_limit(string kind)
    {
        using var guard = Guard();
        var name = HubFixture.NewPipeName();
        await using var pipe = TestPipes.OwnedByUser(name);
        var holding = HoldAsync(pipe, kind, guard.Token);

        await Should.ThrowAsync<HubNotAnsweringException>(
            () => HubClient.ConnectAsync(name, "test", Short, onNotification: null, guard.Token));

        // Der Client hat die Verbindung auch geschlossen: wer die Pipe hält, sieht ihr Ende.
        await holding.WaitAsync(HubFixture.Limit, Cancel);
    }

    [Fact]
    public async Task A_service_that_answers_within_the_limit_is_connected()
    {
        using var guard = Guard();
        var name = HubFixture.NewPipeName();
        await using var pipe = TestPipes.OwnedByUser(name);
        var answering = AnswerAsync(pipe, Short, guard.Token);

        var client = await HubClient.ConnectAsync(name, "test", HubFixture.Limit, onNotification: null, guard.Token);
        await using (client)
        {
            client.Hub.Version.ShouldBe("spät");
        }

        await answering.WaitAsync(HubFixture.Limit, Cancel);
    }

    [Fact]
    public async Task The_limit_for_the_answer_is_its_own_and_starts_when_the_pipe_is_open()
    {
        using var guard = Guard();
        var name = HubFixture.NewPipeName();
        await using var pipe = TestPipes.OwnedByUser(name);
        var answering = AnswerAsync(pipe, Short * 3, guard.Token);

        // Zum Öffnen der Pipe weniger Zeit, als der Dienst für seine Antwort braucht.
        var client = await HubClient.ConnectAsync(
            name, "test", Short, HubFixture.Limit, onNotification: null, guard.Token);
        await using (client)
        {
            client.Hub.Version.ShouldBe("spät");
        }

        await answering.WaitAsync(HubFixture.Limit, Cancel);
    }

    [Fact]
    public async Task A_service_that_answers_after_the_limit_for_the_answer_counts_as_not_answering()
    {
        using var guard = Guard();
        var name = HubFixture.NewPipeName();
        await using var pipe = TestPipes.OwnedByUser(name);
        var answering = AnswerAsync(pipe, TimeSpan.FromSeconds(3), guard.Token);
        var watch = Stopwatch.StartNew();

        // Zum Öffnen der Pipe reichlich Zeit, für die Antwort wenig.
        await Should.ThrowAsync<HubNotAnsweringException>(
            () => HubClient.ConnectAsync(name, "test", HubFixture.Limit, Short, onNotification: null, guard.Token));

        watch.Elapsed.ShouldBeLessThan(TimeSpan.FromSeconds(2));
        await answering.WaitAsync(HubFixture.Limit, Cancel);
    }

    [Fact]
    public async Task Without_a_pipe_the_limit_for_opening_it_counts_and_the_error_is_not_the_one_for_a_silent_pipe()
    {
        using var guard = Guard();
        var watch = Stopwatch.StartNew();

        var error = await Should.ThrowAsync<TimeoutException>(
            () => HubClient.ConnectAsync(
                HubFixture.NewPipeName(), "test", Short, HubFixture.Limit, onNotification: null, guard.Token));

        error.ShouldNotBeOfType<HubNotAnsweringException>();
        watch.Elapsed.ShouldBeLessThan(TimeSpan.FromSeconds(5));
    }

    [Fact]
    public async Task When_the_caller_cancels_while_waiting_for_the_answer_that_is_a_cancellation_and_not_a_timeout()
    {
        using var guard = Guard();
        using var caller = CancellationTokenSource.CreateLinkedTokenSource(guard.Token);
        var name = HubFixture.NewPipeName();
        await using var pipe = TestPipes.OwnedByUser(name);
        var holding = HoldAsync(pipe, "liest-und-schweigt", guard.Token);
        caller.CancelAfter(Short);

        var error = await Should.ThrowAsync<OperationCanceledException>(
            () => HubClient.ConnectAsync(name, "test", HubFixture.Limit, onNotification: null, caller.Token));

        guard.IsCancellationRequested.ShouldBeFalse();
        error.ShouldNotBeNull();
        await holding.WaitAsync(HubFixture.Limit, Cancel);
    }

    [Fact]
    public async Task A_service_that_takes_longer_than_the_probe_to_answer_is_waited_for_and_no_second_one_is_started()
    {
        using var guard = Guard();
        var name = HubFixture.NewPipeName();
        await using var pipe = TestPipes.OwnedByUser(name);
        var answering = AnswerAsync(pipe, HubLauncher.ProbeTimeout * 2, guard.Token);
        var started = false;

        var client = await HubLauncher.ConnectAsync(name, "test", () => started = true, onNotification: null, guard.Token);
        await using (client)
        {
            client.Hub.Version.ShouldBe("spät");
        }

        started.ShouldBeFalse();
        await answering.WaitAsync(HubFixture.Limit, Cancel);
    }

    [Fact]
    public async Task A_command_says_that_nobody_answers_on_the_pipe_and_starts_no_second_service()
    {
        using var guard = Guard(40);
        var started = false;
        var host = CliRunner.HostWithoutService() with { StartService = () => started = true, Stop = guard.Token };
        await using var pipe = TestPipes.OwnedByUser(host.PipeName);

        var (code, output, error) = await CliRunner.RunAsync(host, "ls");

        code.ShouldBe(ExitCode.Failed);
        output.ShouldBeEmpty();
        error.ShouldContain(Silent);
        error.ShouldContain(host.PipeName);
        started.ShouldBeFalse();
    }

    [Fact]
    public async Task Serve_stop_does_not_call_a_pipe_where_nobody_answers_no_service()
    {
        using var guard = Guard();
        var host = CliRunner.HostWithoutService() with { Stop = guard.Token };
        await using var pipe = TestPipes.OwnedByUser(host.PipeName);

        var (code, output, error) = await CliRunner.RunAsync(host, "serve", Serve.StopSwitch);

        code.ShouldBe(ExitCode.Failed);
        output.ShouldBeEmpty();
        error.ShouldContain(Silent);
        error.ShouldContain(host.PipeName);
    }

    [Fact]
    public async Task Serve_says_that_the_pipe_is_taken_but_nobody_answers_there()
    {
        using var guard = Guard(40);
        var host = CliRunner.HostWithoutService() with
        {
            OpenHub = (_, _) => throw new HubAlreadyRunningException(),
            Stop = guard.Token,
        };
        await using var pipe = TestPipes.OwnedByUser(host.PipeName);

        var (code, output, error) = await CliRunner.RunAsync(host, "serve");

        code.ShouldBe(ExitCode.Failed);
        output.ShouldBeEmpty();
        error.ShouldContain("ist belegt");
        error.ShouldContain(Silent);
    }
}
