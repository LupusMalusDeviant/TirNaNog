using System.Text.Json;
using TirNaNog.Core;
using TirNaNog.Protocol;
using TirNaNog.Tests.Support;

namespace TirNaNog.Tests;

/// <summary>
/// Tests für den MCP-Abgleich des Dienstes gegen Vertrag 0006 (Regeln 14 bis 21), über die echte Pipe. Die CLIs
/// sind nachgestellt: ein Rechner im Speicher, der auf ihre <c>mcp</c>-Befehle antwortet wie die echten am
/// 2026-12-10. Ein Test prüft genau ein Verhalten, und sein Name sagt, welches.
/// </summary>
public sealed class McpSyncTests
{
    private const string Url = "https://gateway.example/mcp";

    private const string Elsewhere = "https://woanders.example/mcp";

    private static readonly McpTarget Plain = new("mcpmcp", Url);

    private static readonly McpTarget WithVariable = new("mcpmcp", Url, "GATEWAY_VAR");

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    private static async Task<(McpMachine Machine, HubFixture Hub, HubClient Client)> OpenAsync(McpTarget? target = null)
    {
        var machine = new McpMachine();
        var hub = new HubFixture(host: machine.Host);
        var client = await hub.ConnectAsync();
        if (target is not null)
        {
            await client.SetMcpAsync(target, Cancel);
        }

        return (machine, hub, client);
    }

    private static McpEntry Entry(McpReport report, string harnessId) => report.Entries.Single(entry => entry.HarnessId == harnessId);

    /// <summary>
    /// Die Freigabe, wie ein Client sie gibt: mit der Befehlszeile, die der Bericht für diese CLI zeigt. Der
    /// Bericht kommt aus <c>mcp.get</c>, das keine CLI fragt; so zählen die Tests nur die Befehle der Freigabe.
    /// </summary>
    private static async Task<McpReport> ApplyAsync(HubClient client, string harnessId, bool replace)
    {
        var shown = (await client.McpAsync(Cancel)).Entries.FirstOrDefault(entry => entry.HarnessId == harnessId)?.Command;
        return await client.ApplyMcpAsync(harnessId, shown, replace, Cancel);
    }

    /// <summary>Das Entfernen, wie ein Client es nach der Rückfrage ruft: mit dem Eintrag, den der Bericht nennt.</summary>
    private static async Task<McpReport> RemoveAsync(HubClient client, string harnessId) =>
        await client.RemoveMcpAsync(harnessId, (await client.McpAsync(Cancel)).Target, Cancel);

    private static async Task<RpcException> FailsAsync(Func<Task> call) => await Should.ThrowAsync<RpcException>(call);

    private static string? Field(RpcException error) =>
        error.Data?.Deserialize(ProtocolJson.Default.SyncErrorData)?.Field;

    private static int Heard(HubFixture hub) => hub.Notifications.All.Count(n => n.Method == Methods.McpChanged);

    private static async Task<McpReport> HeardAsync(HubFixture hub, int count)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(Cancel);
        timeout.CancelAfter(HubFixture.Limit);
        while (Heard(hub) < count)
        {
            await Task.Delay(20, timeout.Token);
        }

        return hub.Notifications.All.Last(n => n.Method == Methods.McpChanged).Params!.Value.Deserialize(ProtocolJson.Default.McpReport)!;
    }

    // ---- Der Eintrag ------------------------------------------------------------------------------

    [Fact]
    public async Task Without_a_target_every_cli_is_unknown_and_the_report_says_what_to_do()
    {
        var (_, hub, client) = await OpenAsync();
        await using var _hub = hub;

        var report = await client.McpAsync(Cancel);

        report.Target.ShouldBeNull();
        foreach (var id in new[] { "claude", "codex", "opencode", "agy" })
        {
            var entry = Entry(report, id);
            entry.State.ShouldBe(McpState.Unknown);
            entry.Command.ShouldBeNull();
            entry.Manual.ShouldBeNull();
            entry.Problem.ShouldNotBeNull().ShouldContain("tirnanog mcp set");
        }
    }

    [Fact]
    public async Task A_cli_without_mcp_is_unsupported()
    {
        var (_, hub, client) = await OpenAsync(Plain);
        await using var _hub = hub;

        var report = await client.McpAsync(Cancel);

        var shell = Entry(report, "generic");
        shell.State.ShouldBe(McpState.Unsupported);
        shell.Command.ShouldBeNull();
        shell.Manual.ShouldBeNull();
        shell.Others.ShouldBeEmpty();
        shell.Problem.ShouldBeNull();
        Entry(report, "signal").State.ShouldBe(McpState.Unsupported);
    }

    [Fact]
    public async Task Setting_the_target_stores_it_and_touches_no_cli()
    {
        var (machine, hub, client) = await OpenAsync();
        await using var _hub = hub;

        var report = await client.SetMcpAsync(new McpTarget(" mcpmcp ", $" {Url} ", " "), Cancel);

        report.Target.ShouldBe(Plain);
        (await client.McpAsync(Cancel)).Target.ShouldBe(Plain);
        machine.Entries.Keys.SelectMany(program => machine.Ran(program)).ShouldBeEmpty();
    }

    [Theory]
    [InlineData("Groß", Url, null, "name")]
    [InlineData("mcpmcp", "https://gateway.example/mcp?wert=1", null, "url")]
    [InlineData("mcpmcp", "https://nutzer@gateway.example/mcp", null, "url")]
    [InlineData("mcpmcp", Url, "klein", "tokenVariable")]
    [InlineData("mcpmcp", Url, "ANTHROPIC_API_KEY", "tokenVariable")]
    public async Task A_target_that_breaks_a_rule_is_refused_and_names_the_field(string name, string url, string? variable, string field)
    {
        var (_, hub, client) = await OpenAsync(Plain);
        await using var _hub = hub;

        var error = await FailsAsync(() => client.SetMcpAsync(new McpTarget(name, url, variable), Cancel));

        error.Code.ShouldBe(ErrorCodes.SyncInvalid);
        Field(error).ShouldBe(field);
        (await client.McpAsync(Cancel)).Target.ShouldBe(Plain);
    }

    [Fact]
    public async Task The_target_survives_a_restart_and_so_does_what_was_read()
    {
        var dataDir = Directory.CreateTempSubdirectory("tirnanog-test-").FullName;
        var machine = new McpMachine();
        machine.Entries["codex"]["mcpmcp"] = Url;
        machine.Entries["codex"]["dritter"] = null;
        await using (var first = new HubFixture(dataDir, machine.Host))
        {
            var client = await first.ConnectAsync();
            await client.SetMcpAsync(WithVariable, Cancel);
            await client.CheckMcpAsync("codex", Cancel);
            await client.ShutdownAsync(Cancel);
            await first.Stopped.WaitAsync(HubFixture.Limit, Cancel);
        }

        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        var asked = machine.Ran("codex").Count;
        await using var second = new HubFixture(dataDir, machine.Host);
        var report = await (await second.ConnectAsync()).McpAsync(Cancel);

        report.Target.ShouldBe(WithVariable);
        Entry(report, "codex").State.ShouldBe(McpState.Present);
        Entry(report, "codex").Others.ShouldBe(["dritter"]);
        machine.Ran("codex").Count.ShouldBe(asked);
    }

    // ---- Lesen ------------------------------------------------------------------------------------

    [Fact]
    public async Task Before_the_first_check_nothing_is_read_and_the_report_says_so()
    {
        var (machine, hub, client) = await OpenAsync(Plain);
        await using var _hub = hub;

        var report = await client.McpAsync(Cancel);

        Entry(report, "codex").State.ShouldBe(McpState.Unknown);
        Entry(report, "codex").Problem.ShouldNotBeNull().ShouldContain("Noch nicht gelesen");
        Entry(report, "codex").Command.ShouldBe(["codex", "mcp", "add", "mcpmcp", "--url", Url]);
        machine.Ran("codex").ShouldBeEmpty();
    }

    [Fact]
    public async Task A_check_without_a_target_is_refused()
    {
        var (machine, hub, client) = await OpenAsync();
        await using var _hub = hub;

        var error = await FailsAsync(() => client.CheckMcpAsync(null, Cancel));

        error.Code.ShouldBe(ErrorCodes.SyncInvalid);
        Field(error).ShouldBe("target");
        machine.Ran("codex").ShouldBeEmpty();
    }

    [Fact]
    public async Task A_check_asks_every_cli_with_its_read_command_and_changes_nothing()
    {
        var (machine, hub, client) = await OpenAsync(Plain);
        await using var _hub = hub;
        machine.Entries["claude"]["zweiter"] = Elsewhere;
        machine.Entries["agy"]["mcpmcp"] = Url;

        var report = await client.CheckMcpAsync(null, Cancel);

        machine.Ran("claude").ShouldBe(["mcp get mcpmcp", "mcp get tirnanog-kein-eintrag"]);
        machine.Ran("codex").ShouldBe(["mcp list --json"]);
        machine.Ran("agy").ShouldBe(["mcp list"]);
        machine.Ran("opencode").ShouldBeEmpty();
        machine.Changes().ShouldBeEmpty();
        Entry(report, "claude").State.ShouldBe(McpState.Absent);
        Entry(report, "claude").Others.ShouldBe(["zweiter"]);
        Entry(report, "codex").State.ShouldBe(McpState.Absent);
        Entry(report, "agy").State.ShouldBe(McpState.Present);
    }

    [Fact]
    public async Task A_check_for_one_cli_asks_only_that_one()
    {
        var (machine, hub, client) = await OpenAsync(Plain);
        await using var _hub = hub;

        var report = await client.CheckMcpAsync("codex", Cancel);

        machine.Ran("codex").ShouldBe(["mcp list --json"]);
        machine.Ran("claude").ShouldBeEmpty();
        machine.Ran("agy").ShouldBeEmpty();
        Entry(report, "codex").State.ShouldBe(McpState.Absent);
        Entry(report, "claude").Problem.ShouldNotBeNull().ShouldContain("Noch nicht gelesen");
    }

    [Fact]
    public async Task An_absent_entry_shows_the_command_the_hub_would_run()
    {
        var (_, hub, client) = await OpenAsync(WithVariable);
        await using var _hub = hub;

        var report = await client.CheckMcpAsync(null, Cancel);

        Entry(report, "claude").Command.ShouldBe(
            ["claude", "mcp", "add", "--transport", "http", "--scope", "user", "mcpmcp", Url, "--header", "Authorization: Bearer ${GATEWAY_VAR}"]);
        Entry(report, "claude").Manual.ShouldBeNull();
        Entry(report, "codex").Command.ShouldBe(["codex", "mcp", "add", "mcpmcp", "--url", Url, "--bearer-token-env-var", "GATEWAY_VAR"]);
    }

    [Fact]
    public async Task Where_the_value_would_stand_in_the_command_the_report_shows_a_line_for_the_user_instead()
    {
        var (_, hub, client) = await OpenAsync(WithVariable);
        await using var _hub = hub;

        var report = await client.CheckMcpAsync(null, Cancel);

        Entry(report, "agy").Command.ShouldBeNull();
        Entry(report, "agy").Manual.ShouldBe($"agy mcp add --header 'Authorization: Bearer <TOKEN>' mcpmcp {Url}");
        Entry(report, "opencode").Command.ShouldBeNull();
        Entry(report, "opencode").Manual.ShouldNotBeNull().ShouldContain("'Authorization=Bearer <TOKEN>'");
    }

    [Fact]
    public async Task A_present_entry_shows_no_command()
    {
        var (machine, hub, client) = await OpenAsync(WithVariable);
        await using var _hub = hub;
        machine.Entries["codex"]["mcpmcp"] = Url + "/";

        var entry = Entry(await client.CheckMcpAsync("codex", Cancel), "codex");

        entry.State.ShouldBe(McpState.Present);
        entry.Command.ShouldBeNull();
        entry.Manual.ShouldBeNull();
        entry.Problem.ShouldBeNull();
    }

    [Fact]
    public async Task The_same_name_with_another_address_differs()
    {
        var (machine, hub, client) = await OpenAsync(Plain);
        await using var _hub = hub;
        machine.Entries["codex"]["mcpmcp"] = Elsewhere;
        machine.Entries["claude"]["mcpmcp"] = null;

        var report = await client.CheckMcpAsync(null, Cancel);

        Entry(report, "codex").State.ShouldBe(McpState.Differs);
        Entry(report, "codex").Command.ShouldNotBeNull();
        Entry(report, "claude").State.ShouldBe(McpState.Differs);
    }

    [Fact]
    public async Task A_switched_off_entry_is_present_and_the_report_says_it_is_off()
    {
        var (machine, hub, client) = await OpenAsync(Plain);
        await using var _hub = hub;
        machine.Entries["codex"]["mcpmcp"] = Url;
        machine.Off.Add("mcpmcp");

        var entry = Entry(await client.CheckMcpAsync("codex", Cancel), "codex");

        entry.State.ShouldBe(McpState.Present);
        entry.Problem.ShouldNotBeNull().ShouldContain("abgeschaltet");
    }

    [Fact]
    public async Task Output_nobody_can_read_means_unknown_with_a_reason()
    {
        var (machine, hub, client) = await OpenAsync(Plain);
        await using var _hub = hub;
        machine.Garbled.Add("codex");

        var entry = Entry(await client.CheckMcpAsync("codex", Cancel), "codex");

        entry.State.ShouldBe(McpState.Unknown);
        entry.Problem.ShouldNotBeNull().ShouldContain("ließ sich nicht deuten");
        entry.Problem.ShouldNotContain("Segmentation");
    }

    [Fact]
    public async Task The_hub_does_not_read_opencode_and_says_why()
    {
        var (machine, hub, client) = await OpenAsync(Plain);
        await using var _hub = hub;

        var entry = Entry(await client.CheckMcpAsync("opencode", Cancel), "opencode");

        entry.State.ShouldBe(McpState.Unknown);
        entry.Problem.ShouldNotBeNull().ShouldContain("liest den Stand hier deshalb nicht");
        entry.Command.ShouldBe(["opencode", "mcp", "add", "--global", "mcpmcp", "--url", Url]);
        machine.Ran("opencode").ShouldBeEmpty();
    }

    [Fact]
    public async Task Of_what_a_cli_prints_only_names_and_addresses_reach_reply_store_and_log()
    {
        var (machine, hub, client) = await OpenAsync(Plain);
        await using var _hub = hub;
        machine.Entries["claude"]["mcpmcp"] = Url;
        machine.Entries["codex"]["mcpmcp"] = Url;

        var report = await client.CheckMcpAsync(null, Cancel);

        JsonSerializer.Serialize(report, ProtocolJson.Default.McpReport).ShouldNotContain("KOPFWERT");
        (await File.ReadAllTextAsync(Path.Combine(hub.DataDir, "logs", "dienst.log"), Cancel)).ShouldNotContain("KOPFWERT");
        Entry(report, "claude").State.ShouldBe(McpState.Present);
        JsonSerializer.Serialize(hub.Hub.Mcp.Get(), ProtocolJson.Default.McpReport)
            .ShouldBe(JsonSerializer.Serialize(report, ProtocolJson.Default.McpReport));
    }

    [Fact]
    public async Task A_missing_variable_in_the_environment_of_the_service_is_named_and_its_value_never_shown()
    {
        var (machine, hub, client) = await OpenAsync(WithVariable);
        await using var _hub = hub;

        var missing = Entry(await client.CheckMcpAsync("codex", Cancel), "codex");
        machine.Host.Variables["GATEWAY_VAR"] = "MARKENWERT";
        var there = await client.McpAsync(Cancel);

        missing.Problem.ShouldNotBeNull().ShouldContain("GATEWAY_VAR");
        Entry(there, "codex").Problem.ShouldBeNull();
        JsonSerializer.Serialize(there, ProtocolJson.Default.McpReport).ShouldNotContain("MARKENWERT");
    }

    [Fact]
    public async Task Another_address_forgets_what_was_read_and_another_variable_does_not()
    {
        var (machine, hub, client) = await OpenAsync(Plain);
        await using var _hub = hub;
        machine.Entries["codex"]["mcpmcp"] = Url;
        await client.CheckMcpAsync("codex", Cancel);

        var kept = await client.SetMcpAsync(WithVariable, Cancel);
        var forgotten = await client.SetMcpAsync(WithVariable with { Url = Elsewhere }, Cancel);

        Entry(kept, "codex").State.ShouldBe(McpState.Present);
        Entry(forgotten, "codex").State.ShouldBe(McpState.Unknown);
        Entry(forgotten, "codex").Problem.ShouldNotBeNull().ShouldContain("Noch nicht gelesen");
    }

    // ---- Mitteilungen -----------------------------------------------------------------------------

    [Fact]
    public async Task Clients_hear_of_a_new_target_and_of_a_check_that_reads_something_else()
    {
        var (machine, hub, client) = await OpenAsync();
        await using var _hub = hub;

        await client.SetMcpAsync(Plain, Cancel);
        (await HeardAsync(hub, 1)).Target.ShouldBe(Plain);
        await client.CheckMcpAsync("codex", Cancel);
        Entry(await HeardAsync(hub, 2), "codex").State.ShouldBe(McpState.Absent);

        // Dasselbe noch einmal gelesen: nichts Neues, keine Mitteilung.
        await client.CheckMcpAsync("codex", Cancel);
        machine.Entries["codex"]["mcpmcp"] = Url;
        await client.CheckMcpAsync("codex", Cancel);

        Entry(await HeardAsync(hub, 3), "codex").State.ShouldBe(McpState.Present);
        Heard(hub).ShouldBe(3);
    }

    // ---- Eintragen --------------------------------------------------------------------------------

    [Fact]
    public async Task Applying_runs_exactly_the_shown_command_and_the_entry_is_there_afterwards()
    {
        var (machine, hub, client) = await OpenAsync(WithVariable);
        await using var _hub = hub;
        machine.Entries["codex"]["dritter"] = null;
        var shown = Entry(await client.CheckMcpAsync("codex", Cancel), "codex").Command.ShouldNotBeNull();

        var report = await ApplyAsync(client, "codex", replace: false);

        machine.Changes().ShouldBe([string.Join(' ', shown.Skip(1))]);
        Entry(report, "codex").State.ShouldBe(McpState.Present);
        Entry(report, "codex").Others.ShouldBe(["dritter"]);
        machine.Entries["codex"].ShouldBe(new Dictionary<string, string?> { ["dritter"] = null, ["mcpmcp"] = Url }, ignoreOrder: true);
        Entry(await HeardAsync(hub, 3), "codex").State.ShouldBe(McpState.Present);
    }

    [Fact]
    public async Task Applying_reads_first_and_runs_nothing_when_the_entry_is_there()
    {
        var (machine, hub, client) = await OpenAsync(Plain);
        await using var _hub = hub;
        machine.Entries["claude"]["mcpmcp"] = Url;

        var report = await ApplyAsync(client, "claude", replace: false);

        machine.Changes().ShouldBeEmpty();
        Entry(report, "claude").State.ShouldBe(McpState.Present);
    }

    [Fact]
    public async Task Applying_touches_only_the_named_cli()
    {
        var (machine, hub, client) = await OpenAsync(Plain);
        await using var _hub = hub;

        await ApplyAsync(client, "claude", replace: false);

        machine.Ran("codex").ShouldBeEmpty();
        machine.Ran("agy").ShouldBeEmpty();
        machine.Ran("opencode").ShouldBeEmpty();
        machine.Changes().ShouldBe([$"mcp add --transport http --scope user mcpmcp {Url}"]);
    }

    [Fact]
    public async Task An_entry_that_differs_is_only_replaced_when_the_caller_says_so()
    {
        var (machine, hub, client) = await OpenAsync(Plain);
        await using var _hub = hub;
        machine.Entries["codex"]["mcpmcp"] = Elsewhere;

        var error = await FailsAsync(() => ApplyAsync(client, "codex", replace: false));

        error.Code.ShouldBe(ErrorCodes.SyncInvalid);
        Field(error).ShouldBe("replace");
        machine.Changes().ShouldBeEmpty();
        machine.Entries["codex"]["mcpmcp"].ShouldBe(Elsewhere);

        var report = await ApplyAsync(client, "codex", replace: true);

        machine.Changes().ShouldBe([$"mcp add mcpmcp --url {Url}"]);
        Entry(report, "codex").State.ShouldBe(McpState.Present);
    }

    [Fact]
    public async Task Where_the_add_command_refuses_a_taken_name_replacing_removes_first()
    {
        var (machine, hub, client) = await OpenAsync(Plain);
        await using var _hub = hub;
        machine.Entries["claude"]["mcpmcp"] = Elsewhere;
        machine.Entries["claude"]["zweiter"] = Elsewhere;

        var report = await ApplyAsync(client, "claude", replace: true);

        machine.Changes().ShouldBe(["mcp remove mcpmcp --scope user", $"mcp add --transport http --scope user mcpmcp {Url}"]);
        Entry(report, "claude").State.ShouldBe(McpState.Present);
        machine.Entries["claude"]["zweiter"].ShouldBe(Elsewhere);
    }

    [Fact]
    public async Task What_the_user_must_run_the_hub_does_not_run()
    {
        var (machine, hub, client) = await OpenAsync(WithVariable);
        await using var _hub = hub;

        var error = await FailsAsync(() => ApplyAsync(client, "agy", replace: true));

        error.Code.ShouldBe(ErrorCodes.SyncInvalid);
        Field(error).ShouldBe("harnessId");
        error.Message.ShouldContain("selbst ausführen");
        machine.Ran("agy").ShouldBeEmpty();
    }

    [Fact]
    public async Task A_state_the_hub_cannot_read_needs_the_callers_word_and_is_not_checked_afterwards()
    {
        var (machine, hub, client) = await OpenAsync(Plain);
        await using var _hub = hub;

        var error = await FailsAsync(() => ApplyAsync(client, "opencode", replace: false));
        Field(error).ShouldBe("replace");
        machine.Changes().ShouldBeEmpty();

        var report = await ApplyAsync(client, "opencode", replace: true);

        machine.Changes().ShouldBe([$"mcp add --global mcpmcp --url {Url}"]);
        Entry(report, "opencode").State.ShouldBe(McpState.Unknown);
    }

    [Fact]
    public async Task A_command_that_does_not_answer_fails_the_apply()
    {
        var (machine, hub, client) = await OpenAsync(Plain);
        await using var _hub = hub;
        machine.Dead.Add("codex");

        var error = await FailsAsync(() => ApplyAsync(client, "codex", replace: false));

        error.Code.ShouldBe(ErrorCodes.SyncFailed);
        error.Message.ShouldContain("15 Sekunden");
    }

    [Fact]
    public async Task A_command_that_ran_without_leaving_the_entry_fails_the_apply()
    {
        var (machine, hub, client) = await OpenAsync(Plain);
        await using var _hub = hub;
        machine.Deaf.Add("codex");

        var error = await FailsAsync(() => ApplyAsync(client, "codex", replace: false));

        error.Code.ShouldBe(ErrorCodes.SyncFailed);
        error.Message.ShouldContain("steht danach nicht da");
        error.Message.ShouldNotContain("ok");
        Entry(await client.McpAsync(Cancel), "codex").State.ShouldBe(McpState.Absent);
    }

    [Theory]
    [InlineData("generic", "kennt kein MCP")]
    [InlineData("gibtsnicht", "kennt der Hub nicht")]
    public async Task A_cli_without_mcp_or_unknown_to_the_hub_cannot_be_applied_to(string harnessId, string reason)
    {
        var (machine, hub, client) = await OpenAsync(Plain);
        await using var _hub = hub;

        var error = await FailsAsync(() => ApplyAsync(client, harnessId, replace: true));

        error.Code.ShouldBe(ErrorCodes.SyncInvalid);
        Field(error).ShouldBe("harnessId");
        error.Message.ShouldContain(reason);
        machine.Changes().ShouldBeEmpty();
    }

    [Fact]
    public async Task Applying_without_a_target_is_refused()
    {
        var (machine, hub, client) = await OpenAsync();
        await using var _hub = hub;

        Field(await FailsAsync(() => ApplyAsync(client, "codex", replace: false))).ShouldBe("target");
        Field(await FailsAsync(() => RemoveAsync(client, "codex"))).ShouldBe("target");
        machine.Changes().ShouldBeEmpty();
    }

    // ---- Entfernen --------------------------------------------------------------------------------

    [Fact]
    public async Task Removing_runs_the_remove_command_of_the_cli_and_leaves_the_others()
    {
        var (machine, hub, client) = await OpenAsync(Plain);
        await using var _hub = hub;
        machine.Entries["claude"]["mcpmcp"] = Url;
        machine.Entries["claude"]["zweiter"] = Elsewhere;

        var report = await RemoveAsync(client, "claude");

        machine.Changes().ShouldBe(["mcp remove mcpmcp --scope user"]);
        Entry(report, "claude").State.ShouldBe(McpState.Absent);
        Entry(report, "claude").Others.ShouldBe(["zweiter"]);
        machine.Entries["claude"].Keys.ShouldBe(["zweiter"]);
    }

    [Fact]
    public async Task Removing_what_is_not_there_runs_nothing()
    {
        var (machine, hub, client) = await OpenAsync(Plain);
        await using var _hub = hub;

        var report = await RemoveAsync(client, "codex");

        machine.Changes().ShouldBeEmpty();
        Entry(report, "codex").State.ShouldBe(McpState.Absent);
    }

    [Fact]
    public async Task An_entry_of_the_same_name_with_another_address_is_not_the_hubs_to_remove()
    {
        var (machine, hub, client) = await OpenAsync(Plain);
        await using var _hub = hub;
        machine.Entries["codex"]["mcpmcp"] = Elsewhere;

        var error = await FailsAsync(() => RemoveAsync(client, "codex"));

        error.Code.ShouldBe(ErrorCodes.SyncInvalid);
        error.Message.ShouldContain("andere Adresse");
        machine.Changes().ShouldBeEmpty();
    }

    [Fact]
    public async Task What_the_hub_cannot_read_it_does_not_remove()
    {
        var (machine, hub, client) = await OpenAsync(Plain);
        await using var _hub = hub;
        machine.Garbled.Add("codex");

        var error = await FailsAsync(() => RemoveAsync(client, "codex"));

        error.Code.ShouldBe(ErrorCodes.SyncInvalid);
        machine.Changes().ShouldBeEmpty();
    }

    [Fact]
    public async Task Where_a_cli_has_no_remove_command_the_error_names_the_file()
    {
        var (machine, hub, client) = await OpenAsync(Plain);
        await using var _hub = hub;

        var error = await FailsAsync(() => RemoveAsync(client, "opencode"));

        error.Code.ShouldBe(ErrorCodes.SyncInvalid);
        Field(error).ShouldBe("harnessId");
        error.Message.ShouldContain("opencode.json");
        machine.Ran("opencode").ShouldBeEmpty();
    }

    [Fact]
    public async Task A_remove_command_that_leaves_the_entry_fails()
    {
        var (machine, hub, client) = await OpenAsync(Plain);
        await using var _hub = hub;
        machine.Entries["codex"]["mcpmcp"] = Url;
        machine.Deaf.Add("codex");

        var error = await FailsAsync(() => RemoveAsync(client, "codex"));

        error.Code.ShouldBe(ErrorCodes.SyncFailed);
        error.Message.ShouldContain("steht danach noch da");
    }

    // ---- Ein gescheiterter Befehl gilt nicht als gelungen (Befund 11 des Reviews) -------------------

    [Fact]
    public async Task Where_the_state_cannot_be_read_a_command_that_exits_with_an_error_still_fails_the_apply()
    {
        // OpenCode: der Stand ist dort nie lesbar, der Exitcode ist also das einzige Zeichen.
        var (machine, hub, client) = await OpenAsync(Plain);
        await using var _hub = hub;
        machine.Failing.Add("opencode");

        var error = await FailsAsync(() => ApplyAsync(client, "opencode", replace: true));

        error.Code.ShouldBe(ErrorCodes.SyncFailed);
        error.Message.ShouldContain("Exitcode 1");
        error.Message.ShouldContain("nicht lesbar");
        machine.Changes().ShouldBe([$"mcp add --global mcpmcp --url {Url}"]);
    }

    [Fact]
    public async Task An_add_command_that_exits_with_an_error_fails_the_apply_and_the_error_says_what_it_left()
    {
        var (machine, hub, client) = await OpenAsync(Plain);
        await using var _hub = hub;
        machine.Failing.Add("codex");

        var error = await FailsAsync(() => ApplyAsync(client, "codex", replace: false));

        error.Code.ShouldBe(ErrorCodes.SyncFailed);
        error.Message.ShouldContain("Exitcode 1");
        error.Message.ShouldContain("steht danach nicht da");
        Entry(await client.McpAsync(Cancel), "codex").State.ShouldBe(McpState.Absent);
    }

    [Fact]
    public async Task An_add_command_that_wrote_the_entry_and_exits_with_an_error_fails_too_and_the_report_shows_the_entry()
    {
        var (machine, hub, client) = await OpenAsync(Plain);
        await using var _hub = hub;
        machine.Sloppy.Add("codex");

        var error = await FailsAsync(() => ApplyAsync(client, "codex", replace: false));

        error.Code.ShouldBe(ErrorCodes.SyncFailed);
        error.Message.ShouldContain("Exitcode 1");
        error.Message.ShouldContain("steht danach da");
        Entry(await client.McpAsync(Cancel), "codex").State.ShouldBe(McpState.Present);
    }

    [Fact]
    public async Task What_a_failed_command_prints_reaches_neither_error_nor_report_nor_log()
    {
        var (machine, hub, client) = await OpenAsync(Plain);
        await using var _hub = hub;
        machine.Failing.Add("codex");
        machine.Failing.Add("opencode");

        var errors = new[]
        {
            await FailsAsync(() => ApplyAsync(client, "codex", replace: false)),
            await FailsAsync(() => ApplyAsync(client, "opencode", replace: true)),
        };

        foreach (var error in errors)
        {
            error.Message.ShouldNotContain("abgelehnt");
            error.Message.ShouldNotContain("KOPFWERT");
            (error.Data?.GetRawText() ?? string.Empty).ShouldNotContain("KOPFWERT");
        }

        JsonSerializer.Serialize(await client.McpAsync(Cancel), ProtocolJson.Default.McpReport).ShouldNotContain("KOPFWERT");
        var log = await File.ReadAllTextAsync(Path.Combine(hub.DataDir, "logs", "dienst.log"), Cancel);
        log.ShouldNotContain("KOPFWERT");
        log.ShouldContain("mcp.run: codex exit 1, danach absent");
    }

    [Fact]
    public async Task When_removing_before_a_replacement_fails_the_add_command_does_not_run()
    {
        var (machine, hub, client) = await OpenAsync(Plain);
        await using var _hub = hub;
        machine.Entries["claude"]["mcpmcp"] = Elsewhere;
        machine.Failing.Add("claude");

        var error = await FailsAsync(() => ApplyAsync(client, "claude", replace: true));

        error.Code.ShouldBe(ErrorCodes.SyncFailed);
        error.Message.ShouldContain("Exitcode 1");
        error.Message.ShouldContain("anderen Adresse");
        machine.Changes().ShouldBe(["mcp remove mcpmcp --scope user"]);
        machine.Entries["claude"]["mcpmcp"].ShouldBe(Elsewhere);
    }

    [Fact]
    public async Task A_read_command_may_exit_with_an_error_and_its_output_still_counts()
    {
        // Claude Code beantwortet die Frage nach einem Namen, den es nicht gibt, mit dem Exitcode 1 und der
        // Liste der vorhandenen. Der Exitcode eines Lesebefehls entscheidet nichts.
        var (machine, hub, client) = await OpenAsync(Plain);
        await using var _hub = hub;
        machine.Entries["claude"]["anderer"] = Elsewhere;

        var report = await client.CheckMcpAsync("claude", Cancel);

        machine.Host.ExitCodes.Where(code => code.Key.Contains(" mcp get ", StringComparison.Ordinal)).ShouldAllBe(code => code.Value == 1);
        Entry(report, "claude").State.ShouldBe(McpState.Absent);
        Entry(report, "claude").Others.ShouldBe(["anderer"]);
    }

    [Fact]
    public async Task An_add_command_after_which_the_state_cannot_be_read_fails_and_says_so()
    {
        var (machine, hub, client) = await OpenAsync(Plain);
        await using var _hub = hub;
        machine.Blinded.Add("codex");

        var error = await FailsAsync(() => ApplyAsync(client, "codex", replace: false));

        error.Code.ShouldBe(ErrorCodes.SyncFailed);
        error.Message.ShouldContain("nicht lesbar");
        error.Message.ShouldNotContain("steht danach nicht da");
    }

    [Fact]
    public async Task A_remove_command_that_exits_with_an_error_fails_even_when_the_state_cannot_be_read_afterwards()
    {
        var (machine, hub, client) = await OpenAsync(Plain);
        await using var _hub = hub;
        machine.Entries["codex"]["mcpmcp"] = Url;
        machine.Failing.Add("codex");
        machine.Blinded.Add("codex");

        var error = await FailsAsync(() => RemoveAsync(client, "codex"));

        error.Code.ShouldBe(ErrorCodes.SyncFailed);
        error.Message.ShouldContain("Exitcode 1");
        error.Message.ShouldContain("nicht lesbar");
    }

    [Fact]
    public async Task A_remove_command_that_exits_with_an_error_fails_and_the_error_says_the_entry_is_still_there()
    {
        var (machine, hub, client) = await OpenAsync(Plain);
        await using var _hub = hub;
        machine.Entries["codex"]["mcpmcp"] = Url;
        machine.Failing.Add("codex");

        var error = await FailsAsync(() => RemoveAsync(client, "codex"));

        error.Code.ShouldBe(ErrorCodes.SyncFailed);
        error.Message.ShouldContain("Exitcode 1");
        error.Message.ShouldContain("steht danach da");
        Entry(await client.McpAsync(Cancel), "codex").State.ShouldBe(McpState.Present);
    }

    [Fact]
    public async Task A_remove_command_after_which_the_state_cannot_be_read_fails()
    {
        var (machine, hub, client) = await OpenAsync(Plain);
        await using var _hub = hub;
        machine.Entries["codex"]["mcpmcp"] = Url;
        machine.Blinded.Add("codex");

        var error = await FailsAsync(() => RemoveAsync(client, "codex"));

        error.Code.ShouldBe(ErrorCodes.SyncFailed);
        error.Message.ShouldContain("nicht lesbar");
        Entry(await client.McpAsync(Cancel), "codex").State.ShouldBe(McpState.Unknown);
    }

    // ---- Ein Befehl ohne Ergebnis kann trotzdem geändert haben (Plan 0006, Schritt 23) ---------------

    [Fact]
    public async Task An_add_command_without_a_result_that_wrote_the_entry_fails_and_the_error_and_the_report_show_the_entry()
    {
        var (machine, hub, client) = await OpenAsync(Plain);
        await using var _hub = hub;
        machine.Mute.Add("codex");

        var error = await FailsAsync(() => ApplyAsync(client, "codex", replace: false));

        error.Code.ShouldBe(ErrorCodes.SyncFailed);
        error.Message.ShouldContain("15 Sekunden nicht geantwortet");
        error.Message.ShouldContain("steht danach da");
        Entry(await client.McpAsync(Cancel), "codex").State.ShouldBe(McpState.Present);

        // Gelesen wird vor dem Befehl und noch einmal danach.
        machine.Ran("codex").ShouldBe(["mcp list --json", $"mcp add mcpmcp --url {Url}", "mcp list --json"]);
        var log = await File.ReadAllTextAsync(Path.Combine(hub.DataDir, "logs", "dienst.log"), Cancel);
        log.ShouldContain("mcp.run: codex ohne Ergebnis, danach present");
    }

    [Fact]
    public async Task An_add_command_without_a_result_that_wrote_nothing_fails_and_the_error_says_the_entry_is_not_there()
    {
        var (machine, hub, client) = await OpenAsync(Plain);
        await using var _hub = hub;
        machine.Dead.Add("codex");

        var error = await FailsAsync(() => ApplyAsync(client, "codex", replace: false));

        error.Code.ShouldBe(ErrorCodes.SyncFailed);
        error.Message.ShouldContain("15 Sekunden nicht geantwortet");
        error.Message.ShouldContain("steht danach nicht da");
        Entry(await client.McpAsync(Cancel), "codex").State.ShouldBe(McpState.Absent);
    }

    [Fact]
    public async Task A_remove_command_without_a_result_that_removed_the_entry_fails_and_the_report_shows_it_gone()
    {
        var (machine, hub, client) = await OpenAsync(Plain);
        await using var _hub = hub;
        machine.Entries["codex"]["mcpmcp"] = Url;
        machine.Mute.Add("codex");

        var error = await FailsAsync(() => RemoveAsync(client, "codex"));

        error.Code.ShouldBe(ErrorCodes.SyncFailed);
        error.Message.ShouldContain("15 Sekunden nicht geantwortet");
        error.Message.ShouldContain("steht danach nicht da");
        Entry(await client.McpAsync(Cancel), "codex").State.ShouldBe(McpState.Absent);
    }

    [Fact]
    public async Task A_remove_command_without_a_result_that_left_the_entry_fails_and_the_error_says_it_is_still_there()
    {
        var (machine, hub, client) = await OpenAsync(Plain);
        await using var _hub = hub;
        machine.Entries["codex"]["mcpmcp"] = Url;
        machine.Dead.Add("codex");

        var error = await FailsAsync(() => RemoveAsync(client, "codex"));

        error.Code.ShouldBe(ErrorCodes.SyncFailed);
        error.Message.ShouldContain("15 Sekunden nicht geantwortet");
        error.Message.ShouldContain("steht danach da");
        Entry(await client.McpAsync(Cancel), "codex").State.ShouldBe(McpState.Present);
    }

    [Fact]
    public async Task After_a_command_without_a_result_a_state_nobody_can_read_is_shown_as_unknown()
    {
        var (machine, hub, client) = await OpenAsync(Plain);
        await using var _hub = hub;
        await client.CheckMcpAsync("codex", Cancel);
        machine.Mute.Add("codex");
        machine.Blinded.Add("codex");

        var error = await FailsAsync(() => ApplyAsync(client, "codex", replace: false));

        error.Code.ShouldBe(ErrorCodes.SyncFailed);
        error.Message.ShouldContain("15 Sekunden nicht geantwortet");
        error.Message.ShouldContain("Der Stand danach ist nicht lesbar");

        // Was vor dem Befehl gelesen war, gilt nicht mehr: der Befehl kann geändert haben.
        Entry(await client.McpAsync(Cancel), "codex").State.ShouldBe(McpState.Unknown);
    }

    [Fact]
    public async Task When_removing_before_a_replacement_gives_no_result_the_add_command_does_not_run_and_the_error_says_what_is_left()
    {
        var (machine, hub, client) = await OpenAsync(Plain);
        await using var _hub = hub;
        machine.Entries["claude"]["mcpmcp"] = Elsewhere;
        machine.Mute.Add("claude");

        var error = await FailsAsync(() => ApplyAsync(client, "claude", replace: true));

        error.Code.ShouldBe(ErrorCodes.SyncFailed);
        error.Message.ShouldContain("15 Sekunden nicht geantwortet");
        error.Message.ShouldContain("steht danach nicht da");
        machine.Changes().ShouldBe(["mcp remove mcpmcp --scope user"]);
        Entry(await client.McpAsync(Cancel), "claude").State.ShouldBe(McpState.Absent);
    }

    [Fact]
    public async Task Where_the_hub_never_reads_a_command_without_a_result_fails_and_no_read_command_runs()
    {
        // OpenCode: der Stand ist dort nie lesbar, also gibt es auch nach dem Befehl nichts zu lesen.
        var (machine, hub, client) = await OpenAsync(Plain);
        await using var _hub = hub;
        machine.Mute.Add("opencode");

        var error = await FailsAsync(() => ApplyAsync(client, "opencode", replace: true));

        error.Code.ShouldBe(ErrorCodes.SyncFailed);
        error.Message.ShouldContain("15 Sekunden nicht geantwortet");
        error.Message.ShouldContain("Der Stand danach ist nicht lesbar");
        machine.Ran("opencode").ShouldBe([$"mcp add --global mcpmcp --url {Url}"]);
    }

    // ---- Der Exitcode eines Befehls, dessen Ausgabe nicht zu Ende war (Plan 0006, Punkt 52; N38) -----

    [Fact]
    public async Task An_add_command_that_ends_with_0_while_a_child_keeps_its_output_open_has_succeeded()
    {
        var (machine, hub, client) = await OpenAsync(Plain);
        await using var _hub = hub;
        machine.Lingering.Add("codex");

        var report = await ApplyAsync(client, "codex", replace: false);

        Entry(report, "codex").State.ShouldBe(McpState.Present);
        machine.Ran("codex").ShouldBe(["mcp list --json", $"mcp add mcpmcp --url {Url}", "mcp list --json"]);

        // Dass ein Kind zurückblieb, steht im Protokoll; ein Fehler ist es nicht.
        var log = await File.ReadAllTextAsync(Path.Combine(hub.DataDir, "logs", "dienst.log"), Cancel);
        log.ShouldContain("mcp.run: codex exit 0, Ausgabe nicht zu Ende");
        log.ShouldContain("mcp.apply: codex present");
    }

    [Fact]
    public async Task A_command_whose_output_ended_leaves_no_line_about_an_open_output()
    {
        var (_, hub, client) = await OpenAsync(Plain);
        await using var _hub = hub;

        await ApplyAsync(client, "codex", replace: false);

        var log = await File.ReadAllTextAsync(Path.Combine(hub.DataDir, "logs", "dienst.log"), Cancel);
        log.ShouldContain("mcp.apply: codex present");
        log.ShouldNotContain("mcp.run:");
    }

    [Fact]
    public async Task A_remove_command_that_ends_with_0_while_a_child_keeps_its_output_open_has_succeeded()
    {
        var (machine, hub, client) = await OpenAsync(Plain);
        await using var _hub = hub;
        machine.Entries["codex"]["mcpmcp"] = Url;
        machine.Lingering.Add("codex");

        var report = await RemoveAsync(client, "codex");

        Entry(report, "codex").State.ShouldBe(McpState.Absent);
    }

    [Fact]
    public async Task An_add_command_that_ends_with_0_without_output_and_wrote_nothing_fails_like_any_command_that_ran()
    {
        var (machine, hub, client) = await OpenAsync(Plain);
        await using var _hub = hub;
        machine.Lingering.Add("codex");
        machine.Deaf.Add("codex");

        var error = await FailsAsync(() => ApplyAsync(client, "codex", replace: false));

        error.Code.ShouldBe(ErrorCodes.SyncFailed);
        error.Message.ShouldContain("lief, aber der Eintrag steht danach nicht da");
        error.Message.ShouldNotContain("nicht geantwortet");
    }

    [Fact]
    public async Task A_command_that_ends_with_another_exit_code_without_output_has_failed_with_that_code()
    {
        var (machine, hub, client) = await OpenAsync(Plain);
        await using var _hub = hub;
        machine.Lingering.Add("codex");
        machine.Failing.Add("codex");

        var error = await FailsAsync(() => ApplyAsync(client, "codex", replace: false));

        error.Code.ShouldBe(ErrorCodes.SyncFailed);
        error.Message.ShouldContain("gescheitert (Exitcode 1)");
        error.Message.ShouldContain("steht danach nicht da");
        error.Message.ShouldNotContain("nicht geantwortet");
        var log = await File.ReadAllTextAsync(Path.Combine(hub.DataDir, "logs", "dienst.log"), Cancel);
        log.ShouldContain("mcp.run: codex exit 1, danach absent");
        log.ShouldNotContain("Ausgabe nicht zu Ende");
    }

    [Fact]
    public async Task When_removing_before_a_replacement_ends_with_0_without_output_the_add_command_runs()
    {
        var (machine, hub, client) = await OpenAsync(Plain);
        await using var _hub = hub;
        machine.Entries["claude"]["mcpmcp"] = Elsewhere;
        machine.Lingering.Add("claude");

        var report = await ApplyAsync(client, "claude", replace: true);

        Entry(report, "claude").State.ShouldBe(McpState.Present);
        machine.Changes().Count.ShouldBe(2);
        machine.Changes()[0].ShouldBe("mcp remove mcpmcp --scope user");
        machine.Changes()[1].ShouldStartWith("mcp add ");
    }

    [Fact]
    public async Task Where_the_hub_never_reads_a_command_that_ends_with_0_without_output_has_run()
    {
        // OpenCode: der Exitcode ist dort das einzige Zeichen, und er ist da.
        var (machine, hub, client) = await OpenAsync(Plain);
        await using var _hub = hub;
        machine.Lingering.Add("opencode");

        var report = await ApplyAsync(client, "opencode", replace: true);

        Entry(report, "opencode").State.ShouldBe(McpState.Unknown);
        machine.Ran("opencode").ShouldBe([$"mcp add --global mcpmcp --url {Url}"]);
    }

    // ---- Die Freigabe gilt dem Gezeigten (Befund 10 des Reviews) ------------------------------------

    [Fact]
    public async Task A_target_set_after_the_command_was_shown_makes_the_release_stale_and_runs_nothing()
    {
        var (machine, hub, client) = await OpenAsync(Plain);
        await using var _hub = hub;
        var shown = Entry(await client.CheckMcpAsync("codex", Cancel), "codex").Command.ShouldNotBeNull();
        var other = await hub.ConnectAsync();
        await other.SetMcpAsync(new McpTarget("mcpmcp", Elsewhere), Cancel);

        var error = await FailsAsync(() => client.ApplyMcpAsync("codex", shown, replace: false, Cancel));

        error.Code.ShouldBe(ErrorCodes.PlanStale);
        error.Message.ShouldContain(Elsewhere);
        machine.Changes().ShouldBeEmpty();
        machine.Entries["codex"].ShouldBeEmpty();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_release_that_names_no_command_runs_nothing(bool empty)
    {
        var (machine, hub, client) = await OpenAsync(Plain);
        await using var _hub = hub;

        var error = await FailsAsync(() => client.ApplyMcpAsync("codex", empty ? [] : null, replace: true, Cancel));

        error.Code.ShouldBe(ErrorCodes.SyncInvalid);
        Field(error).ShouldBe("command");
        machine.Changes().ShouldBeEmpty();
    }

    [Fact]
    public async Task A_release_for_another_command_than_the_hub_would_run_is_stale_even_with_replace()
    {
        var (machine, hub, client) = await OpenAsync(Plain);
        await using var _hub = hub;
        machine.Entries["codex"]["mcpmcp"] = Elsewhere;

        var error = await FailsAsync(
            () => client.ApplyMcpAsync("codex", ["codex", "mcp", "add", "mcpmcp", "--url", Elsewhere], replace: true, Cancel));

        error.Code.ShouldBe(ErrorCodes.PlanStale);
        machine.Changes().ShouldBeEmpty();
        machine.Entries["codex"]["mcpmcp"].ShouldBe(Elsewhere);
    }

    [Fact]
    public async Task Removing_an_entry_other_than_the_one_shown_is_stale_and_runs_nothing()
    {
        var (machine, hub, client) = await OpenAsync(Plain);
        await using var _hub = hub;
        machine.Entries["codex"]["mcpmcp"] = Url;
        machine.Entries["codex"]["anderer"] = Elsewhere;
        var shown = (await client.CheckMcpAsync("codex", Cancel)).Target.ShouldNotBeNull();
        var other = await hub.ConnectAsync();
        await other.SetMcpAsync(new McpTarget("anderer", Elsewhere), Cancel);

        var error = await FailsAsync(() => client.RemoveMcpAsync("codex", shown, Cancel));

        error.Code.ShouldBe(ErrorCodes.PlanStale);
        error.Message.ShouldContain("anderer");
        machine.Changes().ShouldBeEmpty();
        machine.Entries["codex"].Keys.ShouldBe(["mcpmcp", "anderer"], ignoreOrder: true);
    }

    [Theory]
    [InlineData("mcpmcp", null)]
    [InlineData(null, Url)]
    [InlineData("mcpmcp", Elsewhere)]
    [InlineData("mcpmcp", Url + "?tenant=other")]
    [InlineData("mcpmcp", Url + "#teil")]
    [InlineData("mcpmcp", "https://nutzer@gateway.example/mcp")]
    public async Task Removing_needs_name_and_address_of_the_entry_shown(string? name, string? url)
    {
        var (machine, hub, client) = await OpenAsync(Plain);
        await using var _hub = hub;
        machine.Entries["codex"]["mcpmcp"] = Url;

        var error = await FailsAsync(() => client.CallAsync(
            Methods.McpRemove,
            RpcConnection.ToElement(new McpRemoveParams("codex", name, url), ProtocolJson.Default.McpRemoveParams),
            Cancel));

        error.Code.ShouldBe(ErrorCodes.PlanStale);
        machine.Changes().ShouldBeEmpty();
    }

    [Fact]
    public async Task A_present_entry_is_not_removed_by_a_call_that_names_no_entry()
    {
        // So ruft ein Client, der den Stand eben nicht lesen konnte: er hat nach nichts gefragt.
        var (machine, hub, client) = await OpenAsync(Plain);
        await using var _hub = hub;
        machine.Entries["codex"]["mcpmcp"] = Url;

        var error = await FailsAsync(() => client.RemoveMcpAsync("codex", shown: null, Cancel));

        error.Code.ShouldBe(ErrorCodes.PlanStale);
        error.Message.ShouldContain("erst nach der Rückfrage");
        machine.Changes().ShouldBeEmpty();
        machine.Entries["codex"].Keys.ShouldBe(["mcpmcp"]);
    }

    [Fact]
    public async Task An_address_written_differently_is_still_the_entry_shown()
    {
        var (machine, hub, client) = await OpenAsync(Plain);
        await using var _hub = hub;
        machine.Entries["codex"]["mcpmcp"] = Url;

        await client.RemoveMcpAsync("codex", new McpTarget("mcpmcp", "https://GATEWAY.example/mcp/"), Cancel);

        machine.Changes().ShouldBe(["mcp remove mcpmcp"]);
    }
}
