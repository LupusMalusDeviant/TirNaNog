using TirNaNog.App.Model;
using TirNaNog.Core;

namespace TirNaNog.Tests;

/// <summary>
/// Tests für das Modell der Ansicht „CLIs" (Vertrag 0008, Oberfläche, V8 Variante A): die Liste in ihren
/// Gruppen, wie eine CLI und ihr Stand heißen, was sich an ihr tun lässt und wie die Karte einen Plan zeigt.
/// </summary>
public sealed class CliBoardTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 12, 10, 0, 0, TimeSpan.Zero);

    private static readonly HarnessCapabilities Everything = new(Signals: true, Resume: true, Usage: true, Skills: true, Mcp: true);

    private static readonly HarnessCapabilities Nothing = new(Signals: false, Resume: false, Usage: false);

    private static Harness Cli(
        string id = "codex",
        string? name = null,
        HarnessOrigin origin = HarnessOrigin.BuiltIn,
        bool installed = true,
        bool enabled = true,
        string? version = "0.177.1",
        string? way = MaintenanceWays.Npm,
        string? latest = null,
        DateTimeOffset? checkedAt = null,
        string? problem = null,
        string? homepage = null,
        HarnessCapabilities? can = null,
        params HarnessWay[] ways) =>
        new(id, name ?? id, installed, version, installed ? $@"C:\Programme\{id}\{id}.cmd" : null, can ?? Everything)
        {
            Origin = origin,
            Enabled = enabled,
            Way = way,
            Ways = ways,
            Latest = latest,
            LatestCheckedAt = checkedAt,
            Problem = problem,
            Homepage = homepage,
        };

    private static MaintenancePlan Plan(
        MaintenanceAction action = MaintenanceAction.Update,
        string? way = MaintenanceWays.Npm,
        IReadOnlyList<string>? command = null,
        string? blocked = null,
        string? manual = null,
        IReadOnlyList<string>? sessions = null,
        IReadOnlyList<string>? stays = null) =>
        new("codex", action, way, command, blocked, manual, sessions ?? [], stays ?? []);

    // ---- Stand ------------------------------------------------------------------------------------

    [Fact]
    public void The_list_has_three_groups_and_a_terminal_without_a_cli_is_not_in_it()
    {
        var board = new CliBoard();
        board.Replace(
        [
            Cli("zeta", origin: HarnessOrigin.Own),
            Cli("claude"),
            Cli("qwen", name: "Qwen Code", origin: HarnessOrigin.Catalog),
            Cli("generic"),
            Cli("codex"),
            Cli("gemini", name: "Gemini CLI", origin: HarnessOrigin.Catalog),
            Cli("alpha", origin: HarnessOrigin.Own),
        ]);

        board.Ordered().Select(h => h.Id).ShouldBe(["claude", "codex", "gemini", "qwen", "alpha", "zeta"]);
        board.Ordered().Select(h => CliText.Group(h.Origin)).Distinct().ShouldBe(["Eingebaut", "Katalog", "Eigene"]);
        board.Count.ShouldBe(6);
        board.Find("generic").ShouldBeNull();
    }

    [Fact]
    public void A_single_answer_replaces_its_cli_and_a_removal_takes_it_away()
    {
        var board = new CliBoard();
        board.Replace([Cli("claude"), Cli("codex")]);

        board.Apply(Cli("codex", enabled: false));
        board.Apply(Cli("probe", origin: HarnessOrigin.Own));
        board.Apply(Cli("generic"));
        board.Remove("claude");

        board.Ordered().Select(h => h.Id).ShouldBe(["codex", "probe"]);
        board.Find("codex")!.Enabled.ShouldBeFalse();
    }

    [Fact]
    public void The_selection_stays_while_its_cli_exists_and_falls_to_the_first_otherwise()
    {
        var board = new CliBoard();
        board.Selection(null).ShouldBeNull();
        board.Replace([Cli("claude"), Cli("codex")]);

        board.Selection("codex").ShouldBe("codex");
        board.Selection("weg").ShouldBe("claude");
        board.Selection(null).ShouldBe("claude");
    }

    // ---- Die Zeile der Liste ----------------------------------------------------------------------

    [Fact]
    public void An_installed_cli_is_on_with_its_version()
    {
        var line = CliText.Line(Cli(version: "2.2.5"));

        line.State.ShouldBe("an");
        line.Line.ShouldBe("2.2.5");
        line.Tone.ShouldBe(Tone.Done);
        line.Spoken.ShouldBe("codex, an, 2.2.5");
    }

    [Fact]
    public void A_cli_that_was_checked_and_is_the_newest_says_so()
    {
        CliText.Line(Cli(version: "2.1.345", latest: "2.1.345")).Line.ShouldBe("2.1.345 · aktuell");
    }

    [Fact]
    public void A_known_update_stands_in_front_of_the_installed_version()
    {
        var line = CliText.Line(Cli(version: "0.177.1", latest: "0.178.0"));

        line.State.ShouldBe("Update 0.178.0");
        line.Line.ShouldBe("0.177.1");
        line.Tone.ShouldBe(Tone.Blocked);
    }

    [Fact]
    public void A_cli_that_is_not_installed_says_only_that()
    {
        var line = CliText.Line(Cli(installed: false, version: null));

        line.State.ShouldBe("nicht installiert");
        line.Line.ShouldBeEmpty();
        line.Tone.ShouldBe(Tone.Idle);
        line.Spoken.ShouldBe("codex, nicht installiert");
    }

    [Fact]
    public void A_switched_off_cli_is_off_whatever_else_is_known()
    {
        var line = CliText.Line(Cli(enabled: false, version: "0.9.2", latest: "1.0.0"));

        line.State.ShouldBe("aus");
        line.Line.ShouldBe("0.9.2");
        line.Tone.ShouldBe(Tone.Idle);
    }

    [Fact]
    public void A_description_the_hub_does_not_use_is_marked_invalid()
    {
        var line = CliText.Line(Cli(origin: HarnessOrigin.Own, problem: "program: fehlt.", installed: false, version: null));

        line.State.ShouldBe("ungültig");
        line.Tone.ShouldBe(Tone.Failed);
    }

    [Fact]
    public void The_count_names_updates_only_when_there_are_some()
    {
        CliText.Count([Cli("a"), Cli("b")]).ShouldBe("2");
        CliText.Count([Cli("a", latest: "9.0.0"), Cli("b")]).ShouldBe("2 · 1 Update");
        CliText.Count([Cli("a", latest: "9.0.0"), Cli("b", latest: "9.0.0"), Cli("c")]).ShouldBe("3 · 2 Updates");
    }

    [Fact]
    public void An_update_needs_an_installed_cli_with_a_version_that_differs()
    {
        CliText.HasUpdate(Cli(version: "1.0.0", latest: "1.0.1")).ShouldBeTrue();
        CliText.HasUpdate(Cli(version: "1.0.0", latest: "1.0.0")).ShouldBeFalse();
        CliText.HasUpdate(Cli(version: "1.0.0", latest: null)).ShouldBeFalse();
        CliText.HasUpdate(Cli(installed: false, version: null, latest: "1.0.1")).ShouldBeFalse();
        CliText.HasUpdate(Cli(version: null, latest: "1.0.1")).ShouldBeFalse();
    }

    // ---- Der Kopf ---------------------------------------------------------------------------------

    [Fact]
    public void The_path_line_says_why_there_is_no_path()
    {
        CliText.Path(Cli()).ShouldBe(@"C:\Programme\codex\codex.cmd");
        CliText.Path(Cli(installed: false)).ShouldBe("auf diesem Rechner nicht gefunden");
        CliText.Path(Cli(installed: false, enabled: false)).ShouldBe("abgeschaltet: der Hub sucht sie nicht");
    }

    [Fact]
    public void A_built_in_cli_carries_origin_version_way_and_the_subscription()
    {
        var chips = CliText.Chips(Cli(version: "0.177.1", way: MaintenanceWays.Npm));

        chips.Select(c => c.Text).ShouldBe(["eingebaut", "Fassung 0.177.1", "Weg: npm", "Abo"]);
        chips[^1].Key.ShouldBe("Abo");
    }

    [Theory]
    [InlineData("claude", "Abo")]
    [InlineData("codex", "Abo")]
    [InlineData("agy", "Abo")]
    [InlineData("opencode", "eigene Anmeldung")]
    public void Only_a_cli_of_a_provider_carries_the_subscription(string id, string chip)
    {
        // Vertrag 0008, N92: OpenCode ist eingebaut, gehört aber zu keinem Anbieter mit Abo.
        var chips = CliText.Chips(Cli(id: id));

        chips[0].Text.ShouldBe("eingebaut");
        chips[^1].Text.ShouldBe(chip);
        chips.Count(c => c.Key == "Abo").ShouldBe(chip == "Abo" ? 1 : 0);
    }

    [Fact]
    public void A_known_update_and_a_current_version_are_marked_in_their_colours()
    {
        var update = CliText.Chips(Cli(version: "0.177.1", latest: "0.178.0"));
        var current = CliText.Chips(Cli(version: "0.177.1", latest: "0.177.1"));

        update.Single(c => c.Text == "neu: 0.178.0").Key.ShouldBe("Netz");
        current.Single(c => c.Text == "aktuell").Key.ShouldBe("Lokal");
    }

    [Theory]
    [InlineData(HarnessOrigin.Catalog, "Katalog")]
    [InlineData(HarnessOrigin.Own, "eigen")]
    public void A_described_cli_signs_in_itself_and_never_looks_like_a_subscription(HarnessOrigin origin, string word)
    {
        var chips = CliText.Chips(Cli("probe", origin: origin, way: null));

        chips[0].Text.ShouldBe(word);
        chips.ShouldContain(c => c.Text == "Weg: unbekannt");
        chips[^1].ShouldBe(new CliChip("eigene Anmeldung", "Netz"));
        chips.ShouldNotContain(c => c.Key == "Abo");
    }

    [Fact]
    public void A_cli_that_is_missing_or_off_says_so_and_names_no_way()
    {
        CliText.Chips(Cli(installed: false, version: null)).Select(c => c.Text).ShouldBe(["eingebaut", "nicht installiert", "Abo"]);
        CliText.Chips(Cli(installed: false, enabled: false, version: null)).Select(c => c.Text).ShouldBe(["eingebaut", "abgeschaltet", "Abo"]);
    }

    [Fact]
    public void An_invalid_description_carries_only_origin_and_the_warning()
    {
        CliText.Chips(Cli(origin: HarnessOrigin.Own, problem: "id: fehlt."))
            .ShouldBe([new CliChip("eigen"), new CliChip("Beschreibung ungültig", "Netz")]);
    }

    [Theory]
    [InlineData(null, "unbekannt")]
    [InlineData("", "unbekannt")]
    [InlineData("eigen", "eigener Befehl")]
    [InlineData("npm", "npm")]
    [InlineData("winget", "winget")]
    public void A_way_is_named_as_one_says_it(string? way, string expected)
    {
        CliText.Way(way).ShouldBe(expected);
    }

    // ---- Handgriffe -------------------------------------------------------------------------------

    [Fact]
    public void An_installed_cli_can_be_updated_removed_and_asked_about_updates()
    {
        var actions = CliText.Actions(Cli(way: MaintenanceWays.Winget));

        actions.CanInstall.ShouldBeFalse();
        actions.CanUpdate.ShouldBeTrue();
        actions.CanRemove.ShouldBeTrue();
        actions.CanCheck.ShouldBeTrue();
        actions.CheckBlock.ShouldBeNull();
        actions.UpdateIsMain.ShouldBeFalse();
        actions.CanForget.ShouldBeFalse();
        actions.CanSwitch.ShouldBeTrue();
    }

    [Fact]
    public void A_known_update_makes_updating_the_main_action()
    {
        CliText.Actions(Cli(latest: "9.0.0")).UpdateIsMain.ShouldBeTrue();
    }

    [Fact]
    public void A_missing_cli_can_only_be_installed()
    {
        var actions = CliText.Actions(Cli(installed: false, version: null, way: null));

        actions.CanInstall.ShouldBeTrue();
        actions.CanUpdate.ShouldBeFalse();
        actions.CanRemove.ShouldBeFalse();
        actions.CanCheck.ShouldBeFalse();
        actions.CheckBlock.ShouldBe("Nachsehen geht erst, wenn die CLI installiert ist.");
    }

    [Fact]
    public void A_switched_off_cli_offers_only_the_switch()
    {
        // Abgeschaltet meldet der Dienst sie als nicht gefunden und lehnt jeden Plan ab (Regel 14, N28):
        // „Installieren" für einen abgeschalteten Codex wäre ein Knopf, der nur absagt.
        var actions = CliText.Actions(Cli(installed: false, enabled: false, version: null, way: null));

        actions.CanInstall.ShouldBeFalse();
        actions.CanUpdate.ShouldBeFalse();
        actions.CanRemove.ShouldBeFalse();
        actions.CanCheck.ShouldBeFalse();
        actions.CheckBlock.ShouldBe("Eine abgeschaltete CLI fragt der Hub nicht.");
        actions.CanSwitch.ShouldBeTrue();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("eigen")]
    public void Without_a_package_manager_there_is_nothing_to_ask(string? way)
    {
        var actions = CliText.Actions(Cli(way: way));

        actions.CanCheck.ShouldBeFalse();
        actions.CheckBlock.ShouldBe("Für diesen Weg gibt es keine Auskunft: „Aktualisieren“ sagt selbst, ob es etwas gab.");
        actions.CanUpdate.ShouldBeTrue();
    }

    [Fact]
    public void A_switched_off_cli_is_not_asked()
    {
        var actions = CliText.Actions(Cli(enabled: false));

        actions.CanCheck.ShouldBeFalse();
        actions.CheckBlock.ShouldBe("Eine abgeschaltete CLI fragt der Hub nicht.");
        actions.CanSwitch.ShouldBeTrue();
    }

    [Fact]
    public void Only_an_own_description_can_be_forgotten()
    {
        CliText.Actions(Cli(origin: HarnessOrigin.Own)).CanForget.ShouldBeTrue();
        CliText.Actions(Cli(origin: HarnessOrigin.Catalog)).CanForget.ShouldBeFalse();
        CliText.Actions(Cli(origin: HarnessOrigin.BuiltIn)).CanForget.ShouldBeFalse();
    }

    [Fact]
    public void An_invalid_description_can_only_be_forgotten()
    {
        var actions = CliText.Actions(Cli(origin: HarnessOrigin.Own, problem: "id: fehlt."));

        actions.CanInstall.ShouldBeFalse();
        actions.CanUpdate.ShouldBeFalse();
        actions.CanRemove.ShouldBeFalse();
        actions.CanCheck.ShouldBeFalse();
        actions.CanSwitch.ShouldBeFalse();
        actions.CanForget.ShouldBeTrue();
    }

    // ---- Der Satz unter den Knöpfen ---------------------------------------------------------------

    [Fact]
    public void The_hub_looks_for_updates_only_on_request_and_says_when_it_did()
    {
        CliText.Checked(Cli(), Now).ShouldBe("Nach Updates noch nicht gesehen; der Hub tut es nur auf deinen Wunsch.");
        CliText.Checked(Cli(checkedAt: Now.AddSeconds(-20)), Now).ShouldBe("Nach Updates gesehen gerade eben.");
        CliText.Checked(Cli(checkedAt: Now.AddMinutes(-12)), Now).ShouldBe("Nach Updates gesehen vor 12 min.");
    }

    [Fact]
    public void After_an_update_the_old_and_the_new_version_are_named()
    {
        CliText.Why(Cli(version: "0.178.0"), before: "0.177.1", Now).ShouldStartWith("Aktualisiert von 0.177.1 auf 0.178.0.");
        CliText.Why(Cli(version: "0.177.1"), before: "0.177.1", Now)
            .ShouldStartWith("Nach dem Aktualisieren ist die Fassung dieselbe: 0.177.1.");
        CliText.Why(Cli(version: "0.177.1"), before: null, Now).ShouldNotContain("Aktualisier");
    }

    [Fact]
    public void A_switched_off_cli_says_what_that_means_and_is_not_asked_about_updates()
    {
        var why = CliText.Why(Cli(enabled: false), before: null, Now);

        why.ShouldStartWith("Abgeschaltet:");
        why.ShouldContain("Auf der Platte ändert das nichts");
        why.ShouldNotContain("Updates");
    }

    [Fact]
    public void An_invalid_description_names_its_reason_and_nothing_else()
    {
        CliText.Why(Cli(origin: HarnessOrigin.Own, problem: "program: fehlt."), before: null, Now)
            .ShouldBe("Der Hub benutzt diese Beschreibung nicht: program: fehlt.");
    }

    [Fact]
    public void A_missing_cli_has_nothing_to_say_under_its_buttons()
    {
        CliText.Why(Cli(installed: false, version: null), before: null, Now).ShouldBeEmpty();
    }

    // ---- Kann und Wege ----------------------------------------------------------------------------

    [Fact]
    public void The_five_abilities_are_always_listed_with_what_they_mean()
    {
        var all = CliText.Can(Cli(can: Everything));
        var none = CliText.Can(Cli(can: Nothing));

        all.Select(c => c.Name).ShouldBe(["Signale", "Fortsetzen", "Verbrauch", "Skills", "MCP"]);
        all.ShouldAllBe(c => c.Can);
        none.ShouldAllBe(c => !c.Can);
        none[0].Text.ShouldBe("der Hub deutet den Zustand aus der Ausgabe");
        all[0].Spoken.ShouldBe("Signale: meldet dem Hub ihren Zustand selbst");
    }

    [Fact]
    public void The_way_a_cli_is_installed_on_is_marked_and_cannot_be_named_again()
    {
        var ways = CliText.Ways(Cli(
            way: MaintenanceWays.Npm,
            ways: [new HarnessWay("npm", "@openai/codex", true, null), new HarnessWay("winget", "OpenAI.Codex", true, null)]));

        ways[0].Installed.ShouldBeTrue();
        ways[0].Text.ShouldBe("so ist sie installiert");
        ways[0].CanName.ShouldBeFalse();
        ways[1].Installed.ShouldBeFalse();
        ways[1].Text.ShouldBe("der Hub kann darüber ausführen");
        ways[1].CanName.ShouldBeTrue();
        ways[0].Spoken.ShouldBe("npm, @openai/codex: so ist sie installiert");
    }

    [Fact]
    public void A_way_the_hub_cannot_use_names_its_reason()
    {
        var ways = CliText.Ways(Cli(
            way: null,
            ways: [new HarnessWay("winget", "Beispiel.Cli", false, "winget ist auf diesem Rechner nicht zu finden.")]));

        ways[0].Text.ShouldBe("winget ist auf diesem Rechner nicht zu finden.");
        ways[0].Available.ShouldBeFalse();
        ways[0].CanName.ShouldBeTrue();
    }

    [Fact]
    public void Only_a_package_manager_with_a_valid_package_can_be_named_and_only_for_an_installed_cli()
    {
        var own = new HarnessWay("eigen", null, true, null);
        var bad = new HarnessWay("npm", "kein paket", false, "Der Paketname taugt nicht.");
        var good = new HarnessWay("npm", "beispiel-cli", true, null);

        CliText.Ways(Cli(way: null, ways: [own]))[0].CanName.ShouldBeFalse();
        CliText.Ways(Cli(way: null, ways: [own]))[0].Name.ShouldBe("eigener Befehl");
        CliText.Ways(Cli(way: null, ways: [bad]))[0].CanName.ShouldBeFalse();
        CliText.Ways(Cli(way: null, ways: [good]))[0].CanName.ShouldBeTrue();
        CliText.Ways(Cli(installed: false, way: null, ways: [good]))[0].CanName.ShouldBeFalse();
    }

    [Fact]
    public void A_missing_cli_can_be_installed_over_each_way_the_hub_can_use()
    {
        var npm = new HarnessWay("npm", "beispiel-cli", true, null);
        var winget = new HarnessWay("winget", "Beispiel.Cli", false, "winget ist auf diesem Rechner nicht zu finden.");
        var own = new HarnessWay("eigen", null, false, "Beispiel ist nicht installiert; ihr eigener Befehl geht erst danach.");

        var ways = CliText.Ways(Cli(installed: false, version: null, way: null, ways: [npm, winget, own]));

        ways.Select(w => w.CanInstall).ShouldBe([true, false, false]);
        ways.Select(w => w.Action).ShouldBe(["Darüber installieren …", null, null]);
        CliText.Ways(Cli(installed: false, enabled: false, way: null, ways: [npm]))[0].CanInstall.ShouldBeFalse();
        CliText.Ways(Cli(way: null, ways: [npm]))[0].Action.ShouldBe("Diesen Weg nennen");
        CliText.Ways(Cli(way: MaintenanceWays.Npm, ways: [npm]))[0].HasAction.ShouldBeFalse();
    }

    [Fact]
    public void A_cli_without_ways_says_that_the_user_installs_it()
    {
        CliText.NoWays(Cli(ways: [new HarnessWay("npm", "x", true, null)])).ShouldBeNull();
        CliText.NoWays(Cli()).ShouldBe(
            "Die CLI nennt keinen Weg, über den der Hub etwas ausführen könnte. Du installierst und aktualisierst sie selbst.");
        CliText.NoWays(Cli(homepage: "https://beispiel.example/cli")).ShouldEndWith("nach der Anleitung auf https://beispiel.example/cli.");
    }

    // ---- Der Plan ---------------------------------------------------------------------------------

    [Fact]
    public void A_plan_with_a_command_shows_it_and_can_be_released()
    {
        var view = CliText.Plan(
            Plan(command: ["npm", "install", "--global", "@openai/codex@latest"], stays: ["Einstellungen", "Anmeldung", "Verlauf"]),
            Cli(),
            _ => null);

        view.Title.ShouldBe("Plan: Aktualisieren");
        view.Command.ShouldBe("npm install --global @openai/codex@latest");
        view.Facts.ShouldBe([new FactLine("Weg", "npm"), new FactLine("Bleibt", "Einstellungen; Anmeldung; Verlauf")]);
        view.Problem.ShouldBeNull();
        view.Hint.ShouldBe("Der Befehl läuft als Sitzung im Hub; Rückfragen beantwortest du dort im Terminal.");
        view.CanRun.ShouldBeTrue();
    }

    [Fact]
    public void Running_sessions_are_named_by_their_titles()
    {
        var titles = new Dictionary<string, string> { ["s1"] = "Kartenleser" };

        var view = CliText.Plan(
            Plan(blocked: "Es laufen noch Sitzungen.", sessions: ["s1", "s2"]), Cli(), id => titles.GetValueOrDefault(id));

        view.Facts.ShouldContain(new FactLine("Läuft gerade", "Kartenleser, s2"));
        view.Problem.ShouldBe("Es laufen noch Sitzungen.");
        view.CanRun.ShouldBeFalse();
        view.Hint.ShouldBeNull();
    }

    [Fact]
    public void A_blocked_plan_is_never_released_even_with_a_command()
    {
        var view = CliText.Plan(Plan(command: ["npm", "uninstall", "--global", "x"], blocked: "Gesperrt."), Cli(), _ => null);

        view.CanRun.ShouldBeFalse();
        view.Problem.ShouldBe("Gesperrt.");
    }

    [Fact]
    public void A_plan_the_user_carries_out_says_what_to_do()
    {
        var view = CliText.Plan(Plan(way: null, manual: "Installiere Beispiel selbst."), Cli(), _ => null);

        view.Command.ShouldBeNull();
        view.Facts.ShouldBeEmpty();
        view.Problem.ShouldBe("Installiere Beispiel selbst.");
        view.CanRun.ShouldBeFalse();
    }

    [Fact]
    public void A_plan_without_command_and_without_reason_still_says_that_nothing_runs()
    {
        var view = CliText.Plan(Plan(), Cli(), _ => null);

        view.Problem.ShouldBe("Der Hub führt dafür nichts aus.");
        view.CanRun.ShouldBeFalse();
    }

    [Fact]
    public void Before_removing_a_cli_with_mcp_the_plan_points_to_the_hub_entry()
    {
        var command = new[] { "npm", "uninstall", "--global", "@openai/codex" };

        var with = CliText.Plan(Plan(MaintenanceAction.Remove, command: command), Cli(can: Everything), _ => null);
        var without = CliText.Plan(Plan(MaintenanceAction.Remove, command: command), Cli(can: Nothing), _ => null);

        with.Title.ShouldBe("Plan: Entfernen");
        with.Hint!.ShouldContain("MCP-Eintrag des Hubs");
        with.Hint!.ShouldContain("„Abgleich“");
        without.Hint!.ShouldNotContain("MCP");
    }

    [Fact]
    public void An_argument_with_a_blank_is_quoted_in_the_shown_command()
    {
        CliText.Plan(Plan(command: [@"C:\Programme\Beispiel CLI\cli.exe", "update"]), Cli(), _ => null)
            .Command.ShouldBe(@"'C:\Programme\Beispiel CLI\cli.exe' update");
    }

    // ---- Die Verwaltungssitzung -------------------------------------------------------------------

    [Fact]
    public void A_maintenance_session_names_its_way_instead_of_a_profile()
    {
        var session = new Session(
            "s1", "Aktualisieren: Codex", string.Empty, "codex", null, @"C:\Users\probe", SessionState.Working, Now, null,
            StateSource.Process, false, null, null, Now, Now, null, null);

        CliText.MaintenanceLabel(session).ShouldBeNull();
        CliText.MaintenanceLabel(session with { Maintenance = new SessionMaintenance("codex", MaintenanceAction.Update, "npm") })
            .ShouldBe("Verwaltung · npm");
        CliText.MaintenanceLabel(session with { Maintenance = new SessionMaintenance("codex", MaintenanceAction.Update, "eigen") })
            .ShouldBe("Verwaltung · eigener Befehl");
    }
}
