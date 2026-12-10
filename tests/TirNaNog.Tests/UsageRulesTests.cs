using TirNaNog.Core;

namespace TirNaNog.Tests;

/// <summary>
/// Tests für UsageRules gegen Vertrag 0005 (Regeln 2, 6 und 9). Ein Test prüft genau ein Verhalten, und sein
/// Name sagt, welches.
/// </summary>
public sealed class UsageRulesTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 10, 12, 0, 0, TimeSpan.Zero);

    private static UsageReading Reading(DateTimeOffset? asOf, params UsageWindow[] windows) => new(windows, "pro", asOf);

    [Theory]
    [InlineData(300, "5h")]
    [InlineData(10080, "week")]
    [InlineData(1440, "1440m")]
    [InlineData(60, "60m")]
    public void A_window_is_named_after_its_length(int minutes, string id)
    {
        UsageRules.WindowId(minutes).ShouldBe(id);
    }

    [Theory]
    [InlineData(10.04, 10.0)]
    [InlineData(10.05, 10.1)]
    [InlineData(99.96, 100.0)]
    [InlineData(-3.0, 0.0)]
    [InlineData(250.0, 100.0)]
    public void A_percentage_keeps_one_decimal_and_stays_between_0_and_100(double given, double expected)
    {
        UsageRules.Window("5h", given)!.UsedPercent.ShouldBe(expected);
    }

    [Fact]
    public void Without_a_usable_number_there_is_no_window()
    {
        UsageRules.Window("5h", null).ShouldBeNull();
        UsageRules.Window("5h", double.NaN).ShouldBeNull();
        UsageRules.Window("5h", double.PositiveInfinity).ShouldBeNull();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  ")]
    [InlineData("\u001b\u0007")]
    public void Without_a_name_there_is_no_window(string? id)
    {
        UsageRules.Window(id, 10).ShouldBeNull();
    }

    [Fact]
    public void A_name_from_a_foreign_source_loses_control_characters_and_excess_length()
    {
        UsageRules.Name("  Gemini\u001b[31m Pro\r\n ").ShouldBe("Gemini[31m Pro");
        UsageRules.Name(new string('x', 200))!.Length.ShouldBe(UsageRules.MaxNameLength);
        UsageRules.Name(null).ShouldBeNull();
    }

    [Fact]
    public void Unix_seconds_become_a_time_and_nonsense_becomes_none()
    {
        UsageRules.FromUnixSeconds(1_797_000_000).ShouldBe(DateTimeOffset.FromUnixTimeSeconds(1_797_000_000));
        UsageRules.FromUnixSeconds(1_797_000_000.9).ShouldBe(DateTimeOffset.FromUnixTimeSeconds(1_797_000_000));
        UsageRules.FromUnixSeconds(null).ShouldBeNull();
        UsageRules.FromUnixSeconds(0).ShouldBeNull();
        UsageRules.FromUnixSeconds(-5).ShouldBeNull();
        UsageRules.FromUnixSeconds(double.NaN).ShouldBeNull();
        UsageRules.FromUnixSeconds(1e18).ShouldBeNull();
    }

    [Fact]
    public void Nothing_read_yet_is_unknown_with_the_reason_given()
    {
        var report = UsageRules.Current("codex", UsageOrigin.File, null, Now, "Noch nicht gelesen.", Now);

        report.State.ShouldBe(UsageState.Unknown);
        report.Windows.ShouldBeEmpty();
        report.AsOf.ShouldBeNull();
        report.Origin.ShouldBe(UsageOrigin.File);
        report.Problem.ShouldBe("Noch nicht gelesen.");
    }

    [Fact]
    public void A_reading_younger_than_15_minutes_is_fresh()
    {
        var asOf = Now - TimeSpan.FromMinutes(14) - TimeSpan.FromSeconds(59);

        var report = UsageRules.Current(
            "codex", UsageOrigin.File, Reading(asOf, new UsageWindow("5h", 10, Now.AddHours(1))), Now, null, Now);

        report.State.ShouldBe(UsageState.Fresh);
        report.AsOf.ShouldBe(asOf);
        report.Plan.ShouldBe("pro");
        report.Problem.ShouldBeNull();
    }

    [Fact]
    public void From_15_minutes_on_a_reading_is_stale_and_keeps_its_numbers_and_its_time()
    {
        var asOf = Now - UsageRules.StaleAfter;
        var window = new UsageWindow("week", 32.5, Now.AddDays(2));

        var report = UsageRules.Current("codex", UsageOrigin.File, Reading(asOf, window), Now, null, Now);

        report.State.ShouldBe(UsageState.Stale);
        report.AsOf.ShouldBe(asOf);
        report.Windows.ShouldBe([window]);
    }

    [Fact]
    public void A_source_without_a_time_of_its_own_counts_from_the_moment_of_reading()
    {
        var readAt = Now - TimeSpan.FromMinutes(20);

        var report = UsageRules.Current(
            "agy", UsageOrigin.Command, Reading(null, new UsageWindow("5h", 10)), readAt, null, Now);

        report.AsOf.ShouldBe(readAt);
        report.State.ShouldBe(UsageState.Stale);
    }

    [Fact]
    public void An_expired_window_is_dropped_and_the_others_stay()
    {
        var gone = new UsageWindow("5h", 80, Now.AddMinutes(-1));
        var kept = new UsageWindow("week", 32, Now.AddDays(1));

        var report = UsageRules.Current("claude", UsageOrigin.StatusLine, Reading(Now, gone, kept), Now, null, Now);

        report.Windows.ShouldBe([kept]);
        report.State.ShouldBe(UsageState.Fresh);
    }

    [Fact]
    public void A_window_that_resets_this_very_moment_is_already_gone()
    {
        var report = UsageRules.Current(
            "claude", UsageOrigin.StatusLine, Reading(Now, new UsageWindow("5h", 80, Now)), Now, null, Now);

        report.Windows.ShouldBeEmpty();
    }

    [Fact]
    public void A_window_without_a_reset_time_never_expires()
    {
        var window = new UsageWindow("5h", 0);

        var report = UsageRules.Current(
            "agy", UsageOrigin.Command, Reading(Now, window), Now, null, Now.AddMinutes(5));

        report.Windows.ShouldBe([window]);
    }

    [Fact]
    public void With_all_windows_expired_the_state_is_unknown_and_says_why()
    {
        var report = UsageRules.Current(
            "claude", UsageOrigin.StatusLine, Reading(Now.AddHours(-6), new UsageWindow("5h", 80, Now.AddHours(-1))), Now, null, Now);

        report.State.ShouldBe(UsageState.Unknown);
        report.Windows.ShouldBeEmpty();
        report.AsOf.ShouldBeNull();
        report.Problem.ShouldBe(UsageRules.Expired);
        report.Plan.ShouldBe("pro");
    }

    [Fact]
    public void A_failed_reading_stands_next_to_the_older_numbers()
    {
        var report = UsageRules.Current(
            "agy", UsageOrigin.Command, Reading(Now, new UsageWindow("5h", 10)), Now, "agy usage hat nicht geantwortet.", Now);

        report.State.ShouldBe(UsageState.Fresh);
        report.Windows.Count.ShouldBe(1);
        report.Problem.ShouldBe("agy usage hat nicht geantwortet.");
    }

    [Fact]
    public void A_cli_without_a_quota_is_unsupported_and_says_so()
    {
        var report = UsageRules.Unsupported("opencode", "OpenCode");

        report.State.ShouldBe(UsageState.Unsupported);
        report.Origin.ShouldBeNull();
        report.Windows.ShouldBeEmpty();
        report.Problem.ShouldBe("OpenCode nennt kein Kontingent.");
    }

    [Fact]
    public void The_line_names_each_window_with_a_whole_percentage()
    {
        UsageRules.Line([new UsageWindow("5h", 9.5), new UsageWindow("week", 32.4)]).ShouldBe("5 h 10 % · Woche 32 %");
        UsageRules.Line([new UsageWindow("1440m", 3)]).ShouldBe("1440m 3 %");
        UsageRules.Line([]).ShouldBeEmpty();
    }
}
