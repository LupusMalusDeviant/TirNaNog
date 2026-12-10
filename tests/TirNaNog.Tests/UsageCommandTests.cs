using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using TirNaNog.Tests.Support;

namespace TirNaNog.Tests;

/// <summary>
/// Tests für den Befehl <c>usage</c> gegen Vertrag 0005. Der Dienst läuft mit Attrappen: was in den
/// Sitzungsdateien von Codex steht und was <c>agy usage --json</c> ausgibt, gibt der Test vor.
/// </summary>
public sealed partial class UsageCommandTests
{
    private const string AgyUsage = """
        {"status":"SUCCESS","command":{"name":"usage","data":{"groups":[
          {"name":"Gemini Pro","buckets":[
            {"id":"gp-weekly","window":"weekly","remaining_fraction":0.75,"reset_time":"2026-12-14T08:00:00Z"},
            {"id":"gp-5h","window":"5h","remaining_fraction":1}]}]}}}
        """;

    /// <summary>Die Zellen einer Zeile der Tabelle: getrennt durch mindestens zwei Leerzeichen.</summary>
    private static string[] Cells(string line) => Gap().Split(line.Trim());

    [GeneratedRegex(@"\s{2,}")]
    private static partial Regex Gap();

    private static string Local(DateTimeOffset time) => global::TirNaNog.Commands.Usage.Time(time);

    private static FakeHost Machine() => new FakeHost()
        .Install("claude", "2.1.340 (Claude Code)")
        .Install("codex", "codex-cli 0.130.0")
        .Install("opencode", "2.2.5")
        .Install("agy", "1.4.0")
        .Install("powershell", "5.1")
        .Answer("agy", "usage --json", AgyUsage);

    /// <summary>Eine Sitzungsdatei von Codex mit einem Stand von jetzt.</summary>
    private static void WriteRollout(HubFixture hub)
    {
        var now = hub.Time.GetUtcNow();
        var folder = Path.Combine(hub.Options.HomeDir, ".codex", "sessions", "2026", "12", "09");
        Directory.CreateDirectory(folder);
        var stamp = now.UtcDateTime.ToString("yyyy-MM-ddTHH:mm:ss.fffZ", CultureInfo.InvariantCulture);
        var primary = $"{{\"used_percent\":12.0,\"window_minutes\":300,\"resets_at\":{now.AddHours(2).ToUnixTimeSeconds()}}}";
        var secondary = $"{{\"used_percent\":41.5,\"window_minutes\":10080,\"resets_at\":{now.AddDays(3).ToUnixTimeSeconds()}}}";
        File.WriteAllText(
            Path.Combine(folder, "rollout-2026-12-09T10-00-00-a.jsonl"),
            $"{{\"timestamp\":\"{stamp}\",\"type\":\"event_msg\",\"payload\":{{\"type\":\"token_count\",\"rate_limits\":"
            + $"{{\"primary\":{primary},\"secondary\":{secondary},\"plan_type\":\"plus\"}}}}}}\n");
    }

    [Fact]
    public void The_help_names_both_commands()
    {
        Cli.Usage.ShouldContain("tirnanog usage [--refresh]");
        Cli.Usage.ShouldContain("tirnanog statusline");
        Cli.Usage.ShouldNotContain("Beschreibung folgt");
    }

    [Theory]
    [InlineData("usage", "zu-viel")]
    [InlineData("usage", "--unbekannt")]
    [InlineData("usage", "--refresh", "codex")]
    public async Task Wrong_calls_exit_with_usage_and_reach_no_service(params string[] args)
    {
        var (code, output, error) = await CliRunner.RunAsync(CliRunner.HostWithoutService(), args);

        code.ShouldBe(ExitCode.Usage);
        output.ShouldBeEmpty();
        error.ShouldStartWith("usage: ");
    }

    [Fact]
    public async Task Without_a_service_the_command_fails_and_says_how_to_start_one()
    {
        var (code, output, error) = await CliRunner.RunAsync(CliRunner.HostWithoutService(), "usage");

        code.ShouldBe(ExitCode.Failed);
        output.ShouldBeEmpty();
        error.ShouldContain("tirnanog serve");
    }

    [Fact]
    public async Task Without_refresh_the_command_shows_what_the_service_has_and_asks_nobody()
    {
        await using var hub = new HubFixture(host: Machine());

        var (code, output, _) = await CliRunner.RunAsync(CliRunner.HostFor(hub), "usage");

        code.ShouldBe(ExitCode.Ok);
        var lines = output.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        Cells(lines[0]).ShouldBe(["CLI", "TARIF", "FENSTER", "VERBRAUCHT", "ZURÜCK AB", "STAND"]);
        lines.Skip(1).Select(l => Cells(l)[0]).ShouldBe(["claude", "codex", "opencode", "agy", "signal"]);
        var agy = Cells(lines.Single(l => l.StartsWith("agy", StringComparison.Ordinal)));
        agy.Take(5).ShouldBe(["agy", "-", "-", "-", "-"]);
        agy[5].ShouldStartWith("unbekannt: Noch nicht gefragt");
        Cells(lines.Single(l => l.StartsWith("opencode", StringComparison.Ordinal)))
            .ShouldBe(["opencode", "-", "-", "-", "-", "OpenCode nennt kein Kontingent."]);
        lock (hub.Host.Queries)
        {
            hub.Host.Queries.ShouldNotContain(q => q.Arguments == "usage --json");
        }
    }

    [Fact]
    public async Task With_refresh_each_window_gets_a_row_with_its_share_its_reset_and_the_time_of_the_state()
    {
        await using var hub = new HubFixture(host: Machine());
        WriteRollout(hub);
        var now = hub.Time.GetUtcNow();

        var (code, output, _) = await CliRunner.RunAsync(CliRunner.HostFor(hub), "usage", "--refresh");

        code.ShouldBe(ExitCode.Ok);
        var lines = output.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        lines.Where(l => l.StartsWith("codex", StringComparison.Ordinal)).Select(Cells).ShouldBe(
        [
            ["codex", "plus", "5 h", "12,0 %", Local(now.AddHours(2)), Local(now)],
            ["codex", "plus", "Woche", "41,5 %", Local(now.AddDays(3)), Local(now)],
        ]);
        lines.Where(l => l.StartsWith("agy", StringComparison.Ordinal)).Select(Cells).ShouldBe(
        [
            ["agy", "-", "Gemini Pro · Woche", "25,0 %", Local(new DateTimeOffset(2026, 12, 14, 8, 0, 0, TimeSpan.Zero)), Local(now)],
            ["agy", "-", "Gemini Pro · 5 h", "0,0 %", "-", Local(now)],
        ]);
        Cells(lines.Single(l => l.StartsWith("claude", StringComparison.Ordinal)))[5].ShouldStartWith("unbekannt: Noch kein Stand");
    }

    [Fact]
    public async Task An_old_state_is_marked_as_old_with_the_time_it_is_from()
    {
        await using var hub = new HubFixture(host: Machine());
        WriteRollout(hub);
        var read = hub.Time.GetUtcNow();
        await CliRunner.RunAsync(CliRunner.HostFor(hub), "usage", "--refresh");
        hub.Time.Advance(TimeSpan.FromMinutes(20));

        var (_, output, _) = await CliRunner.RunAsync(CliRunner.HostFor(hub), "usage");

        var lines = output.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        Cells(lines.First(l => l.StartsWith("codex", StringComparison.Ordinal)))[5].ShouldBe($"alt, von {Local(read)}");
    }

    [Fact]
    public async Task Json_gives_the_raw_answer_of_the_service()
    {
        await using var hub = new HubFixture(host: Machine());

        var (code, output, _) = await CliRunner.RunAsync(CliRunner.HostFor(hub), "usage", "--refresh", "--json");

        code.ShouldBe(ExitCode.Ok);
        using var document = JsonDocument.Parse(output);
        var agy = document.RootElement.EnumerateArray().Single(r => r.GetProperty("harnessId").GetString() == "agy");
        agy.GetProperty("state").GetString().ShouldBe("fresh");
        agy.GetProperty("origin").GetString().ShouldBe("command");
        agy.GetProperty("windows").GetArrayLength().ShouldBe(2);
    }
}
