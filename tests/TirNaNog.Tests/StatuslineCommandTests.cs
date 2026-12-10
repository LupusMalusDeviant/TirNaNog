using System.Diagnostics;
using TirNaNog.Core;
using TirNaNog.Tests.Support;

namespace TirNaNog.Tests;

/// <summary>
/// Tests für tirnanog statusline (Vertrag 0005, Regel 3): Claude Code ruft den Befehl bei jedem Zug. Was
/// auch geschieht: Exit 0, nichts auf der Fehlerausgabe, und er startet den Dienst nie selbst.
/// </summary>
public sealed class StatuslineCommandTests
{
    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    /// <summary>Was Claude Code der Statuszeile reicht, mit Fenstern, die von jetzt an noch laufen.</summary>
    private static string Input(HubFixture hub, string fiveHours = "9.6", string week = "32") =>
        "{\"session_id\":\"7d3c\",\"model\":{\"id\":\"claude-x\"},\"rate_limits\":{"
        + $"\"five_hour\":{{\"used_percentage\":{fiveHours},\"resets_at\":{hub.Time.GetUtcNow().AddHours(3).ToUnixTimeSeconds()}}},"
        + $"\"seven_day\":{{\"used_percentage\":{week},\"resets_at\":{hub.Time.GetUtcNow().AddDays(4).ToUnixTimeSeconds()}}}}}}}";

    /// <summary>Die Umgebung, wie eine Sitzung des Hubs sie hat: Kennung und Zufallswert als Variablen.</summary>
    private static CliHost InSession(HubFixture hub, Session session, string? stdin, string? token = null)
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
            StartService = () => throw new InvalidOperationException("statusline darf den Dienst nie selbst starten."),
        };
    }

    [Fact]
    public async Task Inside_a_subscription_session_the_limits_reach_the_service_and_come_back_as_one_line()
    {
        await using var hub = new HubFixture();
        var client = await hub.ConnectAsync();
        var session = await hub.CreateAsync(client, "claude-abo");

        var (code, output, error) = await CliRunner.RunAsync(InSession(hub, session, Input(hub)), "statusline");

        code.ShouldBe(ExitCode.Ok);
        error.ShouldBeEmpty();
        output.ShouldBe("5 h 10 % · Woche 32 %" + Environment.NewLine);
        var claude = (await client.ListUsageAsync(Cancel)).Single(r => r.HarnessId == "claude");
        claude.State.ShouldBe(UsageState.Fresh);
        claude.Windows.Select(w => w.UsedPercent).ShouldBe([9.6, 32]);
    }

    [Fact]
    public async Task Without_limits_in_the_input_the_line_shows_the_last_state_the_service_has()
    {
        await using var hub = new HubFixture();
        var client = await hub.ConnectAsync();
        var session = await hub.CreateAsync(client, "claude-abo");
        await CliRunner.RunAsync(InSession(hub, session, Input(hub)), "statusline");

        var (code, output, _) = await CliRunner.RunAsync(
            InSession(hub, session, """{"session_id":"7d3c","model":{"id":"claude-x"}}"""), "statusline");

        code.ShouldBe(ExitCode.Ok);
        output.ShouldBe("5 h 10 % · Woche 32 %" + Environment.NewLine);
    }

    [Theory]
    [InlineData("""{"session_id":"7d3c","model":{"id":"claude-x"}}""")]
    [InlineData("kein json")]
    [InlineData("")]
    [InlineData(null)]
    public async Task Before_the_first_limits_nothing_is_written(string? stdin)
    {
        await using var hub = new HubFixture();
        var client = await hub.ConnectAsync();
        var session = await hub.CreateAsync(client, "claude-abo");

        var (code, output, error) = await CliRunner.RunAsync(InSession(hub, session, stdin), "statusline");

        code.ShouldBe(ExitCode.Ok);
        output.ShouldBeEmpty();
        error.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_wrong_token_hands_nothing_to_the_service_and_still_exits_with_zero()
    {
        await using var hub = new HubFixture();
        var client = await hub.ConnectAsync();
        var session = await hub.CreateAsync(client, "claude-abo");

        var (code, output, error) = await CliRunner.RunAsync(
            InSession(hub, session, Input(hub), token: "falsch"), "statusline");

        code.ShouldBe(ExitCode.Ok);
        output.ShouldBeEmpty();
        error.ShouldBeEmpty();
        (await client.ListUsageAsync(Cancel)).Single(r => r.HarnessId == "claude").State.ShouldBe(UsageState.Unknown);
    }

    [Fact]
    public async Task Outside_a_session_of_the_hub_nothing_happens()
    {
        var host = CliRunner.HostWithoutService() with
        {
            Input = new StringReader("{}"),
            InputRedirected = true,
            StartService = () => throw new InvalidOperationException("statusline darf den Dienst nie selbst starten."),
        };

        var (code, output, error) = await CliRunner.RunAsync(host, "statusline");

        code.ShouldBe(ExitCode.Ok);
        output.ShouldBeEmpty();
        error.ShouldBeEmpty();
    }

    [Fact]
    public async Task Without_a_service_the_line_stays_empty_within_the_time_limit_and_no_service_is_started()
    {
        var environment = new Dictionary<string, string?> { ["TIRNANOG_SESSION"] = "01JE0000000000ABCDEFGHJKMN", ["TIRNANOG_TOKEN"] = "zufall" };
        var host = CliRunner.HostWithoutService() with
        {
            GetVariable = environment.GetValueOrDefault,
            Input = new StringReader("{}"),
            InputRedirected = true,
            StartService = () => throw new InvalidOperationException("statusline darf den Dienst nie selbst starten."),
        };
        var watch = Stopwatch.StartNew();

        var (code, output, error) = await CliRunner.RunAsync(host, "statusline");

        code.ShouldBe(ExitCode.Ok);
        output.ShouldBeEmpty();
        error.ShouldBeEmpty();
        watch.Elapsed.ShouldBeLessThan(TimeSpan.FromSeconds(3));
    }

    [Fact]
    public async Task Extra_arguments_do_not_make_the_status_line_fail()
    {
        var (code, output, error) = await CliRunner.RunAsync(CliRunner.HostWithoutService(), "statusline", "zu-viel", "--unbekannt");

        code.ShouldBe(ExitCode.Ok);
        output.ShouldBeEmpty();
        error.ShouldBeEmpty();
    }
}
