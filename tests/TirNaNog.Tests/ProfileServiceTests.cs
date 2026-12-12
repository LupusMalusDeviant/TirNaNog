using System.Text.Json;
using TirNaNog.Core;
using TirNaNog.Protocol;
using TirNaNog.Tests.Support;

namespace TirNaNog.Tests;

/// <summary>
/// Tests für die Profile im Dienst gegen Vertrag 0004 (Regeln 18 bis 25): über die echte Pipe, mit dem echten
/// Client. Die CLIs und die Quellen sind Attrappen; gestartet wird nur in ein Pseudo-Terminal aus dem Test.
/// </summary>
public sealed class ProfileServiceTests
{
    private const string Local = "http://127.0.0.1:11434";

    private const string Qwen = "qwen3-coder:30b";

    private const string Kimi = "kimi-k3:cloud";

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    private static async Task<RpcException> FailsAsync(Func<Task> call) => await Should.ThrowAsync<RpcException>(call);

    /// <summary>Ein Dienst mit einem Ollama, das antwortet und zwei Modelle führt: eines hier, eines im Netz.</summary>
    private static async Task<(HubFixture Hub, HubClient Client)> WithOllamaAsync(FakeHost? host = null, bool answers = true)
    {
        var hub = new HubFixture(host: host);
        var client = await hub.ConnectAsync();
        await client.AddSourceAsync(new SourceAddParams("ollama", "Ollama", Local), Cancel);
        if (answers)
        {
            hub.Probe.Ollama(Local);
            await client.RefreshSourcesAsync(null, Cancel);
        }

        return (hub, client);
    }

    private static async Task<Profile> OnlyAsync(HubClient client, string profileId) =>
        (await client.ListProfilesAsync(Cancel)).Single(p => p.Id == profileId);

    private static async Task<Profile> WaitForProfileAsync(NotificationLog log, Func<Profile, bool> predicate)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(Cancel);
        timeout.CancelAfter(HubFixture.Limit);
        while (true)
        {
            foreach (var (method, parameters) in log.All)
            {
                if (method == Methods.ProfileChanged
                    && parameters?.Deserialize(ProtocolJson.Default.Profile) is { } profile
                    && predicate(profile))
                {
                    return profile;
                }
            }

            await Task.Delay(15, timeout.Token);
        }
    }

    /// <summary>Wartet, bis das Letzte, was die Clients von diesem Profil gehört haben, die Bedingung erfüllt.</summary>
    private static async Task<Profile> WaitForLatestAsync(NotificationLog log, string profileId, Func<Profile, bool> predicate)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(Cancel);
        timeout.CancelAfter(HubFixture.Limit);
        while (true)
        {
            var latest = log.All
                .Where(n => n.Method == Methods.ProfileChanged)
                .Select(n => n.Params?.Deserialize(ProtocolJson.Default.Profile))
                .LastOrDefault(p => p?.Id == profileId);
            if (latest is not null && predicate(latest))
            {
                return latest;
            }

            await Task.Delay(15, timeout.Token);
        }
    }

    private static string? Field(RpcException error) =>
        error.Data is { } data && data.TryGetProperty("field", out var field) ? field.GetString() : null;

    [Fact]
    public async Task The_built_in_profiles_come_first_and_cannot_be_changed_or_removed()
    {
        await using var hub = new HubFixture();
        var client = await hub.ConnectAsync();

        var profiles = await client.ListProfilesAsync(Cancel);

        profiles.Select(p => p.Id).ShouldBe(["claude-abo", "codex-abo", "opencode-abo", "agy-abo", "generic-shell", "signal-abo"]);
        profiles.ShouldAllBe(p => p.BuiltIn && p.SourceId == null && p.Model == null && p.Arguments.Count == 0);

        // Vertrag 0004, N44: über ein Abo laufen nur die CLIs eines Anbieters; OpenCode über seine eigene Anmeldung.
        profiles.Single(p => p.Id == "claude-abo").Billing.ShouldBe(Billing.Subscription);
        profiles.Single(p => p.Id == "codex-abo").Billing.ShouldBe(Billing.Subscription);
        profiles.Single(p => p.Id == "agy-abo").Billing.ShouldBe(Billing.Subscription);
        profiles.Single(p => p.Id == "opencode-abo").Billing.ShouldBe(Billing.Unknown);
        profiles.Single(p => p.Id == "opencode-abo").Name.ShouldBe("OpenCode (eigene Anmeldung)");
        var update = await FailsAsync(() => client.UpdateProfileAsync(new ProfileUpdateParams("claude-abo", Name: "Meins"), Cancel));
        var remove = await FailsAsync(() => client.RemoveProfileAsync("claude-abo", Cancel));
        update.Code.ShouldBe(ErrorCodes.ProfileInvalid);
        update.Message.ShouldContain("eingebaut", Case.Insensitive);
        remove.Code.ShouldBe(ErrorCodes.ProfileInvalid);
        (await client.ListProfilesAsync(Cancel)).Count.ShouldBe(6);
    }

    [Fact]
    public async Task An_own_profile_without_a_source_runs_on_the_subscription_and_survives_a_restart()
    {
        var dataDir = Directory.CreateTempSubdirectory("tirnanog-test-").FullName;
        string id;
        await using (var hub = new HubFixture(dataDir))
        {
            var client = await hub.ConnectAsync();

            var created = await client.CreateProfileAsync(
                new ProfileCreateParams(
                    "  Claude leise ",
                    "claude",
                    Arguments: ["--verbose", "--add-dir", @"X:\zwei"],
                    Environment: new Dictionary<string, string?> { ["HTTP_PROXY"] = null, ["MAX_THINKING_TOKENS"] = "0" }),
                Cancel);

            id = created.Id;
            id.ShouldBe("claude-leise");
            created.Name.ShouldBe("Claude leise");
            created.Billing.ShouldBe(Billing.Subscription);
            created.BuiltIn.ShouldBeFalse();
            created.Startable.ShouldBeTrue();
            created.Reason.ShouldBeNull();
            (await WaitForProfileAsync(hub.Notifications, p => p.Id == id)).Arguments.ShouldBe(["--verbose", "--add-dir", @"X:\zwei"]);
        }

        await using (var again = new HubFixture(dataDir))
        {
            var client = await again.ConnectAsync();

            var loaded = await OnlyAsync(client, id);

            loaded.Name.ShouldBe("Claude leise");
            loaded.Arguments.ShouldBe(["--verbose", "--add-dir", @"X:\zwei"]);
            loaded.Environment.ShouldContainKeyAndValue("HTTP_PROXY", null);
            loaded.Environment["MAX_THINKING_TOKENS"].ShouldBe("0");
            loaded.Startable.ShouldBeTrue();
        }

        try
        {
            Directory.Delete(dataDir, recursive: true);
        }
        catch (IOException)
        {
            // SQLite gibt die Datei unter Windows manchmal erst später frei.
        }
    }

    [Fact]
    public async Task A_second_profile_with_a_similar_name_gets_its_own_id_and_the_same_name_is_refused()
    {
        await using var hub = new HubFixture();
        var client = await hub.ConnectAsync();
        await client.CreateProfileAsync(new ProfileCreateParams("Claude: leise", "claude"), Cancel);

        var second = await client.CreateProfileAsync(new ProfileCreateParams("Claude leise", "claude"), Cancel);
        var same = await FailsAsync(() => client.CreateProfileAsync(new ProfileCreateParams("claude LEISE", "claude"), Cancel));
        var builtIn = await FailsAsync(() => client.CreateProfileAsync(new ProfileCreateParams("Claude Code (Abo)", "claude"), Cancel));

        second.Id.ShouldBe("claude-leise-2");
        Field(same).ShouldBe("name");
        Field(builtIn).ShouldBe("name");
    }

    [Fact]
    public async Task Create_refuses_what_does_not_fit_names_the_field_and_stores_nothing()
    {
        var (hub, client) = await WithOllamaAsync();
        await using var _ = hub;
        hub.Signals.HasModelSwitch = false;

        async Task RefusedAsync(ProfileCreateParams parameters, string field)
        {
            var error = await FailsAsync(() => client.CreateProfileAsync(parameters, Cancel));
            error.Code.ShouldBe(ErrorCodes.ProfileInvalid, parameters.ToString());
            Field(error).ShouldBe(field, parameters.ToString());
            error.Data!.Value.GetProperty("reason").GetString().ShouldBe(error.Message);
            error.Message.ShouldNotBeNullOrWhiteSpace();
        }

        await RefusedAsync(new ProfileCreateParams("  ", "claude"), "name");
        await RefusedAsync(new ProfileCreateParams(new string('n', ProfileRules.MaxNameLength + 1), "claude"), "name");
        await RefusedAsync(new ProfileCreateParams("X", "gibts-nicht"), "harnessId");
        await RefusedAsync(new ProfileCreateParams("X", "claude", "fehlt", Qwen), "sourceId");
        await RefusedAsync(new ProfileCreateParams("X", "claude", "ollama"), "model");
        await RefusedAsync(new ProfileCreateParams("X", "generic", "ollama", Qwen), "sourceId");
        await RefusedAsync(new ProfileCreateParams("X", "generic", Model: "x"), "model");
        await RefusedAsync(new ProfileCreateParams("X", "opencode", Model: "x"), "model");
        await RefusedAsync(new ProfileCreateParams("X", "signal", Model: "x"), "model");
        await RefusedAsync(new ProfileCreateParams("X", "claude", Model: "--dangerously-skip-permissions"), "model");
        await RefusedAsync(new ProfileCreateParams("X", "claude", Arguments: ["-p"]), "arguments");
        await RefusedAsync(new ProfileCreateParams("X", "codex", Arguments: ["exec"]), "arguments");
        await RefusedAsync(new ProfileCreateParams("X", "claude", Arguments: ["--dangerously-skip-permissions"]), "arguments");
        await RefusedAsync(new ProfileCreateParams("X", "claude", Arguments: ["mach das"]), "arguments");
        await RefusedAsync(new ProfileCreateParams("X", "claude", Arguments: ["--model", "opus"]), "arguments");
        await RefusedAsync(
            new ProfileCreateParams("X", "claude", Environment: new Dictionary<string, string?> { ["GITHUB_TOKEN"] = "x" }),
            "environment");
        await RefusedAsync(
            new ProfileCreateParams("X", "claude", Environment: new Dictionary<string, string?> { ["ANTHROPIC_BASE_URL"] = "http://x" }),
            "environment");
        await RefusedAsync(
            new ProfileCreateParams("X", "claude", Environment: new Dictionary<string, string?> { ["TIRNANOG_TOKEN"] = null }),
            "environment");

        (await client.ListProfilesAsync(Cancel)).ShouldAllBe(p => p.BuiltIn);
        hub.Notifications.All.ShouldAllBe(n => n.Method != Methods.ProfileChanged);
    }

    [Fact]
    public async Task A_profile_with_a_source_is_startable_only_while_the_source_runs_and_lists_the_model()
    {
        var (hub, client) = await WithOllamaAsync(answers: false);
        await using var _ = hub;

        var created = await client.CreateProfileAsync(new ProfileCreateParams("Claude lokal", "claude", "ollama", Qwen), Cancel);

        created.Startable.ShouldBeFalse();
        created.Reason.ShouldBe("Die Quelle Ollama läuft nicht.");
        created.Billing.ShouldBe(Billing.Local);

        // Die Quelle antwortet: das Profil wird startbar, und die Clients erfahren es ohne eigene Frage.
        hub.Probe.Ollama(Local);
        await client.RefreshSourcesAsync("ollama", Cancel);
        var ready = await WaitForLatestAsync(hub.Notifications, created.Id, p => p.Startable);
        ready.Reason.ShouldBeNull();
        (await OnlyAsync(client, created.Id)).Startable.ShouldBeTrue();

        // Und wieder still: nicht mehr startbar, mit Grund.
        hub.Probe.Silence(Local);
        await client.RefreshSourcesAsync("ollama", Cancel);
        var gone = await WaitForLatestAsync(hub.Notifications, created.Id, p => !p.Startable);
        hub.Notifications.All.Count(n => n.Method == Methods.ProfileChanged).ShouldBe(3);
        gone.Reason.ShouldBe("Die Quelle Ollama läuft nicht.");
    }

    [Fact]
    public async Task A_model_the_source_does_not_list_makes_the_profile_not_startable()
    {
        // B4: kein stilles Nachladen eines Modells, das der Quelle fehlt.
        var (hub, client) = await WithOllamaAsync();
        await using var _ = hub;

        var profile = await client.CreateProfileAsync(new ProfileCreateParams("Fehlt", "claude", "ollama", "fehlt:1b"), Cancel);

        profile.Startable.ShouldBeFalse();
        profile.Reason.ShouldBe("Die Quelle Ollama führt das Modell fehlt:1b nicht.");
        var error = await FailsAsync(() => hub.CreateAsync(client, profile.Id));
        error.Code.ShouldBe(ErrorCodes.ProfileNotStartable);
        error.Message.ShouldBe(profile.Reason);
        hub.Ptys.Started.ShouldBeEmpty();
    }

    [Fact]
    public async Task Billing_is_local_for_a_model_on_this_machine_and_remote_for_one_the_source_passes_on()
    {
        var (hub, client) = await WithOllamaAsync();
        await using var _ = hub;

        var local = await client.CreateProfileAsync(new ProfileCreateParams("Hier", "claude", "ollama", Qwen), Cancel);
        var remote = await client.CreateProfileAsync(new ProfileCreateParams("Netz", "claude", "ollama", Kimi), Cancel);

        local.Billing.ShouldBe(Billing.Local);
        remote.Billing.ShouldBe(Billing.Remote);
        local.Startable.ShouldBeTrue();
        remote.Startable.ShouldBeTrue();

        // Auch wenn die Quelle gerade nicht antwortet, bleibt „ins Netz" stehen: zuletzt so gesehen.
        hub.Probe.Silence(Local);
        await client.RefreshSourcesAsync("ollama", Cancel);
        var silent = await OnlyAsync(client, remote.Id);
        silent.Billing.ShouldBe(Billing.Remote);
        silent.Startable.ShouldBeFalse();
    }

    [Fact]
    public async Task A_cli_that_cannot_speak_to_the_source_gives_a_profile_that_exists_but_cannot_start()
    {
        var (hub, client) = await WithOllamaAsync();
        await using var _ = hub;
        await client.AddSourceAsync(new SourceAddParams("strata", "Strata", "http://127.0.0.1:18787"), Cancel);

        var agy = await client.CreateProfileAsync(new ProfileCreateParams("AGY lokal", "agy", "ollama", Qwen), Cancel);
        var codex = await client.CreateProfileAsync(new ProfileCreateParams("Codex Strata", "codex", "strata", "qwen"), Cancel);
        var codexOllama = await client.CreateProfileAsync(new ProfileCreateParams("Codex Ollama", "codex", "ollama", Qwen), Cancel);

        // Was sich nie von selbst ändert, steht vor dem, was der Nutzer beheben kann.
        agy.Startable.ShouldBeFalse();
        agy.Reason.ShouldBe("AGY lässt sich an keine lokale Quelle binden.");
        codex.Startable.ShouldBeFalse();
        codex.Reason.ShouldBe("Codex braucht OpenAI Responses; das spricht die Quelle Strata nicht.");
        codexOllama.Startable.ShouldBeFalse();
        codexOllama.Reason.ShouldBe("Codex ist auf diesem Rechner nicht installiert.");
    }

    [Fact]
    public async Task A_session_started_with_a_bound_profile_gets_source_model_arguments_and_environment()
    {
        var host = new FakeHost().Install("claude", "2.1.340 (Claude Code)");
        host.Variables["ANTHROPIC_API_KEY"] = "gesetzt";
        var (hub, client) = await WithOllamaAsync(host);
        await using var _ = hub;
        var profile = await client.CreateProfileAsync(
            new ProfileCreateParams(
                "Claude lokal",
                "claude",
                "ollama",
                Qwen,
                ["--verbose"],
                new Dictionary<string, string?> { ["MAX_THINKING_TOKENS"] = "0" }),
            Cancel);

        var session = await hub.CreateAsync(client, profile.Id);

        session.ProfileId.ShouldBe("claude-lokal");
        session.Billing.ShouldBe(Billing.Local);
        session.SourceId.ShouldBe("ollama");
        session.Model.ShouldBe(Qwen);
        var start = hub.Ptys.Last.Start;
        start.Arguments.ShouldContain("--verbose");
        start.Arguments.SkipWhile(a => a != "--model").Take(2).ShouldBe(["--model", Qwen]);
        start.Environment["ANTHROPIC_BASE_URL"].ShouldBe(Local);
        start.Environment["CLAUDE_CODE_SUBAGENT_MODEL"].ShouldBe(Qwen);
        start.Environment["MAX_THINKING_TOKENS"].ShouldBe("0");
        start.Environment.ShouldContainKeyAndValue("ANTHROPIC_API_KEY", null);
        SubscriptionGuard.FindHeadlessSwitch(start.Arguments).ShouldBeNull();
    }

    [Fact]
    public async Task The_first_start_from_a_fresh_service_asks_the_source_before_it_decides()
    {
        // Ohne verbundene Oberfläche fragt der Dienst nicht von selbst; ein Start von der Befehlszeile darf
        // daran nicht scheitern.
        var dataDir = Directory.CreateTempSubdirectory("tirnanog-test-").FullName;
        await using (var first = new HubFixture(dataDir))
        {
            var setup = await first.ConnectAsync();
            await setup.AddSourceAsync(new SourceAddParams("ollama", "Ollama", Local), Cancel);
            first.Signals.SourceApi = SourceApis.Anthropic;
            await setup.CreateProfileAsync(new ProfileCreateParams("Signal lokal", "signal", "ollama", Qwen), Cancel);
        }

        await using (var hub = new HubFixture(dataDir))
        {
            hub.Signals.SourceApi = SourceApis.Anthropic;
            hub.Probe.Ollama(Local);
            var client = await hub.ConnectAsync();

            var session = await hub.CreateAsync(client, "signal-lokal");

            session.SourceId.ShouldBe("ollama");
            var request = hub.Signals.LastRequest.ShouldNotBeNull();
            request.Source.ShouldNotBeNull().Address.ShouldBe(Local);
            request.Source.Kind.ShouldBe("ollama");
            request.Model.ShouldBe(Qwen);
        }

        try
        {
            Directory.Delete(dataDir, recursive: true);
        }
        catch (IOException)
        {
            // SQLite gibt die Datei unter Windows manchmal erst später frei.
        }
    }

    [Fact]
    public async Task A_subscription_profile_may_name_a_model_and_stays_a_subscription_session()
    {
        // E5 a.
        await using var hub = new HubFixture();
        var client = await hub.ConnectAsync();
        var profile = await client.CreateProfileAsync(new ProfileCreateParams("Claude anders", "claude", Model: "anderes-modell"), Cancel);

        var session = await hub.CreateAsync(client, profile.Id);

        profile.Billing.ShouldBe(Billing.Subscription);
        session.Billing.ShouldBe(Billing.Subscription);
        session.SourceId.ShouldBeNull();
        session.Model.ShouldBe("anderes-modell");
        var start = hub.Ptys.Last.Start;
        start.Arguments.SkipWhile(a => a != "--model").Take(2).ShouldBe(["--model", "anderes-modell"]);
        start.Environment.Keys.ShouldNotContain("ANTHROPIC_BASE_URL");
    }

    [Fact]
    public async Task A_built_in_session_says_what_it_runs_on_too()
    {
        await using var hub = new HubFixture();
        var client = await hub.ConnectAsync();

        var session = await hub.CreateAsync(client, "generic-shell");

        session.Billing.ShouldBe(Billing.Local);
        session.SourceId.ShouldBeNull();
        session.Model.ShouldBeNull();
        (await hub.CreateAsync(client)).Billing.ShouldBe(Billing.Subscription);
    }

    [Fact]
    public async Task Update_changes_what_is_named_and_an_empty_source_takes_it_away()
    {
        var (hub, client) = await WithOllamaAsync();
        await using var _ = hub;
        var profile = await client.CreateProfileAsync(
            new ProfileCreateParams("Claude lokal", "claude", "ollama", Kimi, ["--verbose"]), Cancel);
        profile.Billing.ShouldBe(Billing.Remote);

        var renamed = await client.UpdateProfileAsync(new ProfileUpdateParams(profile.Id, Name: "Claude Kimi"), Cancel);
        var other = await client.UpdateProfileAsync(new ProfileUpdateParams(profile.Id, Model: Qwen, Arguments: []), Cancel);
        var freed = await client.UpdateProfileAsync(new ProfileUpdateParams(profile.Id, SourceId: string.Empty, Model: string.Empty), Cancel);

        // Die Kennung bleibt: Sitzungen nennen sie.
        renamed.Id.ShouldBe(profile.Id);
        renamed.Name.ShouldBe("Claude Kimi");
        renamed.Model.ShouldBe(Kimi);
        renamed.Billing.ShouldBe(Billing.Remote);
        renamed.Arguments.ShouldBe(["--verbose"]);
        other.Model.ShouldBe(Qwen);
        other.Billing.ShouldBe(Billing.Local);
        other.Arguments.ShouldBeEmpty();
        freed.SourceId.ShouldBeNull();
        freed.Model.ShouldBeNull();
        freed.Billing.ShouldBe(Billing.Subscription);
        (await OnlyAsync(client, profile.Id)).Name.ShouldBe("Claude Kimi");

        // Ohne Quelle folgt die Abrechnung der CLI, nicht dem, was vorher galt.
        var shell = await client.UpdateProfileAsync(new ProfileUpdateParams(profile.Id, HarnessId: "generic"), Cancel);
        shell.Billing.ShouldBe(Billing.Local);
    }

    [Fact]
    public async Task Renaming_a_profile_while_its_source_is_silent_keeps_what_it_runs_on()
    {
        var (hub, client) = await WithOllamaAsync();
        await using var _ = hub;
        var profile = await client.CreateProfileAsync(new ProfileCreateParams("Netz", "claude", "ollama", Kimi), Cancel);
        hub.Probe.Silence(Local);
        await client.RefreshSourcesAsync("ollama", Cancel);

        var renamed = await client.UpdateProfileAsync(new ProfileUpdateParams(profile.Id, Name: "Netz zwei"), Cancel);

        renamed.Billing.ShouldBe(Billing.Remote);
        renamed.Startable.ShouldBeFalse();
    }

    [Fact]
    public async Task Update_checks_the_whole_profile_again()
    {
        var (hub, client) = await WithOllamaAsync();
        await using var _ = hub;
        var profile = await client.CreateProfileAsync(new ProfileCreateParams("Claude lokal", "claude", "ollama", Qwen), Cancel);

        var noModel = await FailsAsync(() => client.UpdateProfileAsync(new ProfileUpdateParams(profile.Id, Model: string.Empty), Cancel));
        var shell = await FailsAsync(() => client.UpdateProfileAsync(new ProfileUpdateParams(profile.Id, HarnessId: "generic"), Cancel));
        var headless = await FailsAsync(() => client.UpdateProfileAsync(new ProfileUpdateParams(profile.Id, Arguments: ["--print"]), Cancel));
        var unknown = await FailsAsync(() => client.UpdateProfileAsync(new ProfileUpdateParams("fehlt", Name: "x"), Cancel));

        Field(noModel).ShouldBe("model");
        Field(shell).ShouldBe("sourceId");
        Field(headless).ShouldBe("arguments");
        Field(unknown).ShouldBe("profileId");
        (await OnlyAsync(client, profile.Id)).ShouldSatisfyAllConditions(
            p => p.Model.ShouldBe(Qwen),
            p => p.HarnessId.ShouldBe("claude"),
            p => p.Arguments.ShouldBeEmpty());
    }

    [Fact]
    public async Task A_change_applies_from_the_next_start_and_a_profile_in_use_cannot_be_removed()
    {
        // Regel 25.
        await using var hub = new HubFixture();
        hub.Signals.PresetSession = "sitzung-der-cli";
        var client = await hub.ConnectAsync();
        var profile = await client.CreateProfileAsync(new ProfileCreateParams("Signal eins", "signal", Model: "eins"), Cancel);
        var session = await hub.CreateAsync(client, profile.Id);

        await client.UpdateProfileAsync(new ProfileUpdateParams(profile.Id, Model: "zwei"), Cancel);
        var refused = await FailsAsync(() => client.RemoveProfileAsync(profile.Id, Cancel));

        (await client.GetSessionAsync(session.Id, Cancel)).Model.ShouldBe("eins");
        refused.Code.ShouldBe(ErrorCodes.ProfileInvalid);
        refused.Message.ShouldContain(session.Title);

        // Nach dem Ende der Sitzung geht das Löschen; fortsetzen lässt sie sich danach nicht mehr.
        hub.Ptys.Last.Exit(0);
        await hub.Notifications.WaitForSessionAsync(s => s.Id == session.Id && s.EndedAt is not null);
        await client.RemoveProfileAsync(profile.Id, Cancel);

        (await hub.Notifications.WaitForAsync(Methods.ProfileRemoved)).GetProperty("profileId").GetString().ShouldBe(profile.Id);
        (await client.ListProfilesAsync(Cancel)).ShouldAllBe(p => p.Id != profile.Id);
        (await client.ListSessionsAsync(includeEnded: true, Cancel)).ShouldContain(s => s.Id == session.Id);
        var resume = await FailsAsync(() => client.ResumeAsync(session.Id, 80, 24, Cancel));
        resume.Code.ShouldBe(ErrorCodes.ProfileNotStartable);
        resume.Message.ShouldContain("gibt es nicht mehr");
    }

    [Fact]
    public async Task A_resumed_session_starts_with_the_profile_as_it_is_now()
    {
        await using var hub = new HubFixture();
        hub.Signals.PresetSession = "sitzung-der-cli";
        var client = await hub.ConnectAsync();
        var profile = await client.CreateProfileAsync(new ProfileCreateParams("Signal eins", "signal", Model: "eins"), Cancel);
        var session = await hub.CreateAsync(client, profile.Id);
        hub.Ptys.Last.Exit(0);
        await hub.Notifications.WaitForSessionAsync(s => s.Id == session.Id && s.EndedAt is not null);
        await client.UpdateProfileAsync(new ProfileUpdateParams(profile.Id, Model: "zwei"), Cancel);

        var resumed = await client.ResumeAsync(session.Id, 80, 24, Cancel);

        resumed.Model.ShouldBe("zwei");
        hub.Signals.LastRequest.ShouldNotBeNull().Model.ShouldBe("zwei");
    }

    [Fact]
    public async Task A_source_a_profile_names_cannot_be_removed_until_the_profile_is_gone()
    {
        var (hub, client) = await WithOllamaAsync();
        await using var _ = hub;
        var profile = await client.CreateProfileAsync(new ProfileCreateParams("Claude lokal", "claude", "ollama", Qwen), Cancel);

        var refused = await FailsAsync(() => client.RemoveSourceAsync("ollama", Cancel));
        await client.RemoveProfileAsync(profile.Id, Cancel);
        await client.RemoveSourceAsync("ollama", Cancel);

        refused.Code.ShouldBe(ErrorCodes.SourceInvalid);
        (await client.ListSourcesAsync(Cancel)).ShouldBeEmpty();
    }

    [Fact]
    public async Task An_unknown_profile_cannot_start_a_session()
    {
        await using var hub = new HubFixture();
        var client = await hub.ConnectAsync();

        var error = await FailsAsync(() => hub.CreateAsync(client, "fehlt"));
        var remove = await FailsAsync(() => client.RemoveProfileAsync("fehlt", Cancel));

        error.Code.ShouldBe(ErrorCodes.ProfileNotStartable);
        Field(remove).ShouldBe("profileId");
    }

    [Fact]
    public async Task Nothing_a_profile_holds_looks_like_a_credential_in_the_store()
    {
        // Der Hub speichert keine Zugangsdaten (Regel 23): was in der Ablage steht, ist durch die Prüfung gegangen.
        var dataDir = Directory.CreateTempSubdirectory("tirnanog-test-").FullName;
        await using (var hub = new HubFixture(dataDir))
        {
            var client = await hub.ConnectAsync();
            await FailsAsync(() => client.CreateProfileAsync(
                new ProfileCreateParams("X", "claude", Environment: new Dictionary<string, string?> { ["OPENAI_API_KEY"] = "streng-vertraulich" }),
                Cancel));
            await client.CreateProfileAsync(
                new ProfileCreateParams("Y", "claude", Environment: new Dictionary<string, string?> { ["OPENAI_API_KEY"] = null }), Cancel);
        }

        var bytes = await File.ReadAllBytesAsync(Path.Combine(dataDir, "tirnanog.db"), Cancel);
        System.Text.Encoding.UTF8.GetString(bytes).ShouldNotContain("streng-vertraulich");
        try
        {
            Directory.Delete(dataDir, recursive: true);
        }
        catch (IOException)
        {
            // SQLite gibt die Datei unter Windows manchmal erst später frei.
        }
    }
}
