using System.Text.Json;
using TirNaNog.Core;
using TirNaNog.Tests.Support;

namespace TirNaNog.Tests;

/// <summary>
/// Tests für die Befehle <c>cli install|update|remove|check|way</c> und die Spalten WEG und NEU von
/// <c>cli ls</c>, gegen Vertrag 0008, Teil B. „npm" und „winget" sind erfundene Programme auf einem
/// erfundenen Rechner, das Pseudo-Terminal ist eine Attrappe: kein Test installiert, aktualisiert oder
/// entfernt etwas.
/// </summary>
public sealed class ClisMaintenanceCommandTests
{
    private const string Package = "@beispiel/cli";

    private const string Beispiel = """
        {
          "schema": 1, "id": "beispiel", "name": "Beispiel-CLI", "homepage": "https://beispiel.example/cli",
          "program": "beispiel",
          "install": [{ "way": "npm", "package": "@beispiel/cli" }, { "way": "winget", "package": "Beispiel.Cli" }]
        }
        """;

    private const string WithOwnUpdate = """
        {
          "schema": 1, "id": "beispiel", "name": "Beispiel-CLI", "program": "beispiel",
          "install": [{ "way": "npm", "package": "@beispiel/cli" }],
          "update": { "arguments": ["self", "update", "mit leerraum"] }
        }
        """;

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    private static FakeHost Machine()
    {
        var host = new FakeHost()
            .Install("claude", "2.1.340 (Claude Code)")
            .Install("powershell", "5.1")
            .Install("npm", "11.12.1")
            .Install("winget", "v1.30.320");
        host.Variables["APPDATA"] = @"C:\fake-appdata";
        return host;
    }

    /// <summary>Legt „beispiel" dorthin, wo npm es hinlegt, oder an einen Ort, der nichts verrät.</summary>
    private static FakeHost WithBeispiel(FakeHost host, bool inNpmFolder = true)
    {
        var path = inNpmFolder ? @"C:\fake-appdata\npm\beispiel.cmd" : @"C:\fake\beispiel.exe";
        host.Programs["beispiel"] = path;
        host.Versions[path] = "3.14.1";
        return host;
    }

    private static async Task<HubFixture> StartAsync(FakeHost host, string description = Beispiel)
    {
        var hub = new HubFixture(host: host);
        Directory.CreateDirectory(hub.Options.HomeDir);
        var client = await hub.ConnectAsync();
        await client.DescribeHarnessAsync(description, Cancel);
        return hub;
    }

    /// <summary>Ein Aufruf an einer Tastatur, an der der Nutzer diese Zeile tippt.</summary>
    private static CliHost Keyboard(HubFixture hub, string typed) =>
        CliRunner.HostFor(hub) with { Input = new StringReader(typed + "\n"), InputRedirected = false };

    /// <summary>Ein Aufruf ohne Terminal: aus einem Skript oder einer Leitung.</summary>
    private static CliHost Piped(HubFixture hub) =>
        CliRunner.HostFor(hub) with { Input = new StringReader("j\n"), InputRedirected = true };

    private static string[] Lines(string output) =>
        output.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    private static string[] Row(string list, string id) =>
        Lines(list).Single(line => line.StartsWith(id + " ", StringComparison.Ordinal)).Split(' ', StringSplitOptions.RemoveEmptyEntries);

    [Fact]
    public void The_help_names_the_maintenance_commands()
    {
        Cli.Usage.ShouldContain("tirnanog cli install <cli> [--way <weg>] [--yes] | update <cli>");
        Cli.Usage.ShouldContain("check <cli> | way <cli> <weg> | way <cli> --clear");
    }

    [Theory]
    [InlineData("cli", "install")]
    [InlineData("cli", "install", "a", "b")]
    [InlineData("cli", "update")]
    [InlineData("cli", "remove")]
    [InlineData("cli", "install", "beispiel", "--way")]
    [InlineData("cli", "install", "beispiel", "--force")]
    [InlineData("cli", "update", "beispiel", "--json")]
    [InlineData("cli", "remove", "beispiel", "--clear")]
    [InlineData("cli", "check")]
    [InlineData("cli", "check", "beispiel", "--yes")]
    [InlineData("cli", "check", "beispiel", "--way", "npm")]
    [InlineData("cli", "way")]
    [InlineData("cli", "way", "beispiel")]
    [InlineData("cli", "way", "beispiel", "npm", "--clear")]
    [InlineData("cli", "way", "beispiel", "npm", "winget")]
    [InlineData("cli", "ls", "--yes")]
    public async Task Wrong_calls_exit_with_usage_and_reach_no_service(params string[] args)
    {
        var (code, output, error) = await CliRunner.RunAsync(CliRunner.HostWithoutService(), args);

        code.ShouldBe(ExitCode.Usage);
        output.ShouldBeEmpty();
        error.ShouldNotBeEmpty();
    }

    // ---- Installieren, Aktualisieren, Entfernen ------------------------------------------------------

    [Fact]
    public async Task Install_shows_the_plan_asks_and_starts_exactly_the_shown_command()
    {
        await using var hub = await StartAsync(Machine());

        var (code, output, error) = await CliRunner.RunAsync(Keyboard(hub, "j"), "cli", "install", "beispiel");

        error.ShouldBeEmpty();
        code.ShouldBe(ExitCode.Ok);
        var lines = Lines(output);
        lines[0].ShouldBe("Weg: npm");
        lines[1].ShouldBe($"Befehl: npm install --global {Package}");
        lines[2].ShouldBe("Bleibt: Einstellungen und Anmeldung der CLI");
        lines[3].ShouldBe("Der Befehl läuft als Sitzung im Hub; Rückfragen beantwortest du dort im Terminal.");

        var start = hub.Ptys.Started.ShouldHaveSingleItem().Start;
        start.Program.ShouldBe(@"C:\fake\npm.exe");
        start.Arguments.ShouldBe(["install", "--global", Package]);
        var session = (await (await hub.ConnectAsync()).ListSessionsAsync(includeEnded: false, Cancel)).ShouldHaveSingleItem();
        session.Maintenance.ShouldBe(new SessionMaintenance("beispiel", MaintenanceAction.Install, "npm"));
        lines[4].ShouldBe($"Ausführen? [j/N] {session.Id}  gestartet: Installieren: Beispiel-CLI");
        lines[5].ShouldBe("Ansehen in der Oberfläche; ob der Befehl durch ist, zeigt: tirnanog ls --all");
    }

    [Theory]
    [InlineData("")]
    [InlineData("n")]
    [InlineData("nein")]
    [InlineData("x")]
    public async Task Anything_but_yes_runs_nothing(string typed)
    {
        await using var hub = await StartAsync(Machine());

        var (code, output, error) = await CliRunner.RunAsync(Keyboard(hub, typed), "cli", "install", "beispiel");

        code.ShouldBe(ExitCode.Ok);
        error.ShouldBeEmpty();
        Lines(output)[^1].ShouldBe("Ausführen? [j/N] Nichts ausgeführt.");
        hub.Ptys.Started.ShouldBeEmpty();
    }

    [Fact]
    public async Task Without_a_terminal_and_without_yes_nothing_runs()
    {
        await using var hub = await StartAsync(Machine());

        var (code, output, error) = await CliRunner.RunAsync(Piped(hub), "cli", "install", "beispiel");

        code.ShouldBe(ExitCode.Failed);
        output.ShouldContain($"Befehl: npm install --global {Package}");
        output.ShouldNotContain("Ausführen?");
        error.Trim().ShouldBe("cli install: Nichts ausgeführt. Ohne Terminal braucht das --yes.");
        hub.Ptys.Started.ShouldBeEmpty();
    }

    [Fact]
    public async Task With_yes_the_plan_is_shown_and_run_without_a_question()
    {
        await using var hub = await StartAsync(Machine());

        var (code, output, error) = await CliRunner.RunAsync(Piped(hub), "cli", "install", "beispiel", "--way", "winget", "--yes");

        error.ShouldBeEmpty();
        code.ShouldBe(ExitCode.Ok);
        output.ShouldContain("Weg: winget");
        output.ShouldContain("Befehl: winget install --id Beispiel.Cli --exact --source winget");
        output.ShouldNotContain("Ausführen?");
        hub.Ptys.Started.ShouldHaveSingleItem().Start.Arguments.ShouldBe(["install", "--id", "Beispiel.Cli", "--exact", "--source", "winget"]);
    }

    [Fact]
    public async Task With_json_and_yes_the_answer_is_the_session()
    {
        await using var hub = await StartAsync(Machine());

        var (code, output, error) = await CliRunner.RunAsync(Piped(hub), "cli", "install", "beispiel", "--yes", "--json");

        error.ShouldBeEmpty();
        code.ShouldBe(ExitCode.Ok);
        using var session = JsonDocument.Parse(output);
        session.RootElement.GetProperty("title").GetString().ShouldBe("Installieren: Beispiel-CLI");
        var maintenance = session.RootElement.GetProperty("maintenance");
        maintenance.GetProperty("harnessId").GetString().ShouldBe("beispiel");
        maintenance.GetProperty("action").GetString().ShouldBe("install");
        maintenance.GetProperty("way").GetString().ShouldBe("npm");
        hub.Ptys.Started.Count.ShouldBe(1);
    }

    [Fact]
    public async Task Ls_shows_the_maintenance_session_without_a_profile()
    {
        await using var hub = await StartAsync(Machine());
        await CliRunner.RunAsync(Piped(hub), "cli", "install", "beispiel", "--yes");

        var (code, output, _) = await CliRunner.RunAsync(CliRunner.HostFor(hub), "ls");

        code.ShouldBe(ExitCode.Ok);
        var row = Lines(output)[1].Split(' ', StringSplitOptions.RemoveEmptyEntries);
        row[2].ShouldBe("-");
        row[^2..].ShouldBe(["Installieren:", "Beispiel-CLI"]);
    }

    [Fact]
    public async Task Update_prefers_the_own_command_and_shows_it_ready_to_copy()
    {
        await using var hub = await StartAsync(WithBeispiel(Machine()), WithOwnUpdate);

        var own = await CliRunner.RunAsync(Keyboard(hub, "n"), "cli", "update", "beispiel");
        var packaged = await CliRunner.RunAsync(Keyboard(hub, "n"), "cli", "update", "beispiel", "--way", "npm");

        Lines(own.Out)[0].ShouldBe("Weg: eigener Befehl der CLI");
        Lines(own.Out)[1].ShouldBe("Befehl: beispiel self update 'mit leerraum'");
        Lines(packaged.Out)[0].ShouldBe("Weg: npm");
        Lines(packaged.Out)[1].ShouldBe($"Befehl: npm install --global {Package}@latest");
        hub.Ptys.Started.ShouldBeEmpty();
    }

    [Fact]
    public async Task Remove_says_what_stays()
    {
        await using var hub = await StartAsync(WithBeispiel(Machine()));

        var (code, output, _) = await CliRunner.RunAsync(Keyboard(hub, "ja"), "cli", "remove", "beispiel");

        code.ShouldBe(ExitCode.Ok);
        var lines = Lines(output);
        lines[1].ShouldBe($"Befehl: npm uninstall --global {Package}");
        lines[2].ShouldBe("Bleibt: Einstellungen und Anmeldung der CLI; Verlauf der CLI; Profile im Hub für diese CLI");
        lines[4].ShouldEndWith("gestartet: Entfernen: Beispiel-CLI");
        hub.Ptys.Started.ShouldHaveSingleItem().Start.Arguments.ShouldBe(["uninstall", "--global", Package]);
    }

    [Fact]
    public async Task A_plan_the_hub_does_not_run_is_shown_with_its_reason_and_never_asked_about()
    {
        // „beispiel" liegt an einem Ort, der den Weg nicht verrät; Claude Code nennt keinen Weg zum Entfernen.
        await using var hub = await StartAsync(WithBeispiel(Machine(), inNpmFolder: false));

        var installed = await CliRunner.RunAsync(Keyboard(hub, "j"), "cli", "install", "beispiel");
        var unknownWay = await CliRunner.RunAsync(Keyboard(hub, "j"), "cli", "remove", "beispiel", "--yes");
        var manual = await CliRunner.RunAsync(Keyboard(hub, "j"), "cli", "remove", "claude");

        installed.Code.ShouldBe(ExitCode.Failed);
        installed.Out.ShouldBeEmpty();
        installed.Err.Trim().ShouldBe("cli install: Beispiel-CLI ist schon installiert. Aktualisieren mit: tirnanog cli update beispiel");
        unknownWay.Code.ShouldBe(ExitCode.Failed);
        unknownWay.Err.ShouldContain("Entferne Beispiel-CLI selbst");
        unknownWay.Err.ShouldContain("tirnanog cli way beispiel <npm|winget>");
        manual.Code.ShouldBe(ExitCode.Failed);
        manual.Out.ShouldBeEmpty();
        manual.Err.ShouldContain("https://claude.com/claude-code");
        hub.Ptys.Started.ShouldBeEmpty();
    }

    [Fact]
    public async Task With_json_a_plan_the_hub_does_not_run_is_printed_as_the_service_built_it()
    {
        await using var hub = await StartAsync(WithBeispiel(Machine()));

        var (code, output, error) = await CliRunner.RunAsync(Piped(hub), "cli", "install", "beispiel", "--yes", "--json");

        code.ShouldBe(ExitCode.Failed);
        using var plan = JsonDocument.Parse(output);
        plan.RootElement.GetProperty("harnessId").GetString().ShouldBe("beispiel");
        plan.RootElement.GetProperty("blocked").GetString().ShouldNotBeNull().ShouldContain("schon installiert");
        (plan.RootElement.TryGetProperty("command", out var command) && command.ValueKind == JsonValueKind.Array).ShouldBeFalse();
        error.ShouldContain("schon installiert");
        hub.Ptys.Started.ShouldBeEmpty();
    }

    [Fact]
    public async Task While_a_session_of_the_cli_runs_update_is_refused_and_the_session_is_left_alone()
    {
        await using var hub = await StartAsync(WithBeispiel(Machine()), WithOwnUpdate);
        var running = await hub.CreateAsync(await hub.ConnectAsync(), "beispiel-eigen");

        var (code, output, error) = await CliRunner.RunAsync(Keyboard(hub, "j"), "cli", "update", "beispiel", "--yes");

        code.ShouldBe(ExitCode.Failed);
        output.ShouldBeEmpty();
        var lines = Lines(error);
        lines[0].ShouldStartWith("cli update: Solange eine Sitzung von Beispiel-CLI läuft, geht das nicht");
        lines[0].ShouldEndWith("Der Hub beendet sie nicht.");
        lines[1].ShouldBe($"Laufende Sitzungen: {running.Id} (Stand: tirnanog ls)");
        hub.Ptys.Started.Count.ShouldBe(1);
        hub.Ptys.Last.Killed.ShouldBeFalse();
    }

    [Theory]
    [InlineData("gibts-nicht", null, "kennt der Hub nicht")]
    [InlineData("beispiel", "uv", "uv")]
    public async Task What_the_service_refuses_is_reported(string harnessId, string? way, string expected)
    {
        await using var hub = await StartAsync(Machine());
        string[] args = way is null ? ["cli", "install", harnessId, "--yes"] : ["cli", "install", harnessId, "--way", way, "--yes"];

        var (code, output, error) = await CliRunner.RunAsync(Piped(hub), args);

        code.ShouldBe(ExitCode.Failed);
        output.ShouldBeEmpty();
        error.ShouldStartWith("cli install: ");
        error.ShouldContain(expected);
        hub.Ptys.Started.ShouldBeEmpty();
    }

    [Fact]
    public async Task Without_a_service_the_command_says_so()
    {
        var (code, _, error) = await CliRunner.RunAsync(CliRunner.HostWithoutService(), "cli", "update", "claude", "--yes");

        code.ShouldBe(ExitCode.Failed);
        error.ShouldStartWith("cli update: Der Dienst ist nicht erreichbar");
    }

    // ---- Weg und Auskunft ----------------------------------------------------------------------------

    [Fact]
    public async Task Way_names_the_way_and_ls_shows_it()
    {
        await using var hub = await StartAsync(WithBeispiel(Machine(), inNpmFolder: false));

        var (_, before, _) = await CliRunner.RunAsync(CliRunner.HostFor(hub), "cli", "ls");
        var named = await CliRunner.RunAsync(CliRunner.HostFor(hub), "cli", "way", "beispiel", "winget");
        var (_, after, _) = await CliRunner.RunAsync(CliRunner.HostFor(hub), "cli", "ls");
        var cleared = await CliRunner.RunAsync(CliRunner.HostFor(hub), "cli", "way", "beispiel", "--clear");

        Lines(before)[0].Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .ShouldBe(["CLI", "HERKUNFT", "AN", "FASSUNG", "WEG", "NEU", "NAME"]);
        Row(before, "beispiel").ShouldBe(["beispiel", "eigen", "ja", "3.14.1", "-", "-", "Beispiel-CLI"]);
        named.Code.ShouldBe(ExitCode.Ok);
        named.Out.Trim().ShouldBe("beispiel  Weg: winget");
        Row(after, "beispiel").ShouldBe(["beispiel", "eigen", "ja", "3.14.1", "winget", "-", "Beispiel-CLI"]);
        cleared.Code.ShouldBe(ExitCode.Ok);
        cleared.Out.Trim().ShouldBe("beispiel  Angabe zurückgenommen; Weg jetzt: unbekannt");
    }

    [Theory]
    [InlineData("beispiel", "eigen")]
    [InlineData("beispiel", "uv")]
    [InlineData("claude", "npm")]
    [InlineData("gibts-nicht", "npm")]
    public async Task A_way_the_service_refuses_is_reported(string harnessId, string way)
    {
        await using var hub = await StartAsync(WithBeispiel(Machine(), inNpmFolder: false));

        var (code, output, error) = await CliRunner.RunAsync(CliRunner.HostFor(hub), "cli", "way", harnessId, way);

        code.ShouldBe(ExitCode.Failed);
        output.ShouldBeEmpty();
        error.ShouldStartWith("cli way: ");
    }

    [Fact]
    public async Task Way_with_json_prints_the_cli_as_the_service_sees_it()
    {
        await using var hub = await StartAsync(WithBeispiel(Machine(), inNpmFolder: false));

        var (code, output, _) = await CliRunner.RunAsync(CliRunner.HostFor(hub), "cli", "way", "beispiel", "npm", "--json");

        code.ShouldBe(ExitCode.Ok);
        using var harness = JsonDocument.Parse(output);
        harness.RootElement.GetProperty("way").GetString().ShouldBe("npm");
        harness.RootElement.GetProperty("ways").EnumerateArray().Select(way => way.GetProperty("way").GetString())
            .ShouldBe(["npm", "winget"]);
    }

    [Fact]
    public async Task Check_names_a_newer_version_and_how_to_get_it_and_ls_shows_it()
    {
        var host = WithBeispiel(Machine()).Answer("npm", "view @beispiel/cli version", "3.15.0\n");
        await using var hub = await StartAsync(host);

        var (code, output, error) = await CliRunner.RunAsync(CliRunner.HostFor(hub), "cli", "check", "beispiel");
        var (_, list, _) = await CliRunner.RunAsync(CliRunner.HostFor(hub), "cli", "ls");

        error.ShouldBeEmpty();
        code.ShouldBe(ExitCode.Ok);
        Lines(output).ShouldBe(["beispiel  installiert 3.14.1, neueste laut npm: 3.15.0", "Aktualisieren mit: tirnanog cli update beispiel"]);
        Row(list, "beispiel").ShouldBe(["beispiel", "eigen", "ja", "3.14.1", "npm", "3.15.0", "Beispiel-CLI"]);
        hub.Ptys.Started.ShouldBeEmpty();
    }

    [Fact]
    public async Task Check_says_when_the_installed_version_is_the_latest()
    {
        var host = WithBeispiel(Machine()).Answer("npm", "view @beispiel/cli version", "3.14.1\n");
        await using var hub = await StartAsync(host);

        var (code, output, _) = await CliRunner.RunAsync(CliRunner.HostFor(hub), "cli", "check", "beispiel");
        var (_, list, _) = await CliRunner.RunAsync(CliRunner.HostFor(hub), "cli", "ls");

        code.ShouldBe(ExitCode.Ok);
        output.Trim().ShouldBe("beispiel  aktuell: 3.14.1 ist laut npm die neueste Fassung");
        Row(list, "beispiel").ShouldBe(["beispiel", "eigen", "ja", "3.14.1", "npm", "aktuell", "Beispiel-CLI"]);
    }

    [Fact]
    public async Task Check_without_a_known_way_fails_with_the_reason()
    {
        await using var hub = await StartAsync(WithBeispiel(Machine(), inNpmFolder: false));

        var (code, output, error) = await CliRunner.RunAsync(CliRunner.HostFor(hub), "cli", "check", "beispiel");

        code.ShouldBe(ExitCode.Failed);
        output.ShouldBeEmpty();
        error.ShouldStartWith("cli check: ");
        error.ShouldContain("tirnanog cli way beispiel <npm|winget>");
        hub.Host.Queries.ShouldNotContain(query => query.Arguments.StartsWith("view", StringComparison.Ordinal));

        // Claude Code nennt kein Paket: einen Weg zu nennen, hülfe nicht, und der Befehl rät nicht dazu.
        var claude = await CliRunner.RunAsync(CliRunner.HostFor(hub), "cli", "check", "claude");
        claude.Code.ShouldBe(ExitCode.Failed);
        claude.Err.ShouldContain("Claude Code nennt kein Paket bei npm oder winget");
        claude.Err.ShouldNotContain("cli way");
    }
}
