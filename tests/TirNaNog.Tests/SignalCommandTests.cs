using System.Diagnostics;
using TirNaNog.Core;
using TirNaNog.Tests.Support;

namespace TirNaNog.Tests;

/// <summary>
/// Tests für tirnanog signal (Vertrag 0002 und 0003): der Befehl läuft als Hook in der CLI und darf sie nie
/// stören. Was auch geschieht: Exit 0, nichts auf der Standardausgabe.
/// </summary>
public sealed class SignalCommandTests
{
    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    /// <summary>Die Umgebung, wie eine Sitzung des Hubs sie hat: Kennung und Zufallswert als Variablen.</summary>
    private static CliHost InSession(HubFixture hub, Session session, string? stdin = null, string? token = null)
    {
        var environment = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase)
        {
            ["TIRNANOG_SESSION"] = session.Id,
            ["TIRNANOG_TOKEN"] = token ?? hub.Ptys.Last.Start.Environment["TIRNANOG_TOKEN"],
        };
        return CliRunner.HostFor(hub) with
        {
            GetVariable = environment.GetValueOrDefault,
            Input = new StringReader(stdin ?? string.Empty),
            InputRedirected = stdin is not null,
            StartService = () => throw new InvalidOperationException("signal darf den Dienst nie selbst starten."),
        };
    }

    [Fact]
    public async Task A_signal_from_inside_a_session_changes_its_state()
    {
        await using var hub = new HubFixture();
        var client = await hub.ConnectAsync();
        var session = await hub.CreateAsync(client);

        var (code, output, error) = await CliRunner.RunAsync(InSession(hub, session), "signal", "--event", "working");

        code.ShouldBe(ExitCode.Ok);
        output.ShouldBeEmpty();
        error.ShouldBeEmpty();
        (await client.GetSessionAsync(session.Id, Cancel)).State.ShouldBe(SessionState.Working);
    }

    [Fact]
    public async Task What_the_hook_writes_on_standard_input_travels_along()
    {
        await using var hub = new HubFixture();
        var client = await hub.ConnectAsync();
        var session = await hub.CreateAsync(client);

        await CliRunner.RunAsync(
            InSession(hub, session, stdin: """{"detail":"Freigabe für Bash","session":"cli-77"}"""), "signal", "--event", "blocked");

        var changed = await client.GetSessionAsync(session.Id, Cancel);
        changed.State.ShouldBe(SessionState.Blocked);
        changed.StateDetail.ShouldBe("Freigabe für Bash");
        changed.HarnessSessionId.ShouldBe("cli-77");
    }

    [Fact]
    public async Task Standard_input_that_is_not_json_is_left_out_and_the_signal_still_counts()
    {
        await using var hub = new HubFixture();
        var client = await hub.ConnectAsync();
        var session = await hub.CreateAsync(client);

        var (code, output, _) = await CliRunner.RunAsync(
            InSession(hub, session, stdin: "kein json"), "signal", "--event", "working");

        code.ShouldBe(ExitCode.Ok);
        output.ShouldBeEmpty();
        (await client.GetSessionAsync(session.Id, Cancel)).State.ShouldBe(SessionState.Working);
    }

    [Fact]
    public async Task A_wrong_token_changes_nothing_and_still_exits_with_zero()
    {
        await using var hub = new HubFixture();
        var client = await hub.ConnectAsync();
        var session = await hub.CreateAsync(client);

        var (code, output, error) = await CliRunner.RunAsync(
            InSession(hub, session, token: "falsch"), "signal", "--event", "working");

        code.ShouldBe(ExitCode.Ok);
        output.ShouldBeEmpty();
        error.ShouldBeEmpty();
        (await client.GetSessionAsync(session.Id, Cancel)).State.ShouldBe(SessionState.Starting);
    }

    [Theory]
    [InlineData("signal")]
    [InlineData("signal", "--event")]
    [InlineData("signal", "--unbekannt", "x")]
    public async Task A_wrong_call_is_silent_too(params string[] args)
    {
        await using var hub = new HubFixture();
        var session = await hub.CreateAsync(await hub.ConnectAsync());

        var (code, output, error) = await CliRunner.RunAsync(InSession(hub, session), args);

        code.ShouldBe(ExitCode.Ok);
        output.ShouldBeEmpty();
        error.ShouldBeEmpty();
    }

    [Fact]
    public async Task Outside_a_session_of_the_hub_nothing_is_reported()
    {
        await using var hub = new HubFixture();

        var (code, output, error) = await CliRunner.RunAsync(CliRunner.HostFor(hub), "signal", "--event", "working");

        code.ShouldBe(ExitCode.Ok);
        output.ShouldBeEmpty();
        error.ShouldBeEmpty();
    }

    [Fact]
    public async Task Without_a_service_the_hook_gives_up_quickly_and_never_starts_one()
    {
        var environment = new Dictionary<string, string?> { ["TIRNANOG_SESSION"] = "01JE0000000000000000000000", ["TIRNANOG_TOKEN"] = "x" };
        var host = CliRunner.HostWithoutService() with
        {
            GetVariable = environment.GetValueOrDefault,
            StartService = () => throw new InvalidOperationException("signal darf den Dienst nie selbst starten."),
        };
        var watch = Stopwatch.StartNew();

        var (code, output, error) = await CliRunner.RunAsync(host, "signal", "--event", "done");

        watch.Stop();
        code.ShouldBe(ExitCode.Ok);
        output.ShouldBeEmpty();
        error.ShouldBeEmpty();

        // Vertrag 0003: nach 500 ms gibt der Befehl auf. Die Schranke hier lässt Luft für eine volle CI-Maschine.
        watch.Elapsed.ShouldBeLessThan(TimeSpan.FromSeconds(3));
    }

    [Fact]
    public async Task A_hook_that_never_closes_standard_input_does_not_hang_the_cli()
    {
        await using var hub = new HubFixture();
        var session = await hub.CreateAsync(await hub.ConnectAsync());
        using var never = new BlockingReader();
        var host = InSession(hub, session) with { Input = never, InputRedirected = true, HookBudget = null };
        var watch = Stopwatch.StartNew();

        var (code, output, _) = await CliRunner.RunAsync(host, "signal", "--event", "working");

        watch.Stop();
        code.ShouldBe(ExitCode.Ok);
        output.ShouldBeEmpty();
        watch.Elapsed.ShouldBeLessThan(TimeSpan.FromSeconds(3));
    }

    /// <summary>Eine Standardeingabe, die offen bleibt, bis der Test endet.</summary>
    private sealed class BlockingReader : TextReader
    {
        private readonly ManualResetEventSlim _released = new();

        public override string ReadToEnd()
        {
            _released.Wait();
            return string.Empty;
        }

        protected override void Dispose(bool disposing)
        {
            _released.Set();
            base.Dispose(disposing);
        }
    }
}
