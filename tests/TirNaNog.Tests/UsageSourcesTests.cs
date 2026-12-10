using System.Text.Json;
using TirNaNog.Adapters;
using TirNaNog.Core;
using TirNaNog.Tests.Support;

namespace TirNaNog.Tests;

/// <summary>
/// Tests für die Deutung der Quellen je CLI gegen Vertrag 0005. Die Muster folgen dem, was die CLIs auf
/// diesem Rechner geschrieben haben (Codex, AGY) oder was ihre Dokumentation nennt (Claude Code); die Zahlen
/// sind erfunden. Die Adapter lesen hier keine Datei und starten nichts.
/// </summary>
public sealed class UsageSourcesTests
{
    private const string ClaudeStatusLine = """
        {"session_id":"7d3c","model":{"id":"claude-x","display_name":"X"},"workspace":{"current_dir":"C:\\projekt"},
         "rate_limits":{"five_hour":{"used_percentage":10.4,"resets_at":1797000000},
                        "seven_day":{"used_percentage":32,"resets_at":1797400000}}}
        """;

    private const string CodexLine =
        """{"timestamp":"2026-12-10T09:15:02.123Z","ordinal":41,"type":"event_msg","payload":{"type":"token_count","info":{"total_token_usage":{"input_tokens":1200}},"rate_limits":{"limit_id":"codex","limit_name":null,"primary":{"used_percent":12.0,"window_minutes":300,"resets_at":1797000000},"secondary":{"used_percent":41.0,"window_minutes":10080,"resets_at":1797400000},"credits":{"has_credits":false},"plan_type":"plus"}}}""";

    private const string AgyUsage = """
        {"status":"SUCCESS","command":{"name":"usage","data":{"groups":[
          {"name":"Gemini Pro","buckets":[
            {"id":"gp-weekly","window":"weekly","remaining_fraction":0.75,"reset_time":"2026-12-14T08:00:00Z"},
            {"id":"gp-5h","window":"5h","remaining_fraction":1}]},
          {"name":"Gemini Flash","buckets":[
            {"id":"gf-5h","window":"5h","remaining_fraction":0.4,"reset_time":"2026-12-10T15:00:00Z"}]}]}}}
        """;

    private static readonly StatusLineUsage Claude = (StatusLineUsage)new ClaudeAdapter(new FakeHost()).Usage!;

    private static readonly FileUsage Codex = (FileUsage)new CodexAdapter(new FakeHost()).Usage!;

    private static readonly CommandUsage Agy = (CommandUsage)new AgyAdapter(new FakeHost()).Usage!;

    private static JsonElement Json(string text)
    {
        using var document = JsonDocument.Parse(text);
        return document.RootElement.Clone();
    }

    private static string? None(string name) => null;

    [Fact]
    public void Each_cli_names_exactly_one_way_and_opencode_and_the_shell_name_none()
    {
        Claude.Origin.ShouldBe(UsageOrigin.StatusLine);
        Codex.Origin.ShouldBe(UsageOrigin.File);
        Agy.Origin.ShouldBe(UsageOrigin.Command);
        new OpenCodeAdapter(new FakeHost()).Usage.ShouldBeNull();
        new CliAdapter("generic", "PowerShell", "powershell", new FakeHost()).Usage.ShouldBeNull();
    }

    [Fact]
    public void Only_the_three_clis_with_a_source_claim_the_capability()
    {
        new ClaudeAdapter(new FakeHost()).Capabilities.Usage.ShouldBeTrue();
        new CodexAdapter(new FakeHost()).Capabilities.Usage.ShouldBeTrue();
        new AgyAdapter(new FakeHost()).Capabilities.Usage.ShouldBeTrue();
        new OpenCodeAdapter(new FakeHost()).Capabilities.Usage.ShouldBeFalse();
        new CliAdapter("generic", "PowerShell", "powershell", new FakeHost()).Capabilities.Usage.ShouldBeFalse();
    }

    // ---- Claude Code: Statuszeile ----

    [Fact]
    public void Claude_names_both_windows_in_its_status_line()
    {
        var reading = Claude.Read(Json(ClaudeStatusLine))!;

        reading.Windows.ShouldBe(
        [
            new UsageWindow("5h", 10.4, DateTimeOffset.FromUnixTimeSeconds(1_797_000_000)),
            new UsageWindow("week", 32, DateTimeOffset.FromUnixTimeSeconds(1_797_400_000)),
        ]);
        reading.Plan.ShouldBeNull();
        reading.AsOf.ShouldBeNull();
    }

    [Fact]
    public void A_window_claude_leaves_out_is_missing_and_the_other_counts()
    {
        var reading = Claude.Read(Json("""{"rate_limits":{"seven_day":{"used_percentage":5,"resets_at":1797400000}}}"""))!;

        reading.Windows.Select(w => w.Id).ShouldBe(["week"]);
    }

    [Fact]
    public void A_window_without_a_reset_time_still_counts()
    {
        var reading = Claude.Read(Json("""{"rate_limits":{"five_hour":{"used_percentage":5}}}"""))!;

        reading.Windows.ShouldBe([new UsageWindow("5h", 5)]);
    }

    [Theory]
    [InlineData("""{"model":{"id":"claude-x"}}""")]
    [InlineData("""{"rate_limits":null}""")]
    [InlineData("""{"rate_limits":{}}""")]
    [InlineData("""{"rate_limits":"viel"}""")]
    [InlineData("""{"rate_limits":{"five_hour":{"used_percentage":"zehn"}}}""")]
    [InlineData("""{"rate_limits":{"five_hour":{"resets_at":1797000000}}}""")]
    [InlineData("""[1,2,3]""")]
    public void A_status_line_without_usable_limits_gives_no_reading(string json)
    {
        Claude.Read(Json(json)).ShouldBeNull();
    }

    [Fact]
    public void No_status_line_at_all_gives_no_reading()
    {
        Claude.Read(null).ShouldBeNull();
    }

    [Fact]
    public void Claude_looks_for_a_status_line_of_the_user_in_the_home_folder_and_in_the_project()
    {
        Claude.SettingsFiles("heim", "projekt", None).ShouldBe(
        [
            Path.Combine("heim", ".claude", "settings.json"),
            Path.Combine("projekt", ".claude", "settings.json"),
            Path.Combine("projekt", ".claude", "settings.local.json"),
        ]);
    }

    [Fact]
    public void A_moved_config_folder_of_claude_is_respected()
    {
        Claude.SettingsFiles("heim", "projekt", name => name == "CLAUDE_CONFIG_DIR" ? "woanders" : null)[0]
            .ShouldBe(Path.Combine("woanders", "settings.json"));
    }

    [Theory]
    [InlineData("""{"statusLine":{"type":"command","command":"mein-skript"}}""", true)]
    [InlineData("""{"hooks":{}}""", false)]
    [InlineData("""{"statusLine":null}""", false)]
    [InlineData("""{"other":{"statusLine":{"type":"command"}}}""", false)]
    [InlineData("kein json", false)]
    [InlineData("", false)]
    public void A_settings_file_sets_a_status_line_only_with_that_key_at_the_top(string settings, bool expected)
    {
        Claude.HasStatusLine(settings).ShouldBe(expected);
    }

    [Fact]
    public void The_settings_of_a_launch_carry_the_status_line_of_the_hub_only_on_request()
    {
        var without = Json(ClaudeAdapter.Settings());
        var with = Json(ClaudeAdapter.Settings(statusLine: true));

        without.TryGetProperty("statusLine", out _).ShouldBeFalse();
        with.EnumerateObject().Select(p => p.Name).ShouldBe(["hooks", "statusLine"]);
        with.GetProperty("statusLine").GetProperty("type").GetString().ShouldBe("command");
        with.GetProperty("statusLine").GetProperty("command").GetString().ShouldBe("tirnanog statusline");
        with.GetProperty("hooks").GetRawText().ShouldBe(without.GetProperty("hooks").GetRawText());
    }

    [Fact]
    public void A_launch_writes_the_status_line_only_when_the_service_asks_for_it()
    {
        var adapter = new ClaudeAdapter(new FakeHost());

        var plain = adapter.BuildLaunch(Recording.Request()).Files.Single().Content;
        var asked = adapter.BuildLaunch(Recording.Request() with { StatusLine = true }).Files.Single().Content;

        plain.ShouldNotContain("statusLine");
        asked.ShouldContain("\"statusLine\"");
    }

    // ---- Codex: Sitzungsdateien ----

    [Fact]
    public void Codex_keeps_its_session_files_under_its_home_or_where_the_variable_says()
    {
        Codex.Pattern.ShouldBe("rollout-*.jsonl");
        Codex.TailBytes.ShouldBe(512 * 1024);
        Codex.Folder("heim", None).ShouldBe(Path.Combine("heim", ".codex", "sessions"));
        Codex.Folder("heim", name => name == "CODEX_HOME" ? "woanders" : null).ShouldBe(Path.Combine("woanders", "sessions"));
    }

    [Fact]
    public void Codex_names_both_windows_its_plan_and_the_time_of_the_line()
    {
        var reading = Codex.Read(CodexLine + "\n")!;

        reading.Windows.ShouldBe(
        [
            new UsageWindow("5h", 12, DateTimeOffset.FromUnixTimeSeconds(1_797_000_000)),
            new UsageWindow("week", 41, DateTimeOffset.FromUnixTimeSeconds(1_797_400_000)),
        ]);
        reading.Plan.ShouldBe("plus");
        reading.AsOf.ShouldBe(new DateTimeOffset(2026, 12, 10, 9, 15, 2, 123, TimeSpan.Zero));
    }

    [Fact]
    public void The_last_line_with_limits_counts_and_later_lines_without_them_do_not_hide_it()
    {
        var older = CodexLine.Replace("\"used_percent\":12.0", "\"used_percent\":3.0", StringComparison.Ordinal);
        var tail = string.Join(
            '\n',
            older,
            """{"timestamp":"2026-12-10T09:14:00Z","type":"response_item","payload":{"type":"message"}}""",
            CodexLine,
            """{"timestamp":"2026-12-10T09:16:00Z","type":"event_msg","payload":{"type":"token_count","info":null,"rate_limits":null}}""",
            """{"timestamp":"2026-12-10T09:16:01Z","type":"event_msg","payload":{"type":"agent_message","message":"\"token_count\""}}""",
            string.Empty);

        Codex.Read(tail)!.Windows[0].UsedPercent.ShouldBe(12);
    }

    [Fact]
    public void A_tail_that_starts_in_the_middle_of_a_line_is_read_from_the_next_whole_one()
    {
        var tail = CodexLine[200..] + "\r\n" + CodexLine + "\r\n";

        Codex.Read(tail)!.Windows.Count.ShouldBe(2);
    }

    [Fact]
    public void A_window_of_another_length_gets_its_minutes_as_a_name()
    {
        var line = CodexLine.Replace("\"window_minutes\":300", "\"window_minutes\":1440", StringComparison.Ordinal);

        Codex.Read(line)!.Windows.Select(w => w.Id).ShouldBe(["1440m", "week"]);
    }

    [Fact]
    public void A_window_codex_leaves_out_is_missing_and_the_other_counts()
    {
        var line = CodexLine.Replace("\"secondary\":{", "\"zweites\":{", StringComparison.Ordinal);

        Codex.Read(line)!.Windows.Select(w => w.Id).ShouldBe(["5h"]);
    }

    [Theory]
    [InlineData("")]
    [InlineData("\n\n")]
    [InlineData("kein json\n")]
    [InlineData("""{"type":"event_msg","payload":{"type":"token_count","rate_limits":{}}}""")]
    [InlineData("""{"type":"event_msg","payload":{"type":"token_count","rate_limits":{"primary":{"used_percent":5}}}}""")]
    [InlineData("""{"type":"event_msg","payload":{"type":"token_count","rate_limits":{"primary":{"used_percent":5,"window_minutes":0}}}}""")]
    [InlineData("""{"type":"turn_context","payload":{"type":"token_count","rate_limits":{"primary":{"used_percent":5,"window_minutes":300}}}}""")]
    public void A_file_without_usable_limits_gives_no_reading(string tail)
    {
        Codex.Read(tail).ShouldBeNull();
    }

    // ---- AGY: Auskunftsbefehl ----

    [Fact]
    public void Agy_is_asked_with_its_usage_command_and_gets_15_seconds()
    {
        Agy.Arguments.ShouldBe(["usage", "--json"]);
        Agy.Timeout.ShouldBe(TimeSpan.FromSeconds(15));
    }

    [Fact]
    public void Agy_names_a_window_per_group_and_what_remains_becomes_what_is_used()
    {
        var reading = Agy.Read(AgyUsage, out var problem)!;

        problem.ShouldBeNull();
        reading.Windows.ShouldBe(
        [
            new UsageWindow("week", 25, new DateTimeOffset(2026, 12, 14, 8, 0, 0, TimeSpan.Zero), "Gemini Pro"),
            new UsageWindow("5h", 0, null, "Gemini Pro"),
            new UsageWindow("5h", 60, new DateTimeOffset(2026, 12, 10, 15, 0, 0, TimeSpan.Zero), "Gemini Flash"),
        ]);
        reading.Plan.ShouldBeNull();
        reading.AsOf.ShouldBeNull();
    }

    [Fact]
    public void A_message_before_the_json_does_not_hide_it()
    {
        Agy.Read("Update verfügbar: 1.4.2\n" + AgyUsage, out _)!.Windows.Count.ShouldBe(3);
    }

    [Fact]
    public void A_bucket_without_a_fraction_is_missing_and_an_unknown_window_keeps_the_name_agy_gives()
    {
        const string output = """
            {"status":"SUCCESS","command":{"data":{"groups":[{"name":"Gemini Pro","buckets":[
              {"id":"gp-weekly","window":"weekly"},
              {"id":"gp-day","window":"daily","remaining_fraction":0.5},
              {"id":"gp-odd","remaining_fraction":1.5}]}]}}}
            """;

        Agy.Read(output, out _)!.Windows.ShouldBe(
        [
            new UsageWindow("daily", 50, null, "Gemini Pro"),
            new UsageWindow("gp-odd", 0, null, "Gemini Pro"),
        ]);
    }

    [Fact]
    public void A_failure_agy_reports_becomes_the_reason_without_any_address()
    {
        var reading = Agy.Read(
            """{"status":"ERROR","response":"Not signed in as jemand@example.com – run agy login.\nSecond line."}""", out var problem);

        reading.ShouldBeNull();
        problem.ShouldBe("Not signed in as <Adresse> – run agy login.");
    }

    [Fact]
    public void Output_that_is_no_json_becomes_the_reason_with_its_first_line_only()
    {
        Agy.Read("\n  Error: not logged in.\n  at main (agy.js:1)\n", out var problem).ShouldBeNull();

        problem.ShouldBe("Error: not logged in.");
    }

    [Fact]
    public void A_long_reason_is_cut_to_200_characters()
    {
        Agy.Read(new string('x', 500), out var problem).ShouldBeNull();

        problem.ShouldBe(new string('x', UsageSource.ProblemLimit) + "…");
    }

    [Theory]
    [InlineData("", "agy usage hat nichts ausgegeben.")]
    [InlineData("""{"status":"SUCCESS","command":{"data":{"groups":[]}}}""", "agy usage nennt kein Zeitfenster.")]
    [InlineData("""{"status":"SUCCESS"}""", "agy usage nennt kein Zeitfenster.")]
    [InlineData("""{"status":"FAILED"}""", "agy usage meldet FAILED.")]
    public void Output_without_windows_gives_no_reading_and_says_why(string output, string expected)
    {
        Agy.Read(output, out var problem).ShouldBeNull();

        problem.ShouldBe(expected);
    }

    [Fact]
    public void The_reason_from_foreign_output_carries_no_control_characters()
    {
        UsageSource.Trouble("\u001b[31mFehler\u001b[0m\u0007 bei x@y.z").ShouldBe("[31mFehler[0m bei <Adresse>");
        UsageSource.Trouble("   \n \n").ShouldBeNull();
        UsageSource.Trouble(null).ShouldBeNull();
    }
}
