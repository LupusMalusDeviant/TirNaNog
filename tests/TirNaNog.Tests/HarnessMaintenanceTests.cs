using System.Text;
using System.Text.Json;
using TirNaNog.Core;
using TirNaNog.Protocol;
using TirNaNog.Tests.Support;

namespace TirNaNog.Tests;

/// <summary>
/// Tests für die Verwaltung der CLIs am ganzen Dienst, gegen Vertrag 0008, Teil B (Regeln 8 bis 13, 15 und
/// 17): Plan, Freigabe, die Verwaltungssitzung, der Weg einer CLI und die Auskunft nach der neuesten
/// Fassung. „npm" und „winget" sind hier erfundene Programme auf einem erfundenen Rechner, und das
/// Pseudo-Terminal ist eine Attrappe: kein Test installiert, aktualisiert oder entfernt etwas.
/// </summary>
public sealed class HarnessMaintenanceTests
{
    private const string Package = "@beispiel/cli";

    private const string NpmFolder = @"C:\fake-appdata\npm";

    private const string Ways = """, "install": [{ "way": "npm", "package": "@beispiel/cli" }, { "way": "winget", "package": "Beispiel.Cli" }]""";

    private const string OwnCommands = """, "update": { "arguments": ["self", "update"] }, "uninstall": { "arguments": ["self", "uninstall"] }""";

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    /// <summary>Ein Rechner mit beiden Paketverwaltern; die CLI „beispiel" fehlt noch.</summary>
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

    /// <summary>Legt „beispiel" so auf den Rechner, wie npm es täte, oder an einen Ort, der nichts verrät.</summary>
    private static FakeHost WithBeispiel(FakeHost host, bool inNpmFolder = true, string version = "3.14.1")
    {
        var path = inNpmFolder ? NpmFolder + @"\beispiel.cmd" : @"C:\fake\beispiel.exe";
        host.Programs["beispiel"] = path;
        host.Versions[path] = version;
        return host;
    }

    private static string Described(string more = Ways) =>
        $$"""
        {
          "schema": 1, "id": "beispiel", "name": "Beispiel-CLI", "homepage": "https://beispiel.example/cli",
          "program": "beispiel", "keyVariables": ["BEISPIEL_API_KEY"]{{more}}
        }
        """;

    private static async Task<HubClient> StartAsync(HubFixture hub, string? description = null)
    {
        // Verwaltungssitzungen laufen im Benutzerordner (Regel 9).
        Directory.CreateDirectory(hub.Options.HomeDir);
        var client = await hub.ConnectAsync();
        await client.DescribeHarnessAsync(description ?? Described(), Cancel);
        return client;
    }

    private static Task<MaintenancePlan> PlanAsync(HubClient client, MaintenanceAction action, string? way = null, string id = "beispiel") =>
        client.PlanHarnessAsync(new HarnessPlanParams(id, action, way), Cancel);

    private static Task<Session> RunAsync(HubClient client, MaintenancePlan plan, IReadOnlyList<string>? command = null) =>
        client.RunHarnessAsync(
            new HarnessRunParams(plan.HarnessId, plan.Action, plan.Way ?? "npm", command ?? plan.Command ?? [], 100, 30), Cancel);

    private static async Task<RpcException> FailsAsync(Func<Task> call) => await Should.ThrowAsync<RpcException>(call);

    private static string? Text(RpcException error, string name) =>
        error.Data is { } data && data.TryGetProperty(name, out var value) ? value.GetString() : null;

    private static async Task<Harness> BeispielAsync(HubClient client) =>
        (await client.ListHarnessesAsync(Cancel)).Single(h => h.Id == "beispiel");

    /// <summary>Wartet auf die Mitteilung zur CLI, die auf das Ende einer Verwaltungssitzung folgt.</summary>
    private static async Task<Harness> ChangedAsync(HubFixture hub, int count)
    {
        var all = await hub.Notifications.WaitForCountAsync(Methods.HarnessChanged, count);
        return all[count - 1].Deserialize(ProtocolJson.Default.Harness).ShouldNotBeNull();
    }

    // ---- Was die Liste nennt -------------------------------------------------------------------------

    [Fact]
    public async Task The_list_names_the_ways_of_a_cli_and_the_way_its_location_shows()
    {
        await using var hub = new HubFixture(host: WithBeispiel(Machine()));
        var client = await StartAsync(hub, Described(Ways + OwnCommands));

        var harness = await BeispielAsync(client);

        harness.Way.ShouldBe("npm");
        harness.Ways.ShouldBe(
        [
            new HarnessWay("npm", Package, true, null),
            new HarnessWay("winget", "Beispiel.Cli", true, null),
            new HarnessWay("eigen", null, true, null),
        ]);
        harness.Latest.ShouldBeNull();
        harness.LatestCheckedAt.ShouldBeNull();
    }

    [Fact]
    public async Task The_hub_does_not_guess_the_way_of_a_cli_that_lies_somewhere_else()
    {
        await using var hub = new HubFixture(host: WithBeispiel(Machine(), inNpmFolder: false));
        var client = await StartAsync(hub);

        (await BeispielAsync(client)).Way.ShouldBeNull();
    }

    [Fact]
    public async Task A_way_whose_package_manager_is_missing_says_so()
    {
        var host = Machine();
        host.Programs.Remove("winget");
        await using var hub = new HubFixture(host: host);
        var client = await StartAsync(hub, Described("""
            , "install": [{ "way": "winget", "package": "Beispiel.Cli" }, { "way": "npm", "package": "paket@1.0.0" }, { "way": "uv", "package": "beispiel" }]
            """));

        var ways = (await BeispielAsync(client)).Ways;

        ways.Select(w => w.Way).ShouldBe(["winget", "npm", "uv"]);
        ways.ShouldAllBe(w => !w.Available);
        ways[0].Problem.ShouldBe("winget ist auf diesem Rechner nicht zu finden.");
        ways[1].Problem.ShouldNotBeNull().ShouldContain("kein Paketname für npm");
        ways[2].Problem.ShouldBe("Den Weg „uv“ kennt der Hub nicht.");
    }

    [Fact]
    public async Task The_built_in_clis_name_what_their_help_texts_showed()
    {
        // Befund zu Teil B: Codex und OpenCode als npm-Paket, eigene Befehle bei Claude Code, Codex und
        // OpenCode, nichts bei AGY.
        var host = Machine().Install("codex", "codex-cli 0.177.1").Install("opencode", "2.2.5").Install("agy", "1.5.28");
        await using var hub = new HubFixture(host: host);
        var client = await hub.ConnectAsync();

        var ways = (await client.ListHarnessesAsync(Cancel)).ToDictionary(h => h.Id, h => h.Ways);

        ways["claude"].ShouldBe([new HarnessWay("eigen", null, true, null)]);
        ways["codex"].ShouldBe([new HarnessWay("npm", "@openai/codex", true, null), new HarnessWay("eigen", null, true, null)]);
        ways["opencode"].ShouldBe([new HarnessWay("npm", "@opencode/cli", true, null), new HarnessWay("eigen", null, true, null)]);
        ways["agy"].ShouldBeEmpty();
        ways["generic"].ShouldBeEmpty();
    }

    // ---- Plan ----------------------------------------------------------------------------------------

    [Fact]
    public async Task A_plan_shows_the_command_and_runs_nothing()
    {
        await using var hub = new HubFixture(host: Machine());
        var client = await StartAsync(hub);

        var plan = await PlanAsync(client, MaintenanceAction.Install);

        plan.HarnessId.ShouldBe("beispiel");
        plan.Action.ShouldBe(MaintenanceAction.Install);
        plan.Way.ShouldBe("npm");
        plan.Command.ShouldBe(["npm", "install", "--global", Package]);
        plan.Blocked.ShouldBeNull();
        plan.Manual.ShouldBeNull();
        plan.Sessions.ShouldBeEmpty();
        plan.Stays.ShouldBe(["Einstellungen und Anmeldung der CLI"]);
        hub.Ptys.Started.ShouldBeEmpty();
        hub.Host.Queries.ShouldNotContain(q => q.Path.Contains("npm", StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_plan_sees_a_cli_that_appeared_a_moment_ago()
    {
        // Der Stand der CLIs ist sonst bis zu einer Minute alt; ein Plan liest ihn neu.
        await using var hub = new HubFixture(host: Machine());
        var client = await StartAsync(hub);
        (await BeispielAsync(client)).Installed.ShouldBeFalse();

        WithBeispiel(hub.Host);
        var plan = await PlanAsync(client, MaintenanceAction.Install);

        plan.Command.ShouldBeNull();
        plan.Blocked.ShouldNotBeNull().ShouldContain("schon installiert");
    }

    [Fact]
    public async Task The_built_in_clis_without_a_way_get_a_plan_that_names_their_page()
    {
        // N4: für AGY führt der Hub nichts aus; Claude Code aktualisiert sich selbst, mehr nicht.
        await using var hub = new HubFixture(host: Machine());
        var client = await hub.ConnectAsync();

        var agy = await PlanAsync(client, MaintenanceAction.Install, id: "agy");
        var claudeUpdate = await PlanAsync(client, MaintenanceAction.Update, id: "claude");
        var claudeRemove = await PlanAsync(client, MaintenanceAction.Remove, id: "claude");

        agy.Command.ShouldBeNull();
        agy.Manual.ShouldNotBeNull().ShouldContain("https://antigravity.google/docs/cli/install");
        claudeUpdate.Way.ShouldBe("eigen");
        claudeUpdate.Command.ShouldBe(["claude", "update"]);
        claudeRemove.Command.ShouldBeNull();
        claudeRemove.Manual.ShouldNotBeNull().ShouldContain("https://claude.com/claude-code");
    }

    [Theory]
    [InlineData("gibtesnicht")]
    [InlineData("kaputt")]
    public async Task A_plan_for_a_cli_the_hub_cannot_use_is_refused(string harnessId)
    {
        // „kaputt" steht im Katalog, aber seine Beschreibung ist ungültig; die andere Kennung gibt es gar nicht.
        var dataDir = Directory.CreateTempSubdirectory("tirnanog-test-").FullName;
        File.WriteAllText(Path.Combine(Directory.CreateDirectory(Path.Combine(dataDir, "clis")).FullName, "kaputt.json"), "{ kein json");
        await using var hub = new HubFixture(dataDir, Machine());
        var client = await StartAsync(hub);

        var failure = await FailsAsync(() => PlanAsync(client, MaintenanceAction.Install, id: harnessId));

        failure.Code.ShouldBe(ErrorCodes.HarnessInvalid);
        Text(failure, "field").ShouldBe("harnessId");
    }

    // ---- Freigabe und Verwaltungssitzung -------------------------------------------------------------

    [Fact]
    public async Task A_released_plan_runs_as_a_visible_session_in_the_home_folder_without_key_variables()
    {
        await using var hub = new HubFixture(host: Machine());
        var client = await StartAsync(hub);
        var plan = await PlanAsync(client, MaintenanceAction.Install);

        var session = await RunAsync(client, plan);

        session.Maintenance.ShouldBe(new SessionMaintenance("beispiel", MaintenanceAction.Install, "npm"));
        session.Title.ShouldBe("Installieren: Beispiel-CLI");
        session.HarnessId.ShouldBe("beispiel");
        session.ProfileId.ShouldBeEmpty();
        session.Billing.ShouldBeNull();
        session.ProjectId.ShouldBeNull();
        session.Cwd.ShouldBe(hub.Options.HomeDir);
        session.State.ShouldBe(SessionState.Starting);

        var start = hub.Ptys.Started.ShouldHaveSingleItem().Start;
        start.Program.ShouldBe(@"C:\fake\npm.exe");
        start.Arguments.ShouldBe(["install", "--global", Package]);
        start.Cwd.ShouldBe(hub.Options.HomeDir);
        (start.Cols, start.Rows).ShouldBe((100, 30));

        // Nur Streichungen: die Schlüsselvariablen des Abo-Schutzes, die der CLI und der Name für gespeicherte
        // Schlüssel (Vertrag 0009, Regel 7). Der Hub setzt nichts.
        start.Environment.Values.ShouldAllBe(value => value == null);
        start.Environment.Keys.ShouldBe(
            [.. SubscriptionGuard.KeyVariables, "BEISPIEL_API_KEY", SecretRules.SourceKeyVariable], ignoreOrder: true);
        (await client.ListSessionsAsync(includeEnded: false, Cancel)).ShouldHaveSingleItem().Id.ShouldBe(session.Id);
    }

    [Fact]
    public async Task After_a_successful_install_the_cli_is_read_again_and_its_way_is_remembered()
    {
        var dataDir = Directory.CreateTempSubdirectory("tirnanog-test-").FullName;
        var host = Machine();
        await using (var hub = new HubFixture(dataDir, host))
        {
            var client = await StartAsync(hub);
            var session = await RunAsync(client, await PlanAsync(client, MaintenanceAction.Install));

            // Was npm getan hätte; der Ort verrät den Weg hier mit Absicht nicht.
            WithBeispiel(host, inNpmFolder: false);
            hub.Ptys.Last.Exit(0);
            var ended = await hub.Notifications.WaitForSessionAsync(s => s.Id == session.Id && s.EndedAt is not null);
            var told = await ChangedAsync(hub, 2);

            ended.State.ShouldBe(SessionState.Exited);
            ended.Maintenance.ShouldBe(session.Maintenance);
            told.Id.ShouldBe("beispiel");
            told.Installed.ShouldBeTrue();
            told.Version.ShouldBe("3.14.1");
            told.Way.ShouldBe("npm");
            hub.Ptys.Started.Count.ShouldBe(1);
        }

        // Der Weg steht in der Ablage, nicht nur im Speicher.
        await using var again = new HubFixture(dataDir, host);
        (await BeispielAsync(await again.ConnectAsync())).Way.ShouldBe("npm");
    }

    [Fact]
    public async Task A_failed_command_leaves_a_failed_session_and_is_not_tried_again()
    {
        await using var hub = new HubFixture(host: Machine());
        var client = await StartAsync(hub);
        var session = await RunAsync(client, await PlanAsync(client, MaintenanceAction.Install));

        await hub.Ptys.Last.WriteAsync("npm error code E404\r\n");
        hub.Ptys.Last.Exit(1);
        var ended = await hub.Notifications.WaitForSessionAsync(s => s.Id == session.Id && s.EndedAt is not null);
        var told = await ChangedAsync(hub, 2);

        ended.State.ShouldBe(SessionState.Failed);
        ended.ExitCode.ShouldBe(1);
        told.Installed.ShouldBeFalse();
        told.Way.ShouldBeNull();
        hub.Ptys.Started.Count.ShouldBe(1);

        // Die Sitzung bleibt stehen, und der Weg ist nicht gemerkt.
        (await client.ListSessionsAsync(includeEnded: true, Cancel)).ShouldContain(s => s.Id == session.Id);
        WithBeispiel(hub.Host, inNpmFolder: false);
        (await PlanAsync(client, MaintenanceAction.Remove)).Command.ShouldBeNull();
    }

    [Fact]
    public async Task An_ended_maintenance_session_still_shows_what_stood_in_its_terminal()
    {
        // Regel 13: „mit ihrer Ausgabe" – auch für den, der nicht zusah, als der Befehl scheiterte.
        const string Output = "npm error code E404\r\nnpm error 404 Not Found\r\n";
        await using var hub = new HubFixture(host: Machine());
        var client = await StartAsync(hub);
        var session = await RunAsync(client, await PlanAsync(client, MaintenanceAction.Install));
        await hub.Ptys.Last.WriteAsync(Output);
        hub.Ptys.Last.Exit(1);
        await hub.Notifications.WaitForSessionAsync(s => s.Id == session.Id && s.EndedAt is not null);

        var attached = await client.AttachAsync(session.Id, 80, 24, Cancel);
        string shown;
        await using (var data = await HubClient.OpenDataPipeAsync(attached.DataPipe, HubFixture.Limit, Cancel))
        {
            // Der Kanal liefert die Ausgabe und schließt: es läuft nichts mehr.
            using var reader = new StreamReader(data, Encoding.UTF8);
            shown = await reader.ReadToEndAsync(Cancel);
        }

        attached.ReplayBytes.ShouldBe(Encoding.UTF8.GetByteCount(Output));
        shown.ShouldBe(Output);
        hub.Ptys.Last.Typed.ShouldBeEmpty();

        // Mit der Sitzung geht auch ihre Ausgabe.
        await client.RemoveAsync(session.Id, Cancel);
        (await FailsAsync(() => client.AttachAsync(session.Id, 80, 24, Cancel))).Code.ShouldBe(ErrorCodes.UnknownSession);
    }

    [Fact]
    public async Task An_ended_session_of_a_cli_keeps_no_output()
    {
        // Nur Verwaltungssitzungen: bei einer Sitzung mit einer CLI bleibt Vertrag 0002, wie er ist.
        await using var hub = new HubFixture(host: WithBeispiel(Machine()));
        var client = await StartAsync(hub);
        var session = await hub.CreateAsync(client, "beispiel-eigen");
        await hub.Ptys.Last.WriteAsync("Ausgabe der CLI\r\n");
        hub.Ptys.Last.Exit(0);
        await hub.Notifications.WaitForSessionAsync(s => s.Id == session.Id && s.EndedAt is not null);

        (await FailsAsync(() => client.AttachAsync(session.Id, 80, 24, Cancel))).Code.ShouldBe(ErrorCodes.StateForbids);
    }

    [Fact]
    public async Task A_command_line_the_plan_did_not_show_is_never_started()
    {
        await using var hub = new HubFixture(host: Machine());
        var client = await StartAsync(hub);
        var plan = await PlanAsync(client, MaintenanceAction.Install);
        IReadOnlyList<string>[] others =
        [
            ["npm", "install", "--global", Package, "--force"],
            ["npm", "install", "--global", Package + "@latest"],
            ["npm", "install", "--global", "anderes-paket"],
            ["cmd", "/c", "echo"],
            ["npm"],
        ];

        foreach (var other in others)
        {
            var failure = await FailsAsync(() => RunAsync(client, plan, other));

            failure.Code.ShouldBe(ErrorCodes.MaintenancePlanStale);
            Text(failure, "reason").ShouldNotBeNull().ShouldContain("npm install --global " + Package);
        }

        hub.Ptys.Started.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_plan_that_went_stale_is_refused_and_one_without_a_command_cannot_be_released()
    {
        await using var hub = new HubFixture(host: Machine());
        var client = await StartAsync(hub);
        var plan = await PlanAsync(client, MaintenanceAction.Install);

        // Zwischen Zeigen und Freigabe ist die CLI auf den Rechner gekommen.
        WithBeispiel(hub.Host, inNpmFolder: false);
        var blocked = await FailsAsync(() => RunAsync(client, plan));
        var missing = await FailsAsync(() => client.RunHarnessAsync(
            new HarnessRunParams("beispiel", MaintenanceAction.Install, "npm", [], 80, 24), Cancel));

        blocked.Code.ShouldBe(ErrorCodes.HarnessBlocked);
        Text(blocked, "reason").ShouldNotBeNull().ShouldContain("schon installiert");
        missing.Code.ShouldBe(ErrorCodes.InvalidParams);
        hub.Ptys.Started.ShouldBeEmpty();
    }

    [Fact]
    public async Task Update_takes_the_own_command_of_the_cli_and_the_package_manager_only_when_asked()
    {
        await using var hub = new HubFixture(host: WithBeispiel(Machine()));
        var client = await StartAsync(hub, Described(Ways + OwnCommands));

        var own = await PlanAsync(client, MaintenanceAction.Update);
        var packaged = await PlanAsync(client, MaintenanceAction.Update, "npm");
        var session = await RunAsync(client, own);

        own.Way.ShouldBe("eigen");
        own.Command.ShouldBe(["beispiel", "self", "update"]);
        packaged.Command.ShouldBe(["npm", "install", "--global", Package + "@latest"]);
        session.Maintenance.ShouldBe(new SessionMaintenance("beispiel", MaintenanceAction.Update, "eigen"));
        session.Title.ShouldBe("Aktualisieren: Beispiel-CLI");

        // Der eigene Befehl läuft mit dem Programm, das der Dienst gefunden hat.
        var start = hub.Ptys.Last.Start;
        start.Program.ShouldBe(NpmFolder + @"\beispiel.cmd");
        start.Arguments.ShouldBe(["self", "update"]);
    }

    [Fact]
    public async Task Update_and_remove_wait_until_no_session_of_the_cli_runs()
    {
        await using var hub = new HubFixture(host: WithBeispiel(Machine()));
        var client = await StartAsync(hub);
        var running = await hub.CreateAsync(client, "beispiel-eigen");

        var plan = await PlanAsync(client, MaintenanceAction.Update);
        var refused = await FailsAsync(() => client.RunHarnessAsync(
            new HarnessRunParams("beispiel", MaintenanceAction.Update, "npm", ["npm", "install", "--global", Package + "@latest"], 80, 24),
            Cancel));

        plan.Command.ShouldBeNull();
        plan.Sessions.ShouldBe([running.Id]);
        plan.Blocked.ShouldNotBeNull().ShouldContain("Der Hub beendet sie nicht.");
        refused.Code.ShouldBe(ErrorCodes.HarnessBlocked);
        hub.Ptys.Started.Count.ShouldBe(1);
        hub.Ptys.Last.Killed.ShouldBeFalse();

        hub.Ptys.Last.Exit(0);
        await hub.Notifications.WaitForSessionAsync(s => s.Id == running.Id && s.EndedAt is not null);
        var free = await PlanAsync(client, MaintenanceAction.Update);

        free.Command.ShouldBe(["npm", "install", "--global", Package + "@latest"]);
        free.Sessions.ShouldBeEmpty();
    }

    [Fact]
    public async Task There_is_only_one_maintenance_session_per_cli_at_a_time()
    {
        await using var hub = new HubFixture(host: Machine());
        var client = await StartAsync(hub);
        var plan = await PlanAsync(client, MaintenanceAction.Install);
        var first = await RunAsync(client, plan);

        var second = await FailsAsync(() => RunAsync(client, plan));
        var shown = await PlanAsync(client, MaintenanceAction.Install);
        var forgetting = await FailsAsync(() => client.ForgetHarnessAsync("beispiel", Cancel));

        second.Code.ShouldBe(ErrorCodes.HarnessBlocked);
        Text(second, "reason").ShouldNotBeNull().ShouldContain("läuft schon eine Verwaltungssitzung");
        shown.Command.ShouldBeNull();
        shown.Sessions.ShouldBe([first.Id]);

        // Auch vergessen lässt sich die CLI nicht, solange ihr Befehl läuft (Regel 16).
        forgetting.Code.ShouldBe(ErrorCodes.HarnessBlocked);
        hub.Ptys.Started.Count.ShouldBe(1);
    }

    [Fact]
    public async Task After_a_successful_remove_the_cli_is_gone_and_its_way_is_forgotten()
    {
        await using var hub = new HubFixture(host: WithBeispiel(Machine(), inNpmFolder: false));
        var client = await StartAsync(hub);
        await client.SetHarnessWayAsync("beispiel", "npm", Cancel);
        var plan = await PlanAsync(client, MaintenanceAction.Remove);
        var session = await RunAsync(client, plan);

        hub.Host.Programs.Remove("beispiel");
        hub.Ptys.Last.Exit(0);
        var told = await ChangedAsync(hub, 3);

        plan.Command.ShouldBe(["npm", "uninstall", "--global", Package]);
        plan.Stays.ShouldBe(["Einstellungen und Anmeldung der CLI", "Verlauf der CLI", "Profile im Hub für diese CLI"]);
        session.Title.ShouldBe("Entfernen: Beispiel-CLI");
        told.Installed.ShouldBeFalse();
        told.Way.ShouldBeNull();

        // Kommt sie auf anderem Weg wieder, gilt der alte nicht mehr.
        WithBeispiel(hub.Host, inNpmFolder: false);
        (await PlanAsync(client, MaintenanceAction.Update)).Command.ShouldBeNull();
        (await BeispielAsync(client)).Way.ShouldBeNull();
    }

    [Fact]
    public async Task An_aborted_command_counts_as_failed()
    {
        await using var hub = new HubFixture(host: Machine());
        var client = await StartAsync(hub);
        var session = await RunAsync(client, await PlanAsync(client, MaintenanceAction.Install));

        var stopped = await client.StopAsync(session.Id, StopMode.Kill, Cancel);

        stopped.State.ShouldBe(SessionState.Failed);
        stopped.StateDetail.ShouldBe("vom Nutzer abgebrochen");
        (await ChangedAsync(hub, 2)).Way.ShouldBeNull();
    }

    [Fact]
    public async Task The_hub_types_nothing_into_a_maintenance_session_and_does_not_resume_it()
    {
        await using var hub = new HubFixture(host: Machine());
        var client = await StartAsync(hub);
        var session = await RunAsync(client, await PlanAsync(client, MaintenanceAction.Install));

        var typing = await FailsAsync(() => client.SendTextAsync(session.Id, "j", submit: true, Cancel));
        hub.Ptys.Last.Exit(1);
        await hub.Notifications.WaitForSessionAsync(s => s.Id == session.Id && s.EndedAt is not null);
        var resuming = await FailsAsync(() => client.ResumeAsync(session.Id, 80, 24, Cancel));

        typing.Code.ShouldBe(ErrorCodes.StateForbids);
        hub.Ptys.Last.Typed.ShouldBeEmpty();
        resuming.Code.ShouldBe(ErrorCodes.StateForbids);
        hub.Ptys.Started.Count.ShouldBe(1);
    }

    [Fact]
    public async Task A_maintenance_session_that_the_service_left_behind_stands_as_failed()
    {
        var dataDir = Directory.CreateTempSubdirectory("tirnanog-test-").FullName;
        var host = Machine();
        string sessionId;
        await using (var hub = new HubFixture(dataDir, host))
        {
            var client = await StartAsync(hub);
            sessionId = (await RunAsync(client, await PlanAsync(client, MaintenanceAction.Install))).Id;
        }

        await using var again = new HubFixture(dataDir, host);
        var after = await again.ConnectAsync();
        var left = (await after.ListSessionsAsync(includeEnded: true, Cancel)).Single(s => s.Id == sessionId);

        left.State.ShouldBe(SessionState.Failed);
        left.Maintenance.ShouldBe(new SessionMaintenance("beispiel", MaintenanceAction.Install, "npm"));
        (await FailsAsync(() => after.ResumeAsync(sessionId, 80, 24, Cancel))).Code.ShouldBe(ErrorCodes.StateForbids);
        again.Ptys.Started.ShouldBeEmpty();
    }

    [Fact]
    public async Task Nothing_is_planned_or_run_for_a_disabled_cli()
    {
        await using var hub = new HubFixture(host: WithBeispiel(Machine()));
        var client = await StartAsync(hub);
        var shown = await PlanAsync(client, MaintenanceAction.Update);
        await client.SetHarnessEnabledAsync("beispiel", enabled: false, Cancel);

        var plan = await PlanAsync(client, MaintenanceAction.Update);
        var run = await FailsAsync(() => RunAsync(client, shown));
        var check = await FailsAsync(() => client.CheckHarnessAsync("beispiel", Cancel));

        plan.Command.ShouldBeNull();
        plan.Blocked.ShouldNotBeNull().ShouldContain("abgeschaltet");
        run.Code.ShouldBe(ErrorCodes.HarnessBlocked);
        check.Code.ShouldBe(ErrorCodes.HarnessBlocked);
        hub.Ptys.Started.ShouldBeEmpty();
        hub.Host.Queries.ShouldNotContain(q => q.Arguments.StartsWith("view", StringComparison.Ordinal));
    }

    // ---- Der Weg, den der Nutzer nennt ---------------------------------------------------------------

    [Fact]
    public async Task The_user_can_name_the_way_and_take_it_back()
    {
        var dataDir = Directory.CreateTempSubdirectory("tirnanog-test-").FullName;
        var host = WithBeispiel(Machine(), inNpmFolder: false);
        await using (var hub = new HubFixture(dataDir, host))
        {
            var client = await StartAsync(hub);

            var named = await client.SetHarnessWayAsync("beispiel", "winget", Cancel);
            var again = await client.SetHarnessWayAsync("beispiel", "winget", Cancel);
            var plan = await PlanAsync(client, MaintenanceAction.Remove);

            named.Way.ShouldBe("winget");
            again.Way.ShouldBe("winget");
            plan.Command.ShouldBe(["winget", "uninstall", "--id", "Beispiel.Cli", "--exact"]);

            // Einmal gemeldet: das Aufnehmen und das Nennen; die Wiederholung ändert nichts.
            (await hub.Notifications.WaitForCountAsync(Methods.HarnessChanged, 2)).Count.ShouldBe(2);
        }

        await using var later = new HubFixture(dataDir, host);
        var after = await later.ConnectAsync();
        (await BeispielAsync(after)).Way.ShouldBe("winget");

        (await after.SetHarnessWayAsync("beispiel", null, Cancel)).Way.ShouldBeNull();
        (await PlanAsync(after, MaintenanceAction.Remove)).Command.ShouldBeNull();
    }

    [Theory]
    [InlineData("beispiel", "eigen", "way")]
    [InlineData("beispiel", "uv", "way")]
    [InlineData("claude", "npm", "way")]
    [InlineData("gibtesnicht", "npm", "harnessId")]
    public async Task A_way_the_cli_does_not_name_is_refused(string harnessId, string way, string field)
    {
        await using var hub = new HubFixture(host: WithBeispiel(Machine(), inNpmFolder: false));
        var client = await StartAsync(hub);

        var failure = await FailsAsync(() => client.SetHarnessWayAsync(harnessId, way, Cancel));

        failure.Code.ShouldBe(ErrorCodes.HarnessInvalid);
        Text(failure, "field").ShouldBe(field);
        (await BeispielAsync(client)).Way.ShouldBeNull();
    }

    [Fact]
    public async Task Forgetting_a_cli_drops_what_was_remembered_about_it()
    {
        await using var hub = new HubFixture(host: WithBeispiel(Machine(), inNpmFolder: false));
        var client = await StartAsync(hub);
        await client.SetHarnessWayAsync("beispiel", "npm", Cancel);

        await client.ForgetHarnessAsync("beispiel", Cancel);
        await client.DescribeHarnessAsync(Described(), Cancel);

        (await BeispielAsync(client)).Way.ShouldBeNull();
    }

    // ---- Nach Updates sehen --------------------------------------------------------------------------

    [Fact]
    public async Task A_check_asks_the_package_manager_once_and_remembers_the_answer()
    {
        var dataDir = Directory.CreateTempSubdirectory("tirnanog-test-").FullName;
        var host = WithBeispiel(Machine()).Answer("npm", "view @beispiel/cli version", "3.15.0\n");
        await using (var hub = new HubFixture(dataDir, host))
        {
            var client = await StartAsync(hub);

            var checkedOnce = await client.CheckHarnessAsync("beispiel", Cancel);

            checkedOnce.Latest.ShouldBe("3.15.0");
            checkedOnce.LatestCheckedAt.ShouldBe(hub.Time.GetUtcNow());
            checkedOnce.Version.ShouldBe("3.14.1");
            host.Queries.Where(q => q.Path == @"C:\fake\npm.exe").ShouldBe([(@"C:\fake\npm.exe", "view @beispiel/cli version")]);
            (await ChangedAsync(hub, 2)).Latest.ShouldBe("3.15.0");

            // Auskunft ist kein Lauf: keine Sitzung, kein Terminal.
            hub.Ptys.Started.ShouldBeEmpty();
        }

        await using var later = new HubFixture(dataDir, host);
        var listed = await BeispielAsync(await later.ConnectAsync());
        listed.Latest.ShouldBe("3.15.0");
        listed.LatestCheckedAt.ShouldNotBeNull();
        host.Queries.Count(q => q.Path == @"C:\fake\npm.exe").ShouldBe(1);
    }

    [Fact]
    public async Task A_check_over_winget_reads_the_available_version_from_the_table()
    {
        const string Table = "Name         Id           Version Available Source\r\n"
            + "---------------------------------------------------\r\n"
            + "Beispiel CLI Beispiel.Cli 3.14.1  3.16.2    winget\r\n";
        const string Arguments = "list --id Beispiel.Cli --exact --upgrade-available --disable-interactivity --output-locale en-US";
        var host = WithBeispiel(Machine(), inNpmFolder: false).Answer("winget", Arguments, Table);
        await using var hub = new HubFixture(host: host);
        var client = await StartAsync(hub);
        await client.SetHarnessWayAsync("beispiel", "winget", Cancel);

        var newer = await client.CheckHarnessAsync("beispiel", Cancel);
        host.Answer("winget", Arguments, "No installed package found matching input criteria.\r\n");
        var nothingNewer = await client.CheckHarnessAsync("beispiel", Cancel);

        newer.Latest.ShouldBe("3.16.2");
        nothingNewer.Latest.ShouldBe("3.14.1");
    }

    [Fact]
    public async Task A_check_without_a_known_way_or_without_an_answer_is_refused_with_the_reason()
    {
        var host = WithBeispiel(Machine(), inNpmFolder: false).Answer("npm", "view @beispiel/cli version", "npm error code E404\n");
        await using var hub = new HubFixture(host: host);
        var client = await StartAsync(hub);

        var noWay = await FailsAsync(() => client.CheckHarnessAsync("beispiel", Cancel));
        await client.SetHarnessWayAsync("beispiel", "npm", Cancel);
        var noAnswer = await FailsAsync(() => client.CheckHarnessAsync("beispiel", Cancel));
        var notInstalled = await FailsAsync(() => client.CheckHarnessAsync("codex", Cancel));
        var unknown = await FailsAsync(() => client.CheckHarnessAsync("gibtesnicht", Cancel));

        noWay.Code.ShouldBe(ErrorCodes.HarnessBlocked);
        Text(noWay, "reason").ShouldNotBeNull().ShouldContain("tirnanog cli way beispiel");
        noAnswer.Code.ShouldBe(ErrorCodes.HarnessBlocked);
        Text(noAnswer, "reason").ShouldNotBeNull().ShouldContain("keine Fassung genannt");
        notInstalled.Code.ShouldBe(ErrorCodes.HarnessBlocked);
        unknown.Code.ShouldBe(ErrorCodes.HarnessInvalid);
        (await BeispielAsync(client)).Latest.ShouldBeNull();
    }
}
