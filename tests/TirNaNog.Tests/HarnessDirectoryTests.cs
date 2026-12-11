using System.Text.Json;
using TirNaNog.Core;
using TirNaNog.Dienst;
using TirNaNog.Protocol;
using TirNaNog.Tests.Support;

namespace TirNaNog.Tests;

/// <summary>
/// Tests für das Verzeichnis der CLIs am ganzen Dienst, gegen Vertrag 0008, Teil A (Regeln 1 bis 7 und 16):
/// Katalog, eigene Beschreibungen, was daraus an Profilen und Sitzungen wird. Die CLI „beispiel" ist
/// erfunden; Pseudo-Terminals und Rechner sind Attrappen, gestartet wird kein Programm.
/// </summary>
public sealed class HarnessDirectoryTests
{
    private const string Local = "http://127.0.0.1:11434";

    private const string Qwen = "qwen3-coder:30b";

    private const string Beispiel = """
        {
          "schema": 1,
          "id": "beispiel",
          "name": "Beispiel-CLI",
          "homepage": "https://beispiel.example/cli",
          "program": "beispiel",
          "version": { "arguments": ["version", "--kurz"] },
          "launch": { "arguments": ["chat"] },
          "resume": { "arguments": ["chat", "--continue"] },
          "model": { "arguments": ["--model", "{model}"] },
          "source": {
            "api": "openai-chat",
            "arguments": ["--model", "{model}"],
            "environment": { "OPENAI_BASE_URL": "{base}", "BEISPIEL_ZUGANG": "{key}" }
          },
          "keyVariables": ["BEISPIEL_API_KEY"],
          "skills": ["~/.agents/skills"]
        }
        """;

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    private static FakeHost HostWithBeispiel() =>
        new FakeHost().Install("claude", "2.1.340 (Claude Code)").Install("powershell", "5.1").Install("beispiel", "Beispiel-CLI 3.14.1");

    private static async Task<RpcException> FailsAsync(Func<Task> call) => await Should.ThrowAsync<RpcException>(call);

    private static string? Field(RpcException error) =>
        error.Data is { } data && data.TryGetProperty("field", out var field) ? field.GetString() : null;

    private static string Small(string id, string name, string more = "") =>
        $$"""{ "schema": 1, "id": "{{id}}", "name": "{{name}}", "program": "{{id}}"{{more}} }""";

    /// <summary>Ein Datenordner mit einem Katalog, bevor der Dienst startet: er liest ihn nur dann.</summary>
    private static string DataDirWithCatalog(params (string File, string Text)[] files)
    {
        var dataDir = Directory.CreateTempSubdirectory("tirnanog-test-").FullName;
        var catalog = Directory.CreateDirectory(Path.Combine(dataDir, "clis")).FullName;
        foreach (var (file, text) in files)
        {
            File.WriteAllText(Path.Combine(catalog, file), text);
        }

        return dataDir;
    }

    [Fact]
    public async Task The_built_in_clis_say_where_they_come_from()
    {
        await using var hub = new HubFixture();
        var client = await hub.ConnectAsync();

        var harnesses = await client.ListHarnessesAsync(Cancel);

        harnesses.ShouldAllBe(h => h.Origin == HarnessOrigin.BuiltIn && h.Enabled && h.Problem == null);

        // Die vier CLIs nennen die Seite mit ihrer Anleitung (Vertrag 0008, N4); die Shell und die Attrappe haben keine.
        harnesses.Where(h => h.Homepage is not null).Select(h => h.Id).ShouldBe(["claude", "codex", "opencode", "agy"]);
        harnesses.Where(h => h.Homepage is not null).ShouldAllBe(h => h.Homepage!.StartsWith("https://", StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_described_cli_is_found_and_asked_for_its_version_with_its_own_arguments()
    {
        await using var hub = new HubFixture(host: HostWithBeispiel());
        var client = await hub.ConnectAsync();

        var harness = await client.DescribeHarnessAsync(Beispiel, Cancel);

        harness.Id.ShouldBe("beispiel");
        harness.Name.ShouldBe("Beispiel-CLI");
        harness.Origin.ShouldBe(HarnessOrigin.Own);
        harness.Enabled.ShouldBeTrue();
        harness.Installed.ShouldBeTrue();
        harness.Version.ShouldBe("3.14.1");
        harness.Path.ShouldBe(@"C:\fake\beispiel.exe");
        harness.Homepage.ShouldBe("https://beispiel.example/cli");
        harness.Problem.ShouldBeNull();
        harness.Capabilities.ShouldBe(new HarnessCapabilities(Signals: false, Resume: true, Usage: false, Skills: true, Mcp: false));
        hub.Host.Queries.Where(q => q.Path == @"C:\fake\beispiel.exe").Select(q => q.Arguments).Distinct().ShouldBe(["version --kurz"]);

        var listed = await client.ListHarnessesAsync(Cancel);
        listed.Select(h => h.Id).ShouldBe(["claude", "codex", "opencode", "agy", "generic", "signal", "beispiel"]);
        listed[^1].ShouldBe(harness);
    }

    [Fact]
    public async Task Describing_tells_every_client()
    {
        await using var hub = new HubFixture(host: HostWithBeispiel());
        var client = await hub.ConnectAsync();

        await client.DescribeHarnessAsync(Beispiel, Cancel);

        var told = (await hub.Notifications.WaitForAsync(Methods.HarnessChanged)).Deserialize(ProtocolJson.Default.Harness).ShouldNotBeNull();
        told.Id.ShouldBe("beispiel");
        told.Origin.ShouldBe(HarnessOrigin.Own);
        told.Version.ShouldBe("3.14.1");
    }

    [Fact]
    public async Task An_own_description_survives_a_restart_of_the_service()
    {
        var dataDir = Directory.CreateTempSubdirectory("tirnanog-test-").FullName;
        await using (var first = new HubFixture(dataDir, HostWithBeispiel()))
        {
            await (await first.ConnectAsync()).DescribeHarnessAsync(Beispiel, Cancel);
        }

        await using var second = new HubFixture(dataDir, HostWithBeispiel());
        var harness = (await (await second.ConnectAsync()).ListHarnessesAsync(Cancel)).Single(h => h.Id == "beispiel");

        harness.Origin.ShouldBe(HarnessOrigin.Own);
        harness.Version.ShouldBe("3.14.1");
    }

    [Theory]
    [InlineData("kein json", "description")]
    [InlineData("""{ "schema": 2, "id": "x", "name": "X", "program": "x" }""", "schema")]
    [InlineData("""{ "schema": 1, "id": "x", "name": "X", "program": "x", "launch": { "arguments": ["--print"] } }""", "launch.arguments")]
    [InlineData("""{ "schema": 1, "id": "x", "name": "X", "program": "x", "resume": { "arguments": ["exec"] } }""", "resume.arguments")]
    [InlineData("""{ "schema": 1, "id": "x", "name": "X", "program": "x --yolo" }""", "program")]
    [InlineData("""{ "schema": 1, "id": "claude", "name": "X", "program": "x" }""", "id")]
    [InlineData("""{ "schema": 1, "id": "signal", "name": "X", "program": "x" }""", "id")]
    public async Task An_invalid_description_is_refused_with_field_and_reason_and_not_kept(string text, string field)
    {
        await using var hub = new HubFixture();
        var client = await hub.ConnectAsync();
        var before = await client.ListHarnessesAsync(Cancel);

        var failure = await FailsAsync(() => client.DescribeHarnessAsync(text, Cancel));

        failure.Code.ShouldBe(ErrorCodes.HarnessInvalid);
        Field(failure).ShouldBe(field);
        failure.Message.ShouldNotBeNullOrWhiteSpace();
        (await client.ListHarnessesAsync(Cancel)).Select(h => h.Id).ShouldBe(before.Select(h => h.Id));
        hub.Hub.Harnesses.Adapters.Count.ShouldBe(before.Count);
    }

    [Fact]
    public async Task Describing_again_replaces_the_own_description()
    {
        await using var hub = new HubFixture(host: HostWithBeispiel());
        var client = await hub.ConnectAsync();
        await client.DescribeHarnessAsync(Beispiel, Cancel);

        var replaced = await client.DescribeHarnessAsync(Small("beispiel", "Beispiel zwei"), Cancel);

        replaced.Name.ShouldBe("Beispiel zwei");
        replaced.Capabilities.Resume.ShouldBeFalse();
        (await client.ListHarnessesAsync(Cancel)).Count(h => h.Id == "beispiel").ShouldBe(1);
    }

    [Fact]
    public async Task An_installed_described_cli_has_a_profile_over_its_own_login()
    {
        await using var hub = new HubFixture(host: HostWithBeispiel());
        var client = await hub.ConnectAsync();
        await client.DescribeHarnessAsync(Beispiel, Cancel);

        var profile = (await client.ListProfilesAsync(Cancel)).Single(p => p.HarnessId == "beispiel");

        profile.Id.ShouldBe("beispiel-eigen");
        profile.Name.ShouldBe("Beispiel-CLI (eigene Anmeldung)");
        profile.Billing.ShouldBe(Billing.Unknown);
        profile.BuiltIn.ShouldBeTrue();
        profile.Startable.ShouldBeTrue();
    }

    [Fact]
    public async Task A_described_cli_that_is_not_installed_shows_no_profile()
    {
        await using var hub = new HubFixture();
        var client = await hub.ConnectAsync();

        var harness = await client.DescribeHarnessAsync(Beispiel, Cancel);

        harness.Installed.ShouldBeFalse();
        (await client.ListProfilesAsync(Cancel)).ShouldNotContain(p => p.HarnessId == "beispiel");
        var failure = await FailsAsync(() => hub.CreateAsync(client, "beispiel-eigen"));
        failure.Code.ShouldBe(ErrorCodes.ProfileNotStartable);
        failure.Message.ShouldContain("nicht installiert");
        hub.Ptys.Started.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_session_of_a_described_cli_starts_interactively_without_key_variables()
    {
        var host = HostWithBeispiel();
        host.Variables["BEISPIEL_API_KEY"] = "gesetzt";
        host.Variables["OPENAI_API_KEY"] = "gesetzt";
        await using var hub = new HubFixture(host: host);
        var client = await hub.ConnectAsync();
        await client.DescribeHarnessAsync(Beispiel, Cancel);

        var session = await hub.CreateAsync(client, "beispiel-eigen");

        session.HarnessId.ShouldBe("beispiel");
        session.Billing.ShouldBe(Billing.Unknown);
        session.HarnessSessionId.ShouldBeNull();
        var start = hub.Ptys.Last.Start;
        start.Program.ShouldBe("beispiel");
        start.Arguments.ShouldBe(["chat"]);
        SubscriptionGuard.FindHeadlessSwitch(start.Arguments).ShouldBeNull();
        foreach (var name in (string[])["ANTHROPIC_API_KEY", "OPENAI_API_KEY", "GEMINI_API_KEY", "GOOGLE_API_KEY", "BEISPIEL_API_KEY", "BEISPIEL_ZUGANG"])
        {
            start.Environment.ShouldContainKey(name);
            start.Environment[name].ShouldBeNull();
        }

        start.Environment["TIRNANOG_SESSION"].ShouldBe(session.Id);
    }

    [Fact]
    public async Task The_state_of_a_described_cli_comes_from_output_and_process_only()
    {
        await using var hub = new HubFixture(host: HostWithBeispiel());
        var client = await hub.ConnectAsync();
        await client.DescribeHarnessAsync(Beispiel, Cancel);
        var session = await hub.CreateAsync(client, "beispiel-eigen");

        await hub.Ptys.Last.WriteAsync("bereit");
        var working = await hub.Notifications.WaitForSessionAsync(s => s.Id == session.Id && s.State == SessionState.Working);
        hub.Ptys.Last.Exit(0);
        var ended = await hub.Notifications.WaitForSessionAsync(s => s.Id == session.Id && s.EndedAt is not null);

        working.StateSource.ShouldBe(StateSource.Output);
        ended.State.ShouldBe(SessionState.Exited);
    }

    [Fact]
    public async Task An_ended_session_of_a_described_cli_resumes_with_the_resume_arguments()
    {
        await using var hub = new HubFixture(host: HostWithBeispiel());
        var client = await hub.ConnectAsync();
        await client.DescribeHarnessAsync(Beispiel, Cancel);
        var session = await hub.CreateAsync(client, "beispiel-eigen");
        hub.Ptys.Last.Exit(0);
        await hub.Notifications.WaitForSessionAsync(s => s.Id == session.Id && s.EndedAt is not null);

        var resumed = await client.ResumeAsync(session.Id, 80, 24, Cancel);

        // Fortsetzen legt eine neue Sitzung an, wie bei jeder CLI; der Start nimmt die Argumente zum Fortsetzen.
        resumed.Id.ShouldNotBe(session.Id);
        resumed.HarnessId.ShouldBe("beispiel");
        resumed.ProfileId.ShouldBe("beispiel-eigen");
        hub.Ptys.Started.Count.ShouldBe(2);
        hub.Ptys.Last.Start.Arguments.ShouldBe(["chat", "--continue"]);
    }

    [Fact]
    public async Task An_own_profile_of_a_described_cli_with_a_model_runs_over_its_own_login()
    {
        await using var hub = new HubFixture(host: HostWithBeispiel());
        var client = await hub.ConnectAsync();
        await client.DescribeHarnessAsync(Beispiel, Cancel);

        var profile = await client.CreateProfileAsync(new ProfileCreateParams("Beispiel gross", "beispiel", Model: "gross-1"), Cancel);
        await hub.CreateAsync(client, profile.Id);

        profile.Billing.ShouldBe(Billing.Unknown);
        profile.Startable.ShouldBeTrue();
        hub.Ptys.Last.Start.Arguments.ShouldBe(["chat", "--model", "gross-1"]);
    }

    [Fact]
    public async Task A_model_named_like_a_headless_command_is_refused_for_a_described_cli()
    {
        await using var hub = new HubFixture(host: HostWithBeispiel());
        var client = await hub.ConnectAsync();
        await client.DescribeHarnessAsync(Beispiel, Cancel);

        var failure = await FailsAsync(() => client.CreateProfileAsync(new ProfileCreateParams("Beispiel exec", "beispiel", Model: "exec"), Cancel));

        failure.Code.ShouldBe(ErrorCodes.ProfileInvalid);
        Field(failure).ShouldBe("model");
    }

    [Fact]
    public async Task An_own_profile_binds_a_described_cli_to_a_source_on_this_machine()
    {
        await using var hub = new HubFixture(host: HostWithBeispiel());
        var client = await hub.ConnectAsync();
        await client.DescribeHarnessAsync(Beispiel, Cancel);
        var source = await client.AddSourceAsync(new SourceAddParams("ollama", "Ollama", Local), Cancel);
        hub.Probe.Ollama(Local);
        await client.RefreshSourcesAsync(null, Cancel);

        var profile = await client.CreateProfileAsync(new ProfileCreateParams("Beispiel lokal", "beispiel", source.Id, Qwen), Cancel);
        var session = await hub.CreateAsync(client, profile.Id);

        profile.Billing.ShouldBe(Billing.Local);
        profile.Startable.ShouldBeTrue();
        session.Billing.ShouldBe(Billing.Local);
        var start = hub.Ptys.Last.Start;
        start.Arguments.ShouldBe(["chat", "--model", Qwen]);
        start.Environment["OPENAI_BASE_URL"].ShouldBe(Local + "/v1");
        start.Environment["BEISPIEL_ZUGANG"].ShouldBe(HarnessDescriptionRules.NoKey);
        start.Environment["OPENAI_API_KEY"].ShouldBeNull();
    }

    [Fact]
    public async Task Forgetting_takes_the_cli_out_and_leaves_its_own_profiles_unstartable()
    {
        await using var hub = new HubFixture(host: HostWithBeispiel());
        var client = await hub.ConnectAsync();
        await client.DescribeHarnessAsync(Beispiel, Cancel);
        var own = await client.CreateProfileAsync(new ProfileCreateParams("Beispiel gross", "beispiel", Model: "gross-1"), Cancel);

        await client.ForgetHarnessAsync("beispiel", Cancel);

        var removed = await hub.Notifications.WaitForAsync(Methods.HarnessRemoved);
        removed.GetProperty("harnessId").GetString().ShouldBe("beispiel");
        (await client.ListHarnessesAsync(Cancel)).ShouldNotContain(h => h.Id == "beispiel");
        var profiles = await client.ListProfilesAsync(Cancel);
        profiles.ShouldNotContain(p => p.Id == "beispiel-eigen");
        var left = profiles.Single(p => p.Id == own.Id);
        left.Startable.ShouldBeFalse();
        left.Reason.ShouldNotBeNull().ShouldContain("kennt der Hub nicht");
        (await FailsAsync(() => hub.CreateAsync(client, own.Id))).Code.ShouldBe(ErrorCodes.ProfileNotStartable);
    }

    [Fact]
    public async Task A_cli_with_a_running_session_cannot_be_forgotten()
    {
        await using var hub = new HubFixture(host: HostWithBeispiel());
        var client = await hub.ConnectAsync();
        await client.DescribeHarnessAsync(Beispiel, Cancel);
        var session = await hub.CreateAsync(client, "beispiel-eigen");

        var failure = await FailsAsync(() => client.ForgetHarnessAsync("beispiel", Cancel));

        failure.Code.ShouldBe(ErrorCodes.HarnessBlocked);
        failure.Message.ShouldContain("läuft");
        hub.Ptys.Last.Killed.ShouldBeFalse();
        (await client.ListHarnessesAsync(Cancel)).ShouldContain(h => h.Id == "beispiel");

        hub.Ptys.Last.Exit(0);
        await hub.Notifications.WaitForSessionAsync(s => s.Id == session.Id && s.EndedAt is not null);
        await client.ForgetHarnessAsync("beispiel", Cancel);
        (await client.ListHarnessesAsync(Cancel)).ShouldNotContain(h => h.Id == "beispiel");

        // Die beendete Sitzung bleibt in der Liste, lässt sich aber nicht fortsetzen.
        (await client.ListSessionsAsync(includeEnded: true, Cancel)).ShouldContain(s => s.Id == session.Id);
        await FailsAsync(() => client.ResumeAsync(session.Id, 80, 24, Cancel));
        hub.Ptys.Started.Count.ShouldBe(1);
    }

    [Theory]
    [InlineData("claude", "eingebaut")]
    [InlineData("signal", "eingebaut")]
    [InlineData("gibts-nicht", "kennt der Hub nicht")]
    public async Task Only_an_own_description_can_be_forgotten(string harnessId, string expected)
    {
        await using var hub = new HubFixture();
        var client = await hub.ConnectAsync();

        var failure = await FailsAsync(() => client.ForgetHarnessAsync(harnessId, Cancel));

        failure.Code.ShouldBe(ErrorCodes.HarnessInvalid);
        Field(failure).ShouldBe("harnessId");
        failure.Message.ShouldContain(expected);
    }

    [Fact]
    public async Task The_catalog_next_to_the_program_is_read_at_the_start()
    {
        var dataDir = DataDirWithCatalog(("beispiel.json", Beispiel), ("zweite.json", Small("zweite", "Zweite CLI")));
        await using var hub = new HubFixture(dataDir, HostWithBeispiel());
        var client = await hub.ConnectAsync();

        var harnesses = await client.ListHarnessesAsync(Cancel);

        var beispiel = harnesses.Single(h => h.Id == "beispiel");
        beispiel.Origin.ShouldBe(HarnessOrigin.Catalog);
        beispiel.Version.ShouldBe("3.14.1");
        var zweite = harnesses.Single(h => h.Id == "zweite");
        zweite.Origin.ShouldBe(HarnessOrigin.Catalog);
        zweite.Installed.ShouldBeFalse();
        zweite.Problem.ShouldBeNull();

        // Im Katalog stehen heißt nicht: in der Liste der Profile stehen. Das tut erst, was installiert ist.
        var profiles = await client.ListProfilesAsync(Cancel);
        profiles.ShouldContain(p => p.Id == "beispiel-eigen");
        profiles.ShouldNotContain(p => p.HarnessId == "zweite");
    }

    [Fact]
    public async Task An_own_description_wins_over_the_catalog_and_forgetting_brings_the_catalog_back()
    {
        var dataDir = DataDirWithCatalog(("beispiel.json", Beispiel));
        await using var hub = new HubFixture(dataDir, HostWithBeispiel());
        var client = await hub.ConnectAsync();

        var own = await client.DescribeHarnessAsync(Small("beispiel", "Meine Fassung"), Cancel);
        var listedOnce = (await client.ListHarnessesAsync(Cancel)).Count(h => h.Id == "beispiel");
        await client.ForgetHarnessAsync("beispiel", Cancel);
        var back = (await client.ListHarnessesAsync(Cancel)).Single(h => h.Id == "beispiel");

        own.Origin.ShouldBe(HarnessOrigin.Own);
        own.Name.ShouldBe("Meine Fassung");
        listedOnce.ShouldBe(1);
        back.Origin.ShouldBe(HarnessOrigin.Catalog);
        back.Name.ShouldBe("Beispiel-CLI");
        (await hub.Notifications.WaitForCountAsync(Methods.HarnessChanged, 2)).Count.ShouldBe(2);
        hub.Notifications.All.ShouldNotContain(n => n.Method == Methods.HarnessRemoved);
    }

    [Fact]
    public async Task A_catalog_entry_cannot_be_forgotten()
    {
        var dataDir = DataDirWithCatalog(("beispiel.json", Beispiel));
        await using var hub = new HubFixture(dataDir, HostWithBeispiel());
        var client = await hub.ConnectAsync();

        var failure = await FailsAsync(() => client.ForgetHarnessAsync("beispiel", Cancel));

        failure.Code.ShouldBe(ErrorCodes.HarnessInvalid);
        failure.Message.ShouldContain("Katalog");
        File.Exists(Path.Combine(dataDir, "clis", "beispiel.json")).ShouldBeTrue();
    }

    [Fact]
    public async Task An_invalid_catalog_file_is_listed_with_its_reason_and_never_used()
    {
        var dataDir = DataDirWithCatalog(
            ("kaputt.json", Small("kaputt", "Kaputte CLI", """, "launch": { "arguments": ["--dangerously-skip-permissions"] }""")),
            ("anders.json", Small("nichtanders", "Anders benannt")),
            ("leer.json", "kein json"),
            ("claude.json", Small("claude", "Nachbau")),
            ("Kein Name.json", Small("kein-name", "Kein Name")));
        var host = new FakeHost().Install("claude", "2.1.340 (Claude Code)").Install("kaputt", "1.0.0").Install("anders", "1.0.0");
        await using var hub = new HubFixture(dataDir, host);
        var client = await hub.ConnectAsync();

        var harnesses = await client.ListHarnessesAsync(Cancel);

        var kaputt = harnesses.Single(h => h.Id == "kaputt");
        kaputt.Name.ShouldBe("Kaputte CLI");
        kaputt.Installed.ShouldBeFalse();
        kaputt.Problem.ShouldNotBeNull().ShouldStartWith("launch.arguments:");
        harnesses.Single(h => h.Id == "anders").Problem.ShouldNotBeNull().ShouldContain("nichtanders");
        harnesses.Single(h => h.Id == "leer").Problem.ShouldNotBeNull().ShouldContain("JSON");
        harnesses.Count(h => h.Id == "claude").ShouldBe(1);
        harnesses.Single(h => h.Id == "claude").Origin.ShouldBe(HarnessOrigin.BuiltIn);
        harnesses.ShouldNotContain(h => h.Id == "kein-name" || h.Id == "nichtanders");

        // Nichts daraus wird gesucht, gefragt oder gestartet.
        host.Queries.ShouldNotContain(q => q.Path.Contains("kaputt", StringComparison.Ordinal) || q.Path.Contains("anders", StringComparison.Ordinal));
        (await client.ListProfilesAsync(Cancel)).ShouldNotContain(p => p.HarnessId == "kaputt" || p.HarnessId == "anders");
        (await FailsAsync(() => hub.CreateAsync(client, "kaputt-eigen"))).Code.ShouldBe(ErrorCodes.ProfileNotStartable);
        hub.Ptys.Started.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_stored_description_that_no_longer_passes_the_check_is_listed_and_not_used()
    {
        var dataDir = Directory.CreateTempSubdirectory("tirnanog-test-").FullName;
        using (var store = new SqliteHarnessStore(dataDir))
        {
            // So, als hätte eine ältere Fassung des Hubs sie durchgelassen.
            store.Save("alt", Small("alt", "Alte CLI", """, "launch": { "arguments": ["--print"] }"""));
        }

        await using var hub = new HubFixture(dataDir, new FakeHost().Install("alt", "1.0.0"));
        var client = await hub.ConnectAsync();

        var alt = (await client.ListHarnessesAsync(Cancel)).Single(h => h.Id == "alt");

        alt.Origin.ShouldBe(HarnessOrigin.Own);
        alt.Installed.ShouldBeFalse();
        alt.Problem.ShouldNotBeNull().ShouldContain("--print");
        hub.Host.Queries.ShouldNotContain(q => q.Path.Contains("alt", StringComparison.Ordinal));

        // Vergessen lässt sie sich trotzdem.
        await client.ForgetHarnessAsync("alt", Cancel);
        (await client.ListHarnessesAsync(Cancel)).ShouldNotContain(h => h.Id == "alt");
    }

    [Fact]
    public async Task A_described_cli_has_no_quota_and_no_mcp_but_can_be_a_target_of_the_skill_sync()
    {
        await using var hub = new HubFixture(host: HostWithBeispiel());
        var client = await hub.ConnectAsync();
        await client.DescribeHarnessAsync(Beispiel, Cancel);

        var usage = (await client.ListUsageAsync(Cancel)).Single(u => u.HarnessId == "beispiel");
        var mcp = (await client.McpAsync(Cancel)).Entries.Single(e => e.HarnessId == "beispiel");
        var skills = await client.SkillsStatusAsync(Cancel);

        usage.State.ShouldBe(UsageState.Unsupported);
        usage.Windows.ShouldBeEmpty();
        mcp.State.ShouldBe(McpState.Unsupported);
        mcp.Command.ShouldBeNull();
        skills.Readers.Single(r => r.HarnessId == "beispiel").Reads.ShouldBe(SkillReads.Target);
    }

    [Fact]
    public async Task A_described_cli_that_reads_another_folder_is_no_target_of_the_skill_sync()
    {
        await using var hub = new HubFixture(host: HostWithBeispiel());
        var client = await hub.ConnectAsync();
        await client.DescribeHarnessAsync(Small("beispiel", "Beispiel-CLI", """, "skills": ["~/.beispiel/skills"]"""), Cancel);

        var skills = await client.SkillsStatusAsync(Cancel);

        skills.Readers.Single(r => r.HarnessId == "beispiel").Reads.ShouldBe(SkillReads.None);
    }

    [Fact]
    public async Task The_log_of_the_service_names_the_cli_and_never_the_description()
    {
        await using var hub = new HubFixture(host: HostWithBeispiel());
        var client = await hub.ConnectAsync();

        await client.DescribeHarnessAsync(Beispiel, Cancel);
        await client.ForgetHarnessAsync("beispiel", Cancel);

        var log = await File.ReadAllTextAsync(Path.Combine(hub.DataDir, "logs", "dienst.log"), Cancel);
        log.ShouldContain("harness.describe: beispiel");
        log.ShouldContain("harness.forget: beispiel");
        log.ShouldNotContain("BEISPIEL_ZUGANG");
        log.ShouldNotContain("homepage");
    }
}
