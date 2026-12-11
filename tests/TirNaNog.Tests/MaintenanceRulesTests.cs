using System.Text.Json;
using TirNaNog.Core;

namespace TirNaNog.Tests;

/// <summary>
/// Tests für die Regeln der Verwaltung im Kern, gegen Vertrag 0008, Teil B (Regeln 8 bis 12 und 15) und die
/// Nachträge N1 bis N5: je Weg genau ein Muster, die Form der Paketnamen und der Plan. Hier läuft kein
/// Programm; geprüft wird nur, welche Befehlszeile der Hub zeigen würde.
/// </summary>
public sealed class MaintenanceRulesTests
{
    private const string Package = "@beispiel/cli";

    private static readonly string[] BothTools = [MaintenanceWays.Npm, MaintenanceWays.Winget];

    private static MaintenanceSubject Subject(
        bool installed = false,
        bool enabled = true,
        string? knownWay = null,
        IReadOnlyList<DescribedWay>? ways = null,
        IReadOnlyList<string>? update = null,
        IReadOnlyList<string>? uninstall = null,
        IReadOnlyList<string>? tools = null,
        string? homepage = "https://beispiel.example/cli") => new(
            "beispiel",
            "Beispiel-CLI",
            homepage,
            "beispiel",
            installed,
            enabled,
            knownWay,
            ways ?? [new DescribedWay(MaintenanceWays.Npm, Package)],
            update,
            uninstall,
            tools ?? BothTools);

    private static MaintenancePlan Plan(
        MaintenanceSubject subject, MaintenanceAction action, string? way = null, params string[] running) =>
        MaintenanceRules.Plan(subject, action, way, running);

    // ---- Muster je Weg ----------------------------------------------------------------------------

    [Fact]
    public void Npm_has_exactly_one_pattern_per_action()
    {
        MaintenanceRules.Command("npm", MaintenanceAction.Install, Package).ShouldBe(["npm", "install", "--global", Package]);
        MaintenanceRules.Command("npm", MaintenanceAction.Update, Package).ShouldBe(["npm", "install", "--global", Package + "@latest"]);
        MaintenanceRules.Command("npm", MaintenanceAction.Remove, Package).ShouldBe(["npm", "uninstall", "--global", Package]);
        MaintenanceRules.CheckCommand("npm", Package).ShouldBe(["npm", "view", Package, "version"]);
    }

    [Fact]
    public void Winget_has_exactly_one_pattern_per_action()
    {
        const string Id = "Beispiel.Cli";

        MaintenanceRules.Command("winget", MaintenanceAction.Install, Id)
            .ShouldBe(["winget", "install", "--id", Id, "--exact", "--source", "winget"]);
        MaintenanceRules.Command("winget", MaintenanceAction.Update, Id)
            .ShouldBe(["winget", "upgrade", "--id", Id, "--exact", "--source", "winget"]);
        MaintenanceRules.Command("winget", MaintenanceAction.Remove, Id).ShouldBe(["winget", "uninstall", "--id", Id, "--exact"]);

        // N1: die Auskunft läuft ohne Terminal und darf deshalb Rückfragen abstellen.
        MaintenanceRules.CheckCommand("winget", Id).ShouldBe(
            ["winget", "list", "--id", Id, "--exact", "--upgrade-available", "--disable-interactivity", "--output-locale", "en-US"]);
    }

    [Theory]
    [InlineData("eigen")]
    [InlineData("uv")]
    [InlineData("")]
    public void A_way_without_a_package_manager_has_no_pattern(string way)
    {
        Should.Throw<ArgumentException>(() => MaintenanceRules.Command(way, MaintenanceAction.Install, "paket"));
        Should.Throw<ArgumentException>(() => MaintenanceRules.CheckCommand(way, "paket"));
    }

    [Fact]
    public void A_package_name_that_does_not_fit_never_reaches_a_command_line()
    {
        Should.Throw<ArgumentException>(() => MaintenanceRules.Command("npm", MaintenanceAction.Install, "paket --force"));
        Should.Throw<ArgumentException>(() => MaintenanceRules.Command("winget", MaintenanceAction.Remove, "A B"));
        Should.Throw<ArgumentException>(() => MaintenanceRules.CheckCommand("npm", "https://beispiel.example/paket.tgz"));
    }

    // ---- Form der Paketnamen ----------------------------------------------------------------------

    [Theory]
    [InlineData("codex")]
    [InlineData("@openai/codex")]
    [InlineData("@opencode/cli")]
    [InlineData("some-package_2.0~x")]
    public void Npm_takes_a_name_with_or_without_scope(string package)
    {
        MaintenanceRules.PackageProblem("npm", package).ShouldBeNull();
    }

    [Theory]
    [InlineData("")]
    [InlineData("Codex")]
    [InlineData("codex@1.2.3")]
    [InlineData("@openai/codex@latest")]
    [InlineData("@openai")]
    [InlineData("@/codex")]
    [InlineData("@openai/")]
    [InlineData("@openai/codex/extra")]
    [InlineData("https://beispiel.example/paket.tgz")]
    [InlineData("github:nutzer/paket")]
    [InlineData("../paket")]
    [InlineData("./paket")]
    [InlineData("C:\\paket")]
    [InlineData("paket --force")]
    [InlineData("--global")]
    [InlineData("-g")]
    [InlineData(".versteckt")]
    [InlineData("_intern")]
    [InlineData("paket;calc")]
    [InlineData("paket&calc")]
    [InlineData("paket|calc")]
    [InlineData("paket\"")]
    public void Npm_refuses_versions_addresses_paths_and_anything_else(string package)
    {
        MaintenanceRules.PackageProblem("npm", package).ShouldNotBeNull();
    }

    [Fact]
    public void Npm_refuses_a_name_longer_than_the_registry_allows()
    {
        MaintenanceRules.PackageProblem("npm", new string('a', MaintenanceRules.MaxNpmPackageLength)).ShouldBeNull();
        MaintenanceRules.PackageProblem("npm", new string('a', MaintenanceRules.MaxNpmPackageLength + 1)).ShouldNotBeNull();
    }

    [Theory]
    [InlineData("OpenAI.Codex")]
    [InlineData("Microsoft.VisualStudioCode")]
    [InlineData("Notepad++.Notepad++")]
    [InlineData("a_b-c.1")]
    [InlineData("7zip.7zip")]
    public void Winget_takes_an_identifier(string package)
    {
        MaintenanceRules.PackageProblem("winget", package).ShouldBeNull();
    }

    [Theory]
    [InlineData("")]
    [InlineData("Open AI.Codex")]
    [InlineData("--silent")]
    [InlineData("-h")]
    [InlineData(".Codex")]
    [InlineData("OpenAI.Codex;calc")]
    [InlineData("OpenAI/Codex")]
    [InlineData("OpenAI\\Codex")]
    [InlineData("Größe.Cli")]
    [InlineData("OpenAI.Codex\"")]
    public void Winget_refuses_anything_else(string package)
    {
        MaintenanceRules.PackageProblem("winget", package).ShouldNotBeNull();
    }

    [Theory]
    [InlineData("eigen")]
    [InlineData("uv")]
    [InlineData("pip")]
    public void A_way_the_hub_does_not_know_has_no_valid_package(string way)
    {
        MaintenanceRules.PackageProblem(way, "paket").ShouldNotBeNull().ShouldContain(way);
    }

    // ---- Schalter, die eine Rückfrage überspringen (N3) -------------------------------------------

    [Theory]
    [InlineData("--force")]
    [InlineData("-f")]
    [InlineData("--yes")]
    [InlineData("-y")]
    [InlineData("--silent")]
    [InlineData("--accept-package-agreements")]
    [InlineData("--accept-source-agreements")]
    [InlineData("--disable-interactivity")]
    [InlineData("--FORCE")]
    [InlineData("--force=true")]
    public void A_switch_that_skips_a_prompt_is_found(string argument)
    {
        MaintenanceRules.FindPromptSkipping(["uninstall", argument]).ShouldNotBeNull();
    }

    [Fact]
    public void An_ordinary_command_skips_no_prompt()
    {
        MaintenanceRules.FindPromptSkipping(["update"]).ShouldBeNull();
        MaintenanceRules.FindPromptSkipping(["self", "update", "--channel", "stable"]).ShouldBeNull();
        MaintenanceRules.FindPromptSkipping([]).ShouldBeNull();
    }

    // ---- Der Weg aus dem Fundort (Regel 10) -------------------------------------------------------

    [Theory]
    [InlineData(@"C:\Users\x\AppData\Roaming\npm\codex.cmd", @"C:\Users\x\AppData\Roaming\npm", "npm")]
    [InlineData(@"C:\Users\x\AppData\Roaming\npm\codex.cmd", @"c:\users\x\appdata\roaming\npm\", "npm")]
    [InlineData("C:/Users/x/AppData/Roaming/npm/codex.cmd", @"C:\Users\x\AppData\Roaming\npm", "npm")]
    [InlineData(@"C:\Users\x\AppData\Roaming\npm\node_modules\.bin\codex.cmd", @"C:\Users\x\AppData\Roaming\npm", null)]
    [InlineData(@"C:\Users\x\AppData\Roaming\npm-anders\codex.cmd", @"C:\Users\x\AppData\Roaming\npm", null)]
    [InlineData(@"C:\Users\x\.local\bin\claude.exe", @"C:\Users\x\AppData\Roaming\npm", null)]
    [InlineData(@"C:\Users\x\AppData\Roaming\npm\codex.cmd", null, null)]
    [InlineData(null, @"C:\Users\x\AppData\Roaming\npm", null)]
    [InlineData("codex.cmd", @"C:\Users\x\AppData\Roaming\npm", null)]
    public void The_location_shows_the_way_only_when_it_is_the_folder_of_global_npm_packages(
        string? path, string? folder, string? expected)
    {
        MaintenanceRules.WayOfLocation(path, folder).ShouldBe(expected);
    }

    // ---- Wege einer CLI ---------------------------------------------------------------------------

    [Fact]
    public void The_ways_of_a_cli_say_what_the_hub_can_run_and_why_not()
    {
        var subject = Subject(
            ways:
            [
                new DescribedWay("npm", Package),
                new DescribedWay("winget", "Beispiel Cli"),
                new DescribedWay("uv", "beispiel"),
            ],
            tools: ["npm"]);

        var ways = MaintenanceRules.Ways(subject);

        ways.Count.ShouldBe(3);
        ways[0].ShouldBe(new HarnessWay("npm", Package, true, null));
        ways[1].Available.ShouldBeFalse();
        ways[1].Problem.ShouldNotBeNull().ShouldContain("keine Kennung für winget");
        ways[2].Available.ShouldBeFalse();
        ways[2].Problem.ShouldBe("Den Weg „uv“ kennt der Hub nicht.");
    }

    [Fact]
    public void A_way_whose_package_manager_is_missing_is_not_available()
    {
        var way = MaintenanceRules.Ways(Subject(tools: [])).Single();

        way.Available.ShouldBeFalse();
        way.Problem.ShouldBe("npm ist auf diesem Rechner nicht zu finden.");
    }

    [Fact]
    public void The_own_command_is_a_way_once_the_cli_is_installed()
    {
        var missing = MaintenanceRules.Ways(Subject(ways: [], update: ["update"])).Single();
        var present = MaintenanceRules.Ways(Subject(installed: true, ways: [], uninstall: ["uninstall"])).Single();
        var none = MaintenanceRules.Ways(Subject(ways: []));

        missing.Way.ShouldBe("eigen");
        missing.Package.ShouldBeNull();
        missing.Available.ShouldBeFalse();
        present.ShouldBe(new HarnessWay("eigen", null, true, null));
        none.ShouldBeEmpty();
    }

    [Fact]
    public void An_own_command_that_skips_a_prompt_is_no_available_way()
    {
        var way = MaintenanceRules.Ways(Subject(installed: true, ways: [], uninstall: ["uninstall", "--force"])).Single();

        way.Available.ShouldBeFalse();
        way.Problem.ShouldNotBeNull().ShouldContain("--force");
    }

    // ---- Plan: Installieren -----------------------------------------------------------------------

    [Fact]
    public void Install_shows_the_command_of_the_first_way_the_hub_can_run()
    {
        var subject = Subject(ways: [new DescribedWay("winget", "Beispiel.Cli"), new DescribedWay("npm", Package)], tools: ["npm"]);

        var plan = Plan(subject, MaintenanceAction.Install);

        plan.HarnessId.ShouldBe("beispiel");
        plan.Action.ShouldBe(MaintenanceAction.Install);
        plan.Way.ShouldBe("npm");
        plan.Command.ShouldBe(["npm", "install", "--global", Package]);
        plan.Blocked.ShouldBeNull();
        plan.Manual.ShouldBeNull();
        plan.Sessions.ShouldBeEmpty();
        plan.Stays.ShouldBe(["Einstellungen und Anmeldung der CLI"]);
    }

    [Fact]
    public void Install_takes_the_way_that_is_asked_for()
    {
        var subject = Subject(ways: [new DescribedWay("npm", Package), new DescribedWay("winget", "Beispiel.Cli")]);

        var plan = Plan(subject, MaintenanceAction.Install, "winget");

        plan.Way.ShouldBe("winget");
        plan.Command.ShouldBe(["winget", "install", "--id", "Beispiel.Cli", "--exact", "--source", "winget"]);
    }

    [Fact]
    public void Install_without_any_way_tells_the_user_to_do_it_and_names_the_page()
    {
        var plan = Plan(Subject(ways: []), MaintenanceAction.Install);

        plan.Command.ShouldBeNull();
        plan.Way.ShouldBeNull();
        plan.Blocked.ShouldBeNull();
        plan.Manual.ShouldNotBeNull().ShouldContain("https://beispiel.example/cli");
        plan.Manual.ShouldContain("Danach erkennt der Hub sie.");
    }

    [Fact]
    public void Install_without_a_way_and_without_a_page_says_so()
    {
        var plan = Plan(Subject(ways: [], homepage: null), MaintenanceAction.Install);

        plan.Command.ShouldBeNull();
        plan.Manual.ShouldNotBeNull().ShouldContain("nennt die Beschreibung nicht");
    }

    [Fact]
    public void Install_is_blocked_with_the_reason_when_the_only_way_cannot_run()
    {
        var noTool = Plan(Subject(tools: []), MaintenanceAction.Install);
        var badName = Plan(Subject(ways: [new DescribedWay("npm", "paket@1.0.0")]), MaintenanceAction.Install);
        var unknown = Plan(Subject(ways: [new DescribedWay("uv", "beispiel")]), MaintenanceAction.Install);

        noTool.Command.ShouldBeNull();
        noTool.Way.ShouldBe("npm");
        noTool.Blocked.ShouldBe("npm ist auf diesem Rechner nicht zu finden.");
        badName.Command.ShouldBeNull();
        badName.Blocked.ShouldNotBeNull().ShouldContain("kein Paketname für npm");
        unknown.Command.ShouldBeNull();
        unknown.Blocked.ShouldBe("Den Weg „uv“ kennt der Hub nicht.");
    }

    [Fact]
    public void Install_is_blocked_when_the_cli_is_there_or_the_way_is_not_named()
    {
        var there = Plan(Subject(installed: true), MaintenanceAction.Install);
        var notNamed = Plan(Subject(), MaintenanceAction.Install, "winget");
        var own = Plan(Subject(update: ["update"]), MaintenanceAction.Install, "eigen");

        there.Command.ShouldBeNull();
        there.Blocked.ShouldNotBeNull().ShouldContain("schon installiert");
        notNamed.Command.ShouldBeNull();
        notNamed.Blocked.ShouldBe("Für Beispiel-CLI ist kein Paket für winget genannt.");
        own.Command.ShouldBeNull();
        own.Blocked.ShouldNotBeNull().ShouldContain("nur über einen Paketverwalter");
    }

    [Fact]
    public void Running_sessions_do_not_block_an_install()
    {
        // Regel 12 sperrt Aktualisieren und Entfernen; eine CLI, die fehlt, hat ohnehin keine Sitzung.
        var plan = Plan(Subject(), MaintenanceAction.Install, null, "s1");

        plan.Command.ShouldNotBeNull();
        plan.Sessions.ShouldBe(["s1"]);
    }

    // ---- Plan: Aktualisieren und Entfernen --------------------------------------------------------

    [Fact]
    public void Update_prefers_the_own_command_of_the_cli_even_when_the_way_is_known()
    {
        // N2: die CLI weiß selbst, wie sie installiert ist.
        var subject = Subject(installed: true, knownWay: "npm", update: ["update"]);

        var plan = Plan(subject, MaintenanceAction.Update);

        plan.Way.ShouldBe("eigen");
        plan.Command.ShouldBe(["beispiel", "update"]);
        plan.Stays.ShouldBe(["Einstellungen und Anmeldung der CLI"]);
    }

    [Fact]
    public void Update_can_still_take_the_package_manager_when_the_way_is_known()
    {
        var subject = Subject(installed: true, knownWay: "npm", update: ["update"]);

        var plan = Plan(subject, MaintenanceAction.Update, "npm");

        plan.Way.ShouldBe("npm");
        plan.Command.ShouldBe(["npm", "install", "--global", Package + "@latest"]);
    }

    [Fact]
    public void Without_an_own_command_update_and_remove_take_the_known_way()
    {
        var subject = Subject(installed: true, knownWay: "npm");

        Plan(subject, MaintenanceAction.Update).Command.ShouldBe(["npm", "install", "--global", Package + "@latest"]);
        var remove = Plan(subject, MaintenanceAction.Remove);
        remove.Way.ShouldBe("npm");
        remove.Command.ShouldBe(["npm", "uninstall", "--global", Package]);
        remove.Stays.ShouldBe(["Einstellungen und Anmeldung der CLI", "Verlauf der CLI", "Profile im Hub für diese CLI"]);
    }

    [Fact]
    public void The_hub_does_not_guess_how_a_cli_was_installed()
    {
        // Regel 10: ein Paket ist genannt, aber der Hub weiß nicht, dass sie darüber kam.
        var subject = Subject(installed: true);

        var byDefault = Plan(subject, MaintenanceAction.Update);
        var asked = Plan(subject, MaintenanceAction.Remove, "npm");

        byDefault.Command.ShouldBeNull();
        byDefault.Way.ShouldBeNull();
        byDefault.Manual.ShouldBe(
            "Der Hub weiß nicht, auf welchem Weg sie installiert ist. Aktualisiere Beispiel-CLI selbst, nach der Anleitung auf "
            + "https://beispiel.example/cli. Ist sie über npm installiert, nenne dem Hub den Weg: tirnanog cli way beispiel npm");
        asked.Command.ShouldBeNull();
        asked.Blocked.ShouldBe(
            "Der Hub weiß nicht, dass Beispiel-CLI über npm installiert ist. Nennen mit: tirnanog cli way beispiel npm");
    }

    [Fact]
    public void Remove_with_the_own_command_promises_only_what_the_hub_holds()
    {
        var subject = Subject(installed: true, knownWay: "npm", uninstall: ["uninstall"]);

        var plan = Plan(subject, MaintenanceAction.Remove);

        plan.Way.ShouldBe("eigen");
        plan.Command.ShouldBe(["beispiel", "uninstall"]);
        plan.Stays.ShouldBe(["Profile im Hub für diese CLI"]);
    }

    [Fact]
    public void An_own_command_exists_per_action()
    {
        // Ein eigener Befehl zum Aktualisieren ist keiner zum Entfernen.
        var subject = Subject(installed: true, update: ["update"]);

        var remove = Plan(subject, MaintenanceAction.Remove);
        var asked = Plan(subject, MaintenanceAction.Remove, "eigen");

        remove.Command.ShouldBeNull();
        remove.Manual.ShouldNotBeNull();
        asked.Command.ShouldBeNull();
        asked.Blocked.ShouldBe("Beispiel-CLI hat keinen eigenen Befehl zum Entfernen.");
    }

    [Fact]
    public void An_own_command_that_skips_a_prompt_is_never_run()
    {
        var subject = Subject(installed: true, uninstall: ["uninstall", "--force"]);

        var plan = Plan(subject, MaintenanceAction.Remove);

        plan.Command.ShouldBeNull();
        plan.Blocked.ShouldNotBeNull().ShouldContain("--force");
    }

    [Theory]
    [InlineData(MaintenanceAction.Update)]
    [InlineData(MaintenanceAction.Remove)]
    public void Update_and_remove_are_blocked_while_a_session_of_the_cli_runs(MaintenanceAction action)
    {
        var subject = Subject(installed: true, knownWay: "npm");

        var one = Plan(subject, action, null, "s1");
        var two = Plan(subject, action, null, "s1", "s2");

        one.Command.ShouldBeNull();
        one.Sessions.ShouldBe(["s1"]);
        one.Blocked.ShouldNotBeNull().ShouldContain("es läuft eine");
        one.Blocked.ShouldContain("Der Hub beendet sie nicht.");
        two.Command.ShouldBeNull();
        two.Sessions.ShouldBe(["s1", "s2"]);
        two.Blocked.ShouldNotBeNull().ShouldContain("es laufen 2");
    }

    [Theory]
    [InlineData(MaintenanceAction.Update)]
    [InlineData(MaintenanceAction.Remove)]
    public void Update_and_remove_need_an_installed_cli(MaintenanceAction action)
    {
        var plan = Plan(Subject(knownWay: "npm", update: ["update"], uninstall: ["uninstall"]), action);

        plan.Command.ShouldBeNull();
        plan.Blocked.ShouldBe("Beispiel-CLI ist auf diesem Rechner nicht installiert.");
    }

    [Theory]
    [InlineData(MaintenanceAction.Install)]
    [InlineData(MaintenanceAction.Update)]
    [InlineData(MaintenanceAction.Remove)]
    public void Nothing_is_run_for_a_disabled_cli_or_an_unknown_way(MaintenanceAction action)
    {
        var off = Plan(Subject(installed: action != MaintenanceAction.Install, enabled: false, knownWay: "npm"), action);
        var unknown = Plan(Subject(installed: action != MaintenanceAction.Install, knownWay: "npm"), action, "uv");

        off.Command.ShouldBeNull();
        off.Blocked.ShouldNotBeNull().ShouldContain("abgeschaltet");
        unknown.Command.ShouldBeNull();
        unknown.Blocked.ShouldNotBeNull().ShouldContain("„uv“");
    }

    [Fact]
    public void A_plan_that_runs_nothing_has_no_command_and_one_that_runs_has_no_reason()
    {
        MaintenanceSubject[] subjects =
        [
            Subject(), Subject(installed: true), Subject(installed: true, knownWay: "npm"),
            Subject(installed: true, update: ["update"], uninstall: ["uninstall"]), Subject(ways: []), Subject(tools: []),
            Subject(enabled: false), Subject(installed: true, knownWay: "winget"),
        ];
        foreach (var subject in subjects)
        {
            foreach (var action in Enum.GetValues<MaintenanceAction>())
            {
                foreach (var way in (string?[])[null, "npm", "winget", "eigen", "uv"])
                {
                    foreach (var running in (string[][])[[], ["s1"]])
                    {
                        var plan = MaintenanceRules.Plan(subject, action, way, running);
                        var said = (plan.Blocked is null ? 0 : 1) + (plan.Manual is null ? 0 : 1) + (plan.Command is null ? 0 : 1);
                        said.ShouldBe(1, $"{subject} {action} {way}");
                        plan.Stays.ShouldNotBeEmpty();
                        if (plan.Command is { } command)
                        {
                            MaintenanceRules.FindPromptSkipping(command).ShouldBeNull();
                            plan.Way.ShouldNotBeNull();
                        }
                    }
                }
            }
        }
    }

    [Fact]
    public void An_unknown_way_names_only_the_ways_the_user_could_name()
    {
        // Zwei Pakete: beide Wege zur Wahl. Kein Paket, oder eines mit ungültigem Namen: kein Hinweis.
        var both = Subject(installed: true, ways: [new DescribedWay("npm", Package), new DescribedWay("winget", "Beispiel.Cli")]);
        var none = Subject(installed: true, ways: []);
        var invalid = Subject(installed: true, ways: [new DescribedWay("npm", "--force"), new DescribedWay("uv", "beispiel")]);

        Plan(both, MaintenanceAction.Remove).Manual.ShouldNotBeNull()
            .ShouldEndWith("Ist sie über npm oder winget installiert, nenne dem Hub den Weg: tirnanog cli way beispiel <npm|winget>");
        Plan(none, MaintenanceAction.Remove).Manual.ShouldNotBeNull().ShouldEndWith("https://beispiel.example/cli.");
        Plan(invalid, MaintenanceAction.Remove).Manual.ShouldNotBeNull().ShouldEndWith("https://beispiel.example/cli.");
    }

    [Theory]
    [InlineData(MaintenanceAction.Install)]
    [InlineData(MaintenanceAction.Update)]
    [InlineData(MaintenanceAction.Remove)]
    public void A_second_maintenance_session_for_the_same_cli_is_blocked(MaintenanceAction action)
    {
        var subject = Subject(installed: action != MaintenanceAction.Install, knownWay: "npm");

        var plan = MaintenanceRules.Plan(subject, action, null, ["s1"], maintaining: true);

        plan.Command.ShouldBeNull();
        plan.Sessions.ShouldBe(["s1"]);
        plan.Blocked.ShouldNotBeNull().ShouldContain("läuft schon eine Verwaltungssitzung");
    }

    // ---- Die neueste Fassung aus der Auskunft (Regel 17, N1) --------------------------------------

    [Theory]
    [InlineData("3.15.0\n", "3.15.0")]
    [InlineData("\r\n  3.15.0  \r\n", "3.15.0")]
    [InlineData("1.0.0-beta.2+build.7\n", "1.0.0-beta.2+build.7")]
    [InlineData("npm warn etwas\n2.0.1\n", "2.0.1")]
    [InlineData("npm error code E404\nnpm error 404 Not Found\n", null)]
    [InlineData("", null)]
    [InlineData(null, null)]
    public void Npm_names_the_latest_version_alone_on_a_line(string? output, string? expected)
    {
        MaintenanceRules.ParseLatest("npm", Package, output, "1.0.0").ShouldBe(expected);
    }

    [Fact]
    public void Winget_names_the_latest_version_behind_the_installed_one()
    {
        // Der Aufbau der Tabelle, wie winget 1.30 ihn zeigt; die Spalte „Available" kommt mit
        // --upgrade-available dazu. Der Fortschrittsbalken davor gehört zur Ausgabe.
        const string Table = "   - \r   \\ \r                                \r"
            + "Name         Id           Version Available Source\r\n"
            + "---------------------------------------------------\r\n"
            + "Beispiel CLI Beispiel.Cli 3.14.1  3.16.2    winget\r\n";

        MaintenanceRules.ParseLatest("winget", "Beispiel.Cli", Table, "3.14.1").ShouldBe("3.16.2");
        MaintenanceRules.ParseLatest("winget", "beispiel.cli", Table, "3.14.1").ShouldBe("3.16.2");
        MaintenanceRules.ParseLatest("winget", "Anderes.Paket", Table, "3.14.1").ShouldBeNull();
    }

    [Fact]
    public void Winget_with_an_unknown_installed_version_still_names_the_available_one()
    {
        const string Table = "Name     Id           Version Available Source\r\n"
            + "-----------------------------------------------\r\n"
            + "Beispiel Beispiel.Cli < 3.0   3.16.2    winget\r\n";

        MaintenanceRules.ParseLatest("winget", "Beispiel.Cli", Table, null).ShouldBe("3.16.2");
    }

    [Fact]
    public void Winget_showing_nothing_newer_means_the_installed_version_is_the_latest()
    {
        const string Nothing = "No installed package found matching input criteria.\r\n";
        const string Unfiltered = "Name     Id           Version Source\r\n------\r\nBeispiel Beispiel.Cli 3.14.1  winget\r\n";

        MaintenanceRules.ParseLatest("winget", "Beispiel.Cli", Nothing, "3.14.1").ShouldBe("3.14.1");
        MaintenanceRules.ParseLatest("winget", "Beispiel.Cli", Nothing, null).ShouldBeNull();
        MaintenanceRules.ParseLatest("winget", "Beispiel.Cli", Unfiltered, null).ShouldBe("3.14.1");
        MaintenanceRules.ParseLatest("winget", "Beispiel.Cli", "Failed when searching source; results will not be included: winget\r\n", "3.14.1")
            .ShouldBeNull();
    }

    [Theory]
    [InlineData("1.0.0", true)]
    [InlineData("2.56.1.2", true)]
    [InlineData("0.177.1-alpha+7", true)]
    [InlineData("v1.0.0", false)]
    [InlineData("winget", false)]
    [InlineData("1.0 0", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void A_version_starts_with_a_digit_and_has_no_space(string? text, bool expected)
    {
        MaintenanceRules.IsVersion(text).ShouldBe(expected);
    }

    // ---- Freigabe und Anzeige ---------------------------------------------------------------------

    [Fact]
    public void A_shown_command_is_the_same_only_when_every_argument_matches()
    {
        string[] shown = ["npm", "install", "--global", Package];

        MaintenanceRules.SameCommand(shown, ["npm", "install", "--global", Package]).ShouldBeTrue();
        MaintenanceRules.SameCommand(shown, ["npm", "install", "--global", Package + "@latest"]).ShouldBeFalse();
        MaintenanceRules.SameCommand(shown, ["npm", "install", "--global"]).ShouldBeFalse();
        MaintenanceRules.SameCommand(shown, ["NPM", "install", "--global", Package]).ShouldBeFalse();
        MaintenanceRules.SameCommand(shown, null).ShouldBeFalse();
        MaintenanceRules.SameCommand(null, null).ShouldBeFalse();
    }

    [Fact]
    public void The_title_of_the_session_names_action_and_cli()
    {
        MaintenanceRules.Title(MaintenanceAction.Install, "Beispiel-CLI").ShouldBe("Installieren: Beispiel-CLI");
        MaintenanceRules.Title(MaintenanceAction.Update, "Beispiel-CLI").ShouldBe("Aktualisieren: Beispiel-CLI");
        MaintenanceRules.Title(MaintenanceAction.Remove, "Beispiel-CLI").ShouldBe("Entfernen: Beispiel-CLI");
    }

    [Fact]
    public void The_action_is_written_as_the_contract_names_it()
    {
        JsonSerializer.Serialize(MaintenanceAction.Install).ShouldBe("\"install\"");
        JsonSerializer.Serialize(MaintenanceAction.Update).ShouldBe("\"update\"");
        JsonSerializer.Serialize(MaintenanceAction.Remove).ShouldBe("\"remove\"");
    }
}
