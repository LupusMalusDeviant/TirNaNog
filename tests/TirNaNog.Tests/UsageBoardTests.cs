using TirNaNog.App.Model;
using TirNaNog.Core;

namespace TirNaNog.Tests;

/// <summary>
/// Tests für das Modell der Verbrauchsleiste (Vertrag 0005, Oberfläche, gewählte Variante A): was auf einem
/// Feld steht, ab wann es hervorgehoben wird und was das Aufklappfeld zeigt. Die Zahlen kommen vom Dienst;
/// das Modell benennt sie nur.
/// </summary>
public sealed class UsageBoardTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 10, 9, 30, 0, TimeSpan.Zero);

    /// <summary>Eine Stunde vor UTC, ohne Sommerzeit: Uhrzeiten sind so auf jedem Rechner dieselben.</summary>
    private static readonly TimeZoneInfo Zone = TimeZoneInfo.CreateCustomTimeZone("test", TimeSpan.FromHours(1), "Test", "Test");

    private static readonly Dictionary<string, string> Names = new()
    {
        ["claude"] = "Claude Code",
        ["codex"] = "Codex",
        ["agy"] = "AGY",
        ["opencode"] = "OpenCode",
    };

    private static string? Name(string id) => Names.GetValueOrDefault(id);

    private static UsageReport Claude(double fiveHours = 10.4, double week = 32, UsageState state = UsageState.Fresh, DateTimeOffset? asOf = null) =>
        new(
            "claude",
            state,
            [new UsageWindow("5h", fiveHours, Now.AddHours(3)), new UsageWindow("week", week, Now.AddDays(4))],
            asOf ?? Now,
            UsageOrigin.StatusLine);

    private static UsageReport Agy() => new(
        "agy",
        UsageState.Fresh,
        [
            new UsageWindow("week", 99.3, Now.AddDays(5), "Gemini Models"),
            new UsageWindow("5h", 12.4, Now.AddHours(4), "Gemini Models"),
            new UsageWindow("week", 0, null, "Claude and GPT models"),
            new UsageWindow("5h", 0, null, "Claude and GPT models"),
        ],
        Now,
        UsageOrigin.Command);

    private static UsageReport Unknown(string id, UsageOrigin origin, string problem) =>
        new(id, UsageState.Unknown, [], Origin: origin, Problem: problem);

    private static UsageBoard Board(params UsageReport[] reports)
    {
        var board = new UsageBoard();
        board.Replace(reports);
        return board;
    }

    // ---- Stand ------------------------------------------------------------------------------------

    [Fact]
    public void A_change_replaces_the_report_of_its_cli_in_place_and_a_new_cli_comes_last()
    {
        var board = Board(Claude(), Agy());

        board.Apply(Claude(fiveHours: 55));
        board.Apply(Unknown("codex", UsageOrigin.File, "Noch nicht gelesen."));

        board.Meters(Name, Now, compact: false).Select(m => m.HarnessId).ShouldBe(["claude", "agy", "codex"]);
        board.Find("claude")!.Windows[0].UsedPercent.ShouldBe(55);
    }

    [Fact]
    public void A_new_list_replaces_everything_and_without_a_service_nothing_is_known()
    {
        var board = Board(Claude(), Agy());

        board.Replace([Agy()]);
        board.Count.ShouldBe(1);

        board.Clear();
        board.Meters(Name, Now, compact: false).ShouldBeEmpty();
        board.Detail("agy", Name, Now, Zone).ShouldBeNull();
    }

    // ---- Hervorheben ------------------------------------------------------------------------------

    [Theory]
    [InlineData(0, UsageLevel.Normal)]
    [InlineData(79.9, UsageLevel.Normal)]
    [InlineData(80, UsageLevel.Warn)]
    [InlineData(94.9, UsageLevel.Warn)]
    [InlineData(95, UsageLevel.Critical)]
    [InlineData(100, UsageLevel.Critical)]
    public void A_window_is_highlighted_from_80_and_from_95_percent(double percent, UsageLevel level)
    {
        UsageBoard.Level(percent).ShouldBe(level);
    }

    // ---- Leiste -----------------------------------------------------------------------------------

    [Fact]
    public void A_cli_with_two_windows_shows_both()
    {
        var meter = Board(Claude()).Meters(Name, Now, compact: false).Single();

        meter.Name.ShouldBe("Claude Code");
        meter.Text.ShouldBe("5 h 10 % · Woche 32 %");
        meter.Level.ShouldBe(UsageLevel.Normal);
        meter.Old.ShouldBeFalse();
        meter.Note.ShouldBeNull();
        meter.Known.ShouldBeTrue();
        meter.Spoken.ShouldBe("Verbrauch Claude Code: 5 h 10 %, Woche 32 %");
    }

    [Fact]
    public void When_it_is_tight_only_the_fullest_window_is_shown()
    {
        var meter = Board(Claude(fiveHours: 10, week: 32)).Meters(Name, Now, compact: true).Single();

        meter.Text.ShouldBe("Woche 32 %");
    }

    [Fact]
    public void A_cli_with_model_groups_shows_its_fullest_window_only_and_takes_its_colour()
    {
        var meter = Board(Agy()).Meters(Name, Now, compact: false).Single();

        meter.Text.ShouldBe("Woche 99 %");
        meter.Level.ShouldBe(UsageLevel.Critical);
        meter.Spoken.ShouldBe("Verbrauch AGY: Woche 99 %, fast aufgebraucht");
    }

    [Fact]
    public void The_colour_follows_the_fullest_window_even_when_both_are_shown()
    {
        var meter = Board(Claude(fiveHours: 85, week: 32)).Meters(Name, Now, compact: false).Single();

        meter.Text.ShouldBe("5 h 85 % · Woche 32 %");
        meter.Level.ShouldBe(UsageLevel.Warn);
        meter.Spoken.ShouldEndWith(", hoch");
    }

    [Fact]
    public void An_old_state_says_how_old_it_is_unless_it_is_tight()
    {
        var board = Board(Claude(state: UsageState.Stale, asOf: Now.AddMinutes(-17)));

        var wide = board.Meters(Name, Now, compact: false).Single();
        var tight = board.Meters(Name, Now, compact: true).Single();

        wide.Old.ShouldBeTrue();
        wide.Note.ShouldBe("17 min alt");
        wide.Spoken.ShouldBe("Verbrauch Claude Code: 5 h 10 %, Woche 32 %, 17 min alt");
        tight.Old.ShouldBeTrue();
        tight.Note.ShouldBeNull();
    }

    [Fact]
    public void A_cli_without_a_state_keeps_its_field_with_a_dash()
    {
        var meter = Board(Unknown("claude", UsageOrigin.StatusLine, "Noch kein Stand.")).Meters(Name, Now, compact: false).Single();

        meter.Text.ShouldBe("–");
        meter.Known.ShouldBeFalse();
        meter.Level.ShouldBe(UsageLevel.Normal);
        meter.Spoken.ShouldBe("Verbrauch Claude Code: kein Stand");
    }

    [Fact]
    public void A_cli_that_names_no_quota_gets_no_field_and_an_unknown_cli_goes_by_its_id()
    {
        var board = Board(
            UsageRules.Unsupported("opencode", "OpenCode"),
            Unknown("neu", UsageOrigin.Command, "Noch nicht gefragt."));

        board.Meters(Name, Now, compact: false).Select(m => m.Name).ShouldBe(["neu"]);
    }

    // ---- Aufklappfeld -----------------------------------------------------------------------------

    [Fact]
    public void The_detail_lists_each_window_with_its_share_and_its_reset()
    {
        var detail = Board(Claude()).Detail("claude", Name, Now, Zone)!;

        detail.Title.ShouldBe("Claude Code");
        detail.Plan.ShouldBeNull();
        detail.Stand.ShouldBe("Stand von 10:30 · aus der Statuszeile");
        detail.Problem.ShouldBeNull();
        var group = detail.Groups.Single();
        group.Name.ShouldBeNull();
        group.Bars.Select(b => (b.Label, b.Percent, b.Level, b.Reset)).ShouldBe(
        [
            ("5 h", "10 %", UsageLevel.Normal, "zurück 13:30"),
            ("Woche", "32 %", UsageLevel.Normal, "zurück Mo 10:30"),
        ]);
        group.Bars[0].Share.ShouldBe(0.104, 0.0001);
        group.Bars[1].Share.ShouldBe(0.32, 0.0001);
    }

    [Fact]
    public void Windows_of_a_model_group_stand_together_under_its_name()
    {
        var detail = Board(Agy()).Detail("agy", Name, Now, Zone)!;

        detail.Groups.Select(g => g.Name).ShouldBe(["Gemini Models", "Claude and GPT models"]);
        detail.Groups[0].Bars.Select(b => (b.Label, b.Percent, b.Level)).ShouldBe(
            [("Woche", "99 %", UsageLevel.Critical), ("5 h", "12 %", UsageLevel.Normal)]);
        detail.Groups[1].Bars.Select(b => b.Reset).ShouldBe(["unbenutzt", "unbenutzt"]);
        detail.Groups[1].Bars[0].Share.ShouldBe(0);
    }

    [Fact]
    public void A_window_without_a_reset_time_that_is_in_use_names_none()
    {
        UsageBoard.Reset(new UsageWindow("5h", 5), Now, Zone).ShouldBeEmpty();
        UsageBoard.Reset(new UsageWindow("5h", 0), Now, Zone).ShouldBe("unbenutzt");
    }

    [Fact]
    public void What_the_service_can_read_again_offers_that_and_the_status_line_says_why_not()
    {
        var board = Board(Claude(), Agy(), Unknown("codex", UsageOrigin.File, "Noch nicht gelesen."));

        var claude = board.Detail("claude", Name, Now, Zone)!;
        claude.CanRefresh.ShouldBeFalse();
        claude.Hint.ShouldNotBeNull().ShouldContain("mit jeder Antwort einer Abo-Sitzung");
        board.Detail("agy", Name, Now, Zone)!.CanRefresh.ShouldBeTrue();
        board.Detail("agy", Name, Now, Zone)!.Hint.ShouldBeNull();
        board.Detail("codex", Name, Now, Zone)!.CanRefresh.ShouldBeTrue();
    }

    [Fact]
    public void A_reason_from_the_service_stands_alone_without_the_hint_that_says_the_same()
    {
        var detail = Board(Unknown("claude", UsageOrigin.StatusLine, "Noch kein Stand: er kommt mit der ersten Antwort."))
            .Detail("claude", Name, Now, Zone)!;

        detail.CanRefresh.ShouldBeFalse();
        detail.Hint.ShouldBeNull();
        detail.Problem.ShouldNotBeNull();
    }

    [Fact]
    public void Without_a_state_the_detail_gives_the_reason_and_no_windows()
    {
        var detail = Board(Unknown("codex", UsageOrigin.File, "Codex hat noch keine Sitzungsdateien geschrieben."))
            .Detail("codex", Name, Now, Zone)!;

        detail.Stand.ShouldBe("kein Stand · aus den Sitzungsdateien");
        detail.Problem.ShouldBe("Codex hat noch keine Sitzungsdateien geschrieben.");
        detail.Groups.ShouldBeEmpty();
    }

    [Fact]
    public void An_old_state_is_named_as_old_with_its_time_and_keeps_a_reason_next_to_it()
    {
        var report = Claude(state: UsageState.Stale, asOf: Now.AddDays(-1)) with { Plan = "max", Problem = "Zuletzt nicht lesbar." };

        var detail = Board(report).Detail("claude", Name, Now, Zone)!;

        detail.Stand.ShouldBe("alt, von 09.12. 10:30 · aus der Statuszeile");
        detail.Plan.ShouldBe("max");
        detail.Problem.ShouldBe("Zuletzt nicht lesbar.");
    }

    [Fact]
    public void Every_detail_names_the_clis_that_have_no_quota()
    {
        var board = Board(Claude(), UsageRules.Unsupported("opencode", "OpenCode"));

        board.Detail("claude", Name, Now, Zone)!.Others.ShouldBe(["OpenCode nennt kein Kontingent."]);
        board.Detail("gibt-es-nicht", Name, Now, Zone).ShouldBeNull();
    }

    // ---- Zeiten -----------------------------------------------------------------------------------

    [Fact]
    public void A_time_is_as_short_as_it_can_be_without_being_ambiguous()
    {
        // Jetzt ist Donnerstag, 10:30 in der Zeit des Rechners.
        UsageBoard.Time(Now.AddHours(4), Now, Zone).ShouldBe("14:30");
        UsageBoard.Time(Now.AddHours(14), Now, Zone).ShouldBe("Fr 00:30");
        UsageBoard.Time(Now.AddDays(6), Now, Zone).ShouldBe("Mi 10:30");
        UsageBoard.Time(Now.AddDays(7), Now, Zone).ShouldBe("17.12. 10:30");
        UsageBoard.Time(Now.AddDays(-1), Now, Zone).ShouldBe("09.12. 10:30");
    }

    [Fact]
    public void Midnight_in_the_time_of_the_machine_decides_what_today_is()
    {
        // 22:45 UTC ist 23:45 hier; 23:15 UTC ist schon der nächste Tag.
        var late = new DateTimeOffset(2026, 12, 10, 22, 45, 0, TimeSpan.Zero);

        UsageBoard.Time(late, late, Zone).ShouldBe("23:45");
        UsageBoard.Time(late.AddMinutes(30), late, Zone).ShouldBe("Fr 00:15");
    }
}
