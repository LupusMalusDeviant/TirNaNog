using System.Text;
using TirNaNog.Core;
using TirNaNog.Dienst;
using TirNaNog.Protocol;
using TirNaNog.Tests.Support;

namespace TirNaNog.Tests;

/// <summary>
/// Ein Profil, das schon in der Ablage liegt und die Regeln für Argumente nicht erfüllt – weil es älter ist
/// als die Regel (Vertrag 0004, N45) oder weil die Ablage von Hand geändert wurde. Es bleibt, startet nicht,
/// und der Wert hinter einem Schalter für Zugangsdaten verlässt den Dienst nicht (Plan 0006, Schritt 7).
/// </summary>
public sealed class StoredProfileTests
{
    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    /// <summary>Ein erfundener Wert, den es nur in diesem Lauf gibt.</summary>
    private static string Hidden() => "wert-" + Guid.NewGuid().ToString("N");

    private static Profile Old(string id, string harnessId, params string[] arguments) =>
        new(id, "Altes Profil " + id, harnessId, Billing.Subscription, Startable: false, Reason: null) { Arguments = arguments };

    /// <summary>Ein Datenordner, in dessen Ablage die Profile schon liegen, ohne Prüfung.</summary>
    private static string Seed(params Profile[] profiles)
    {
        var dataDir = Directory.CreateTempSubdirectory("tirnanog-test-").FullName;
        using var store = new SqliteProfileStore(dataDir);
        foreach (var profile in profiles)
        {
            store.Save(profile);
        }

        return dataDir;
    }

    private static async Task<Profile> OnlyAsync(HubClient client, string profileId) =>
        (await client.ListProfilesAsync(Cancel)).Single(p => p.Id == profileId);

    /// <summary>
    /// Alle Mitteilungen bis hierher. Mitteilungen gehen über eine eigene Warteschlange je Client und können
    /// nach der Antwort eines Aufrufs ankommen. Deshalb löst die Methode eine letzte aus und wartet auf sie:
    /// was der Dienst davor geschickt hat, ist dann da.
    /// </summary>
    private static async Task<string> ToldAsync(HubFixture hub, HubClient client)
    {
        var before = hub.Notifications.All.Count(n => n.Method == Methods.McpChanged);
        await client.SetMcpAsync(new McpTarget("mcpmcp", "https://gateway.example/mcp"), Cancel);
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(Cancel);
        timeout.CancelAfter(HubFixture.Limit);
        while (hub.Notifications.All.Count(n => n.Method == Methods.McpChanged) <= before)
        {
            await Task.Delay(20, timeout.Token);
        }

        return string.Join('\n', hub.Notifications.All.Select(n => n.Method + " " + n.Params?.GetRawText()));
    }

    /// <summary>Alles, was von der Ablage auf der Platte liegt, auch das Protokoll daneben.</summary>
    private static string OnDisk(string dataDir)
    {
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        var text = new StringBuilder();
        foreach (var file in Directory.EnumerateFiles(dataDir, "*", SearchOption.AllDirectories))
        {
            using var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var reader = new StreamReader(stream, Encoding.Latin1);
            text.Append(reader.ReadToEnd());
        }

        return text.ToString();
    }

    private static string[] Form(int form, string hidden) => form switch
    {
        0 => ["--api-key", hidden],
        1 => ["--api-key=" + hidden],
        2 => ["--api-key " + hidden],
        3 => ["--verbose", "--hf_token", hidden],
        _ => ["--verbose", "--password  " + hidden, "--add-dir", @"X:\zwei"],
    };

    [Theory]
    [InlineData(0, "--api-key")]
    [InlineData(1, "--api-key")]
    [InlineData(2, "--api-key")]
    [InlineData(3, "--hf_token")]
    [InlineData(4, "--password")]
    public async Task A_stored_profile_with_a_credential_switch_stays_but_neither_starts_nor_shows_its_value(int form, string name)
    {
        var hidden = Hidden();
        var dataDir = Seed(Old("alt", "claude", Form(form, hidden)));
        await using var hub = new HubFixture(dataDir);
        var client = await hub.ConnectAsync();

        var listed = await OnlyAsync(client, "alt");
        var start = await Should.ThrowAsync<RpcException>(() => hub.CreateAsync(client, "alt"));
        await client.ListProfilesAsync(Cancel);

        listed.Startable.ShouldBeFalse();
        listed.Reason.ShouldNotBeNull().ShouldContain(name);
        listed.Reason.ShouldNotContain(hidden);
        string.Join('\n', listed.Arguments).ShouldNotContain(hidden);
        listed.Arguments.ShouldContain(a => a.StartsWith(name, StringComparison.Ordinal));
        listed.Arguments.ShouldContain(a => a.Contains(ProfileRules.Redacted, StringComparison.Ordinal));
        start.Code.ShouldBe(ErrorCodes.ProfileNotStartable);
        start.Message.ShouldContain(name);
        start.Message.ShouldNotContain(hidden);
        hub.Ptys.Started.ShouldBeEmpty();
        (await ToldAsync(hub, client)).ShouldNotContain(hidden);
    }

    [Fact]
    public async Task Only_the_value_is_blacked_out_and_the_other_arguments_stay()
    {
        var hidden = Hidden();
        var dataDir = Seed(Old("alt", "claude", "--verbose", "--api-key", hidden, "--add-dir", @"X:\zwei", "--token=" + hidden));
        await using var hub = new HubFixture(dataDir);
        var client = await hub.ConnectAsync();

        var listed = await OnlyAsync(client, "alt");

        listed.Arguments.ShouldBe(
            ["--verbose", "--api-key", ProfileRules.Redacted, "--add-dir", @"X:\zwei", "--token=" + ProfileRules.Redacted]);
    }

    [Fact]
    public async Task A_change_that_leaves_the_arguments_is_refused_and_one_that_cleans_them_makes_the_profile_start()
    {
        var hidden = Hidden();
        var dataDir = Seed(Old("alt", "claude", "--api-key", hidden));
        await using (var hub = new HubFixture(dataDir))
        {
            var client = await hub.ConnectAsync();

            var renamed = await Should.ThrowAsync<RpcException>(
                () => client.UpdateProfileAsync(new ProfileUpdateParams("alt", Name: "Neu"), Cancel));
            var shown = await OnlyAsync(client, "alt");
            var echoed = await Should.ThrowAsync<RpcException>(
                () => client.UpdateProfileAsync(new ProfileUpdateParams("alt", Arguments: shown.Arguments), Cancel));
            var cleaned = await client.UpdateProfileAsync(new ProfileUpdateParams("alt", Arguments: ["--verbose"]), Cancel);
            var session = await hub.CreateAsync(client, "alt");

            renamed.Code.ShouldBe(ErrorCodes.ProfileInvalid);
            renamed.Message.ShouldContain("--api-key");
            renamed.Message.ShouldNotContain(hidden);
            echoed.Code.ShouldBe(ErrorCodes.ProfileInvalid);
            cleaned.Startable.ShouldBeTrue();
            cleaned.Arguments.ShouldBe(["--verbose"]);
            session.ProfileId.ShouldBe("alt");
            hub.Ptys.Last.Start.Arguments.ShouldContain("--verbose");
            hub.Ptys.Last.Start.Arguments.ShouldNotContain(ProfileRules.Redacted);
            (await ToldAsync(hub, client)).ShouldNotContain(hidden);
        }

        // Nach der Änderung steht der Wert auch nicht mehr in der Ablage.
        OnDisk(dataDir).ShouldNotContain(hidden);
    }

    [Fact]
    public async Task Such_a_profile_can_be_removed_and_its_value_goes_with_it()
    {
        var hidden = Hidden();
        var dataDir = Seed(Old("alt", "claude", "--api-key=" + hidden));
        await using (var hub = new HubFixture(dataDir))
        {
            var client = await hub.ConnectAsync();

            await client.RemoveProfileAsync("alt", Cancel);

            (await client.ListProfilesAsync(Cancel)).ShouldNotContain(p => p.Id == "alt");
            (await ToldAsync(hub, client)).ShouldNotContain(hidden);
        }

        OnDisk(dataDir).ShouldNotContain(hidden);
    }

    [Theory]
    [InlineData("--dangerously-skip-permissions")]
    [InlineData("--yolo")]
    [InlineData("--print")]
    [InlineData("--settings=eigene.json")]
    public async Task A_stored_profile_that_breaks_another_rule_for_arguments_does_not_start_either(string argument)
    {
        var dataDir = Seed(Old("alt", "claude", argument));
        await using var hub = new HubFixture(dataDir);
        var client = await hub.ConnectAsync();

        var listed = await OnlyAsync(client, "alt");
        var start = await Should.ThrowAsync<RpcException>(() => hub.CreateAsync(client, "alt"));

        listed.Startable.ShouldBeFalse();
        listed.Reason.ShouldNotBeNull().ShouldContain(argument.Split('=')[0]);
        listed.Arguments.ShouldBe([argument]);
        start.Code.ShouldBe(ErrorCodes.ProfileNotStartable);
        hub.Ptys.Started.ShouldBeEmpty();
    }

    [Fact]
    public async Task What_a_source_tells_about_such_a_profile_does_not_show_the_value()
    {
        var hidden = Hidden();
        var stored = Old("alt", "claude", "--api-key", hidden) with { SourceId = "ollama", Model = "qwen3-coder:30b", Billing = Billing.Local };
        var dataDir = Seed(stored);
        await using var hub = new HubFixture(dataDir);
        var client = await hub.ConnectAsync();

        // Die Quelle kommt dazu und antwortet: beides meldet der Dienst für jedes Profil, das sie nennt.
        await client.AddSourceAsync(new SourceAddParams("ollama", "Ollama", "http://127.0.0.1:11434"), Cancel);
        hub.Probe.Ollama("http://127.0.0.1:11434");
        await client.RefreshSourcesAsync(null, Cancel);
        var listed = await OnlyAsync(client, "alt");

        listed.SourceId.ShouldBe("ollama");
        listed.Startable.ShouldBeFalse();
        listed.Reason.ShouldNotBeNull().ShouldContain("--api-key");
        var told = await ToldAsync(hub, client);
        told.ShouldContain(Methods.ProfileChanged);
        told.ShouldNotContain(hidden);
    }

    [Fact]
    public async Task A_stored_profile_that_fits_the_rules_is_untouched()
    {
        var dataDir = Seed(Old("alt", "claude", "--verbose", "--max-tokens", "4000"));
        await using var hub = new HubFixture(dataDir);
        var client = await hub.ConnectAsync();

        var listed = await OnlyAsync(client, "alt");
        await hub.CreateAsync(client, "alt");

        listed.Startable.ShouldBeTrue();
        listed.Reason.ShouldBeNull();
        listed.Arguments.ShouldBe(["--verbose", "--max-tokens", "4000"]);
        hub.Ptys.Last.Start.Arguments.ShouldContain("4000");
    }

    /// <summary>Ein Profil in der Ablage mit dieser Umgebung, ohne Prüfung.</summary>
    private static Profile OldWith(params (string Name, string? Value)[] variables) =>
        Old("alt", "claude") with { Environment = variables.ToDictionary(v => v.Name, v => v.Value, StringComparer.OrdinalIgnoreCase) };

    [Theory]
    [InlineData("MAMMUT_API_KEY")]
    [InlineData("HF_TOKEN")]
    [InlineData("dienst_password")]
    [InlineData("ANTHROPIC_API_KEY")]
    public async Task A_stored_profile_with_a_credential_variable_stays_but_neither_starts_nor_shows_its_value(string name)
    {
        var hidden = Hidden();
        var dataDir = Seed(OldWith((name, hidden)));
        await using var hub = new HubFixture(dataDir);
        var client = await hub.ConnectAsync();

        var listed = await OnlyAsync(client, "alt");
        var start = await Should.ThrowAsync<RpcException>(() => hub.CreateAsync(client, "alt"));
        await client.ListProfilesAsync(Cancel);

        listed.Startable.ShouldBeFalse();
        listed.Reason.ShouldNotBeNull().ShouldContain(name);
        listed.Reason.ShouldNotContain(hidden);
        listed.Environment[name].ShouldBe(ProfileRules.Redacted);
        start.Code.ShouldBe(ErrorCodes.ProfileNotStartable);
        start.Message.ShouldContain(name);
        start.Message.ShouldNotContain(hidden);
        hub.Ptys.Started.ShouldBeEmpty();
        (await ToldAsync(hub, client)).ShouldNotContain(hidden);
    }

    [Fact]
    public async Task Only_the_value_of_a_credential_variable_is_blacked_out_and_the_other_variables_stay()
    {
        var hidden = Hidden();
        var dataDir = Seed(OldWith(("EDITOR", "code"), ("MAMMUT_TOKEN", hidden), ("HTTP_PROXY", null), ("OPENAI_API_KEY", null)));
        await using var hub = new HubFixture(dataDir);
        var client = await hub.ConnectAsync();

        var listed = await OnlyAsync(client, "alt");

        listed.Environment.OrderBy(v => v.Key, StringComparer.Ordinal).Select(v => (v.Key, v.Value)).ShouldBe(
            [("EDITOR", "code"), ("HTTP_PROXY", null), ("MAMMUT_TOKEN", ProfileRules.Redacted), ("OPENAI_API_KEY", null)]);
    }

    [Fact]
    public async Task A_change_that_leaves_the_environment_is_refused_and_one_that_cleans_it_makes_the_profile_start()
    {
        var hidden = Hidden();
        var dataDir = Seed(OldWith(("MAMMUT_TOKEN", hidden)));
        await using (var hub = new HubFixture(dataDir))
        {
            var client = await hub.ConnectAsync();

            var renamed = await Should.ThrowAsync<RpcException>(
                () => client.UpdateProfileAsync(new ProfileUpdateParams("alt", Name: "Neu"), Cancel));
            var shown = await OnlyAsync(client, "alt");
            var echoed = await Should.ThrowAsync<RpcException>(
                () => client.UpdateProfileAsync(new ProfileUpdateParams("alt", Environment: shown.Environment), Cancel));
            var cleaned = await client.UpdateProfileAsync(
                new ProfileUpdateParams("alt", Environment: new Dictionary<string, string?> { ["EDITOR"] = "code" }), Cancel);
            var session = await hub.CreateAsync(client, "alt");

            renamed.Code.ShouldBe(ErrorCodes.ProfileInvalid);
            renamed.Message.ShouldContain("MAMMUT_TOKEN");
            renamed.Message.ShouldNotContain(hidden);
            echoed.Code.ShouldBe(ErrorCodes.ProfileInvalid);
            cleaned.Startable.ShouldBeTrue();
            cleaned.Environment.ShouldHaveSingleItem().Value.ShouldBe("code");
            session.ProfileId.ShouldBe("alt");
            hub.Ptys.Last.Start.Environment["EDITOR"].ShouldBe("code");
            hub.Ptys.Last.Start.Environment.Keys.ShouldNotContain("MAMMUT_TOKEN");
            (await ToldAsync(hub, client)).ShouldNotContain(hidden);
        }

        // Nach der Änderung steht der Wert auch nicht mehr in der Ablage.
        OnDisk(dataDir).ShouldNotContain(hidden);
    }

    [Theory]
    [InlineData("ANTHROPIC_BASE_URL", "http://127.0.0.1:9")]
    [InlineData("CLAUDE_CODE_USE_BEDROCK", "1")]
    [InlineData("TIRNANOG_PIPE", "andere")]
    [InlineData("1FALSCH", "x")]
    public async Task A_stored_profile_that_breaks_another_rule_for_the_environment_does_not_start_either(string name, string value)
    {
        var dataDir = Seed(OldWith((name, value)));
        await using var hub = new HubFixture(dataDir);
        var client = await hub.ConnectAsync();

        var listed = await OnlyAsync(client, "alt");
        var start = await Should.ThrowAsync<RpcException>(() => hub.CreateAsync(client, "alt"));

        listed.Startable.ShouldBeFalse();
        listed.Reason.ShouldNotBeNull().ShouldContain(name);
        listed.Reason.ShouldContain("Umgebung");

        // Kein Name für Zugangsdaten: der Wert bleibt sichtbar, damit der Nutzer sieht, was er ändern muss.
        listed.Environment[name].ShouldBe(value);
        start.Code.ShouldBe(ErrorCodes.ProfileNotStartable);
        hub.Ptys.Started.ShouldBeEmpty();
    }

    [Fact]
    public async Task What_a_source_tells_about_a_profile_with_a_credential_variable_does_not_show_the_value()
    {
        var hidden = Hidden();
        var stored = OldWith(("MAMMUT_TOKEN", hidden)) with { SourceId = "ollama", Model = "qwen3-coder:30b", Billing = Billing.Local };
        var dataDir = Seed(stored);
        await using var hub = new HubFixture(dataDir);
        var client = await hub.ConnectAsync();

        // Die Quelle kommt dazu und antwortet: beides meldet der Dienst für jedes Profil, das sie nennt.
        await client.AddSourceAsync(new SourceAddParams("ollama", "Ollama", "http://127.0.0.1:11434"), Cancel);
        hub.Probe.Ollama("http://127.0.0.1:11434");
        await client.RefreshSourcesAsync(null, Cancel);
        var listed = await OnlyAsync(client, "alt");

        listed.Startable.ShouldBeFalse();
        listed.Reason.ShouldNotBeNull().ShouldContain("MAMMUT_TOKEN");
        var told = await ToldAsync(hub, client);
        told.ShouldContain(Methods.ProfileChanged);
        told.ShouldNotContain(hidden);
    }

    [Fact]
    public async Task A_stored_profile_whose_environment_fits_the_rules_is_untouched()
    {
        var dataDir = Seed(OldWith(("EDITOR", "code"), ("OPENAI_API_KEY", null)));
        await using var hub = new HubFixture(dataDir);
        var client = await hub.ConnectAsync();

        var listed = await OnlyAsync(client, "alt");
        await hub.CreateAsync(client, "alt");

        listed.Startable.ShouldBeTrue();
        listed.Reason.ShouldBeNull();
        listed.Environment["EDITOR"].ShouldBe("code");
        listed.Environment["OPENAI_API_KEY"].ShouldBeNull();
        hub.Ptys.Last.Start.Environment["EDITOR"].ShouldBe("code");
    }
}
