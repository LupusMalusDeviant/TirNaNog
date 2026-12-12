using System.Text.Json;
using TirNaNog.Core;
using TirNaNog.Protocol;
using TirNaNog.Tests.Support;

namespace TirNaNog.Tests;

/// <summary>
/// Tests für das Abschalten einer CLI am ganzen Dienst, gegen Vertrag 0008, Regel 14: nicht suchen, nicht
/// fragen, Profile nicht startbar, kein Verbrauch, kein Ziel des Abgleichs, nicht in der MCP-Übersicht,
/// laufende Sitzungen laufen weiter, Fortsetzen erst nach dem Anschalten. Rechner und Pseudo-Terminals sind
/// Attrappen; die CLI „beispiel" ist erfunden.
/// </summary>
public sealed class HarnessEnabledTests
{
    private const string ClaudePath = @"C:\fake\claude.exe";

    private const string Beispiel = """
        {
          "schema": 1,
          "id": "beispiel",
          "name": "Beispiel-CLI",
          "program": "beispiel",
          "resume": { "arguments": ["--continue"] },
          "skills": ["~/.agents/skills"]
        }
        """;

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    private static FakeHost HostWithBeispiel() =>
        new FakeHost().Install("claude", "2.1.340 (Claude Code)").Install("powershell", "5.1").Install("beispiel", "Beispiel-CLI 3.14.1");

    private static async Task<RpcException> FailsAsync(Func<Task> call) => await Should.ThrowAsync<RpcException>(call);

    private static int Asked(HubFixture hub, string path)
    {
        lock (hub.Host.Queries)
        {
            return hub.Host.Queries.Count(query => query.Path == path);
        }
    }

    private static IEnumerable<Harness> Announced(HubFixture hub) => hub.Notifications.All
        .Where(n => n.Method == Methods.HarnessChanged)
        .Select(n => n.Params!.Value.Deserialize(ProtocolJson.Default.Harness)!);

    [Fact]
    public async Task A_disabled_cli_is_listed_as_off_and_every_client_hears_it()
    {
        await using var hub = new HubFixture();
        var client = await hub.ConnectAsync();

        var harness = await client.SetHarnessEnabledAsync("claude", enabled: false, Cancel);

        harness.Id.ShouldBe("claude");
        harness.Enabled.ShouldBeFalse();
        harness.Origin.ShouldBe(HarnessOrigin.BuiltIn);

        // Der Dienst sucht sie nicht mehr; ob sie da ist und in welcher Fassung, weiß er nicht.
        harness.Installed.ShouldBeFalse();
        harness.Version.ShouldBeNull();
        harness.Path.ShouldBeNull();
        (await client.ListHarnessesAsync(Cancel)).Single(h => h.Id == "claude").ShouldBe(harness);
        (await client.ListHarnessesAsync(Cancel)).Where(h => h.Id != "claude").ShouldAllBe(h => h.Enabled);
        var told = (await hub.Notifications.WaitForAsync(Methods.HarnessChanged)).Deserialize(ProtocolJson.Default.Harness).ShouldNotBeNull();
        told.Id.ShouldBe("claude");
        told.Enabled.ShouldBeFalse();
    }

    [Fact]
    public async Task A_disabled_cli_is_neither_searched_nor_asked_until_it_is_enabled_again()
    {
        await using var hub = new HubFixture();
        var client = await hub.ConnectAsync();
        await client.ListHarnessesAsync(Cancel);
        await client.SetMcpAsync(new McpTarget("mcpmcp", "https://gateway.example/mcp"), Cancel);
        var before = Asked(hub, ClaudePath);
        before.ShouldBeGreaterThan(0);

        await client.SetHarnessEnabledAsync("claude", enabled: false, Cancel);
        await client.ListHarnessesAsync(Cancel);
        await client.ListProfilesAsync(Cancel);
        await client.ListUsageAsync(Cancel);
        await client.RefreshUsageAsync(null, Cancel);
        await client.SkillsStatusAsync(Cancel);
        await client.CheckMcpAsync(null, Cancel);

        // Auch nach Ablauf der Minute, nach der der Dienst die CLIs neu liest.
        hub.Time.Advance(TimeSpan.FromMinutes(2));
        await client.ListHarnessesAsync(Cancel);
        Asked(hub, ClaudePath).ShouldBe(before);

        var back = await client.SetHarnessEnabledAsync("claude", enabled: true, Cancel);

        back.Enabled.ShouldBeTrue();
        back.Installed.ShouldBeTrue();
        back.Version.ShouldBe("2.1.340");
        back.Path.ShouldBe(ClaudePath);
        Asked(hub, ClaudePath).ShouldBeGreaterThan(before);
    }

    [Fact]
    public async Task The_switch_survives_a_restart_of_the_service()
    {
        var dataDir = Directory.CreateTempSubdirectory("tirnanog-test-").FullName;
        await using (var first = new HubFixture(dataDir))
        {
            await (await first.ConnectAsync()).SetHarnessEnabledAsync("claude", enabled: false, Cancel);
        }

        await using var second = new HubFixture(dataDir);
        var harnesses = await (await second.ConnectAsync()).ListHarnessesAsync(Cancel);

        harnesses.Single(h => h.Id == "claude").Enabled.ShouldBeFalse();
        Asked(second, ClaudePath).ShouldBe(0);
    }

    [Fact]
    public async Task The_profiles_of_a_disabled_cli_stay_and_say_why_they_cannot_start()
    {
        await using var hub = new HubFixture();
        var client = await hub.ConnectAsync();
        var own = await client.CreateProfileAsync(new ProfileCreateParams("Claude gross", "claude", Model: "opus"), Cancel);
        own.Startable.ShouldBeTrue();

        await client.SetHarnessEnabledAsync("claude", enabled: false, Cancel);

        var profiles = await client.ListProfilesAsync(Cancel);
        foreach (var id in (string[])["claude-abo", own.Id])
        {
            var profile = profiles.Single(p => p.Id == id);
            profile.Startable.ShouldBeFalse();
            profile.Reason.ShouldBe("Claude Code ist im Hub abgeschaltet. Anschalten mit: tirnanog cli enable claude");
            var failure = await FailsAsync(() => hub.CreateAsync(client, id));
            failure.Code.ShouldBe(ErrorCodes.ProfileNotStartable);
            failure.Message.ShouldContain("abgeschaltet");
        }

        hub.Ptys.Started.ShouldBeEmpty();
        profiles.Single(p => p.Id == "generic-shell").Startable.ShouldBeTrue();

        await client.SetHarnessEnabledAsync("claude", enabled: true, Cancel);

        (await client.ListProfilesAsync(Cancel)).Where(p => p.HarnessId == "claude").ShouldAllBe(p => p.Startable && p.Reason == null);
        (await hub.CreateAsync(client, "claude-abo")).HarnessId.ShouldBe("claude");
    }

    [Fact]
    public async Task A_disabled_described_cli_shows_no_fixed_profile_and_starts_nothing()
    {
        await using var hub = new HubFixture(host: HostWithBeispiel());
        var client = await hub.ConnectAsync();
        await client.DescribeHarnessAsync(Beispiel, Cancel);
        (await client.ListProfilesAsync(Cancel)).ShouldContain(p => p.Id == "beispiel-eigen");

        var harness = await client.SetHarnessEnabledAsync("beispiel", enabled: false, Cancel);

        harness.Origin.ShouldBe(HarnessOrigin.Own);
        harness.Enabled.ShouldBeFalse();
        (await client.ListProfilesAsync(Cancel)).ShouldNotContain(p => p.HarnessId == "beispiel");
        var failure = await FailsAsync(() => hub.CreateAsync(client, "beispiel-eigen"));
        failure.Code.ShouldBe(ErrorCodes.ProfileNotStartable);
        failure.Message.ShouldContain("abgeschaltet");
        hub.Ptys.Started.ShouldBeEmpty();

        await client.SetHarnessEnabledAsync("beispiel", enabled: true, Cancel);

        (await client.ListProfilesAsync(Cancel)).Single(p => p.Id == "beispiel-eigen").Startable.ShouldBeTrue();
    }

    [Fact]
    public async Task A_running_session_keeps_running_and_an_ended_one_resumes_only_after_enabling()
    {
        await using var hub = new HubFixture(host: HostWithBeispiel());
        var client = await hub.ConnectAsync();
        await client.DescribeHarnessAsync(Beispiel, Cancel);
        var session = await hub.CreateAsync(client, "beispiel-eigen");

        await client.SetHarnessEnabledAsync("beispiel", enabled: false, Cancel);

        hub.Ptys.Last.Killed.ShouldBeFalse();
        (await client.ListSessionsAsync(includeEnded: false, Cancel)).ShouldContain(s => s.Id == session.Id);
        await hub.Ptys.Last.WriteAsync("läuft weiter");
        (await hub.Notifications.WaitForSessionAsync(s => s.Id == session.Id && s.State == SessionState.Working)).EndedAt.ShouldBeNull();

        hub.Ptys.Last.Exit(0);
        await hub.Notifications.WaitForSessionAsync(s => s.Id == session.Id && s.EndedAt is not null);
        (await client.ListSessionsAsync(includeEnded: true, Cancel)).ShouldContain(s => s.Id == session.Id);
        var failure = await FailsAsync(() => client.ResumeAsync(session.Id, 80, 24, Cancel));
        failure.Code.ShouldBe(ErrorCodes.ProfileNotStartable);
        failure.Message.ShouldContain("abgeschaltet");
        hub.Ptys.Started.Count.ShouldBe(1);

        await client.SetHarnessEnabledAsync("beispiel", enabled: true, Cancel);
        var resumed = await client.ResumeAsync(session.Id, 80, 24, Cancel);

        resumed.HarnessId.ShouldBe("beispiel");
        hub.Ptys.Started.Count.ShouldBe(2);
        hub.Ptys.Last.Start.Arguments.ShouldBe(["--continue"]);
    }

    [Fact]
    public async Task A_disabled_cli_has_no_quota_is_no_target_of_the_skill_sync_and_is_missing_in_the_mcp_overview()
    {
        await using var hub = new HubFixture(host: HostWithBeispiel());
        var client = await hub.ConnectAsync();
        await client.DescribeHarnessAsync(Beispiel, Cancel);
        (await client.ListUsageAsync(Cancel)).Select(r => r.HarnessId).ShouldBe(["claude", "signal", "beispiel"]);
        (await client.SkillsStatusAsync(Cancel)).Readers.Select(r => r.HarnessId).ShouldContain("beispiel");
        await client.SetMcpAsync(new McpTarget("mcpmcp", "https://gateway.example/mcp"), Cancel);
        (await client.McpAsync(Cancel)).Entries.Select(e => e.HarnessId).ShouldBe(["claude", "generic", "signal", "beispiel"]);

        await client.SetHarnessEnabledAsync("claude", enabled: false, Cancel);
        await client.SetHarnessEnabledAsync("beispiel", enabled: false, Cancel);

        (await client.ListUsageAsync(Cancel)).Select(r => r.HarnessId).ShouldBe(["signal"]);
        (await client.RefreshUsageAsync(null, Cancel)).Select(r => r.HarnessId).ShouldBe(["signal"]);
        var skills = await client.SkillsStatusAsync(Cancel);
        skills.Readers.ShouldNotContain(r => r.HarnessId == "beispiel" || r.HarnessId == "claude");
        (await client.McpAsync(Cancel)).Entries.Select(e => e.HarnessId).ShouldBe(["generic", "signal"]);
        var failure = await FailsAsync(() => client.ApplyMcpAsync("claude", command: null, replace: false, Cancel));
        failure.Message.ShouldContain("abgeschaltet");
    }

    [Fact]
    public async Task Switching_to_what_already_holds_changes_nothing_and_tells_nobody()
    {
        await using var hub = new HubFixture();
        var client = await hub.ConnectAsync();

        var same = await client.SetHarnessEnabledAsync("claude", enabled: true, Cancel);
        await client.SetHarnessEnabledAsync("claude", enabled: false, Cancel);
        var again = await client.SetHarnessEnabledAsync("claude", enabled: false, Cancel);

        same.Enabled.ShouldBeTrue();
        again.Enabled.ShouldBeFalse();
        await hub.Notifications.WaitForAsync(Methods.HarnessChanged);
        Announced(hub).Count().ShouldBe(1);
    }

    [Fact]
    public async Task Only_a_cli_the_hub_knows_can_be_switched()
    {
        await using var hub = new HubFixture();
        var client = await hub.ConnectAsync();

        var failure = await FailsAsync(() => client.SetHarnessEnabledAsync("gibts-nicht", enabled: false, Cancel));

        failure.Code.ShouldBe(ErrorCodes.HarnessInvalid);
        failure.Data!.Value.GetProperty("field").GetString().ShouldBe("harnessId");
        failure.Message.ShouldContain("kennt der Hub nicht");
        Announced(hub).ShouldBeEmpty();
    }

    [Fact]
    public async Task The_shell_can_be_switched_off_like_any_cli()
    {
        await using var hub = new HubFixture();
        var client = await hub.ConnectAsync();

        await client.SetHarnessEnabledAsync("generic", enabled: false, Cancel);

        var shell = (await client.ListProfilesAsync(Cancel)).Single(p => p.Id == "generic-shell");
        shell.Startable.ShouldBeFalse();
        shell.Reason.ShouldNotBeNull().ShouldContain("abgeschaltet");
        (await FailsAsync(() => hub.CreateAsync(client, "generic-shell"))).Code.ShouldBe(ErrorCodes.ProfileNotStartable);
    }

    [Fact]
    public async Task A_cli_with_an_invalid_description_can_be_switched_off_too()
    {
        var dataDir = Directory.CreateTempSubdirectory("tirnanog-test-").FullName;
        Directory.CreateDirectory(Path.Combine(dataDir, "clis"));
        File.WriteAllText(
            Path.Combine(dataDir, "clis", "kaputt.json"),
            """{ "schema": 1, "id": "kaputt", "name": "Kaputte CLI", "program": "kaputt", "launch": { "arguments": ["exec"] } }""");
        await using var hub = new HubFixture(dataDir);
        var client = await hub.ConnectAsync();

        var harness = await client.SetHarnessEnabledAsync("kaputt", enabled: false, Cancel);

        harness.Enabled.ShouldBeFalse();
        harness.Problem.ShouldNotBeNull();
        harness.Origin.ShouldBe(HarnessOrigin.Catalog);
    }

    [Fact]
    public async Task Forgetting_an_own_description_forgets_the_switch_unless_the_catalog_still_has_the_cli()
    {
        var dataDir = Directory.CreateTempSubdirectory("tirnanog-test-").FullName;
        Directory.CreateDirectory(Path.Combine(dataDir, "clis"));
        File.WriteAllText(Path.Combine(dataDir, "clis", "beispiel.json"), Beispiel);
        var other = Beispiel.Replace("\"beispiel\"", "\"andere\"", StringComparison.Ordinal);
        await using var hub = new HubFixture(dataDir, HostWithBeispiel());
        var client = await hub.ConnectAsync();
        await client.DescribeHarnessAsync(Beispiel, Cancel);
        await client.DescribeHarnessAsync(other, Cancel);
        await client.SetHarnessEnabledAsync("beispiel", enabled: false, Cancel);
        await client.SetHarnessEnabledAsync("andere", enabled: false, Cancel);

        await client.ForgetHarnessAsync("beispiel", Cancel);
        await client.ForgetHarnessAsync("andere", Cancel);
        var again = await client.DescribeHarnessAsync(other, Cancel);

        // Für „beispiel" gilt wieder der Katalogeintrag, und der bleibt abgeschaltet.
        var beispiel = (await client.ListHarnessesAsync(Cancel)).Single(h => h.Id == "beispiel");
        beispiel.Origin.ShouldBe(HarnessOrigin.Catalog);
        beispiel.Enabled.ShouldBeFalse();
        again.Enabled.ShouldBeTrue();
    }

    [Fact]
    public async Task The_log_of_the_service_names_each_switch()
    {
        await using var hub = new HubFixture();
        var client = await hub.ConnectAsync();

        await client.SetHarnessEnabledAsync("claude", enabled: false, Cancel);
        await client.SetHarnessEnabledAsync("claude", enabled: true, Cancel);

        var log = await File.ReadAllTextAsync(Path.Combine(hub.DataDir, "logs", "dienst.log"), Cancel);
        log.ShouldContain("harness.setEnabled: claude aus");
        log.ShouldContain("harness.setEnabled: claude an");
    }
}
