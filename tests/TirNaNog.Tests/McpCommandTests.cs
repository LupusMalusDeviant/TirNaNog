using System.Text.Json;
using System.Text.RegularExpressions;
using TirNaNog.Core;
using TirNaNog.Protocol;
using TirNaNog.Tests.Support;

namespace TirNaNog.Tests;

/// <summary>
/// Tests für den Befehl <c>mcp</c> gegen Vertrag 0006 (Regeln 14 bis 21). Der Dienst läuft mit Attrappen; die
/// CLIs sind nachgestellt (<see cref="McpMachine"/>). Ein Test prüft genau ein Verhalten.
/// </summary>
public sealed partial class McpCommandTests
{
    private const string Url = "https://gateway.example/mcp";

    private const string Elsewhere = "https://woanders.example/mcp";

    /// <summary>Die Zellen einer Zeile der Tabelle: getrennt durch mindestens zwei Leerzeichen.</summary>
    private static string[] Cells(string line) => Gap().Split(line.Trim());

    [GeneratedRegex(@"\s{2,}")]
    private static partial Regex Gap();

    private static string[] Lines(string output) =>
        output.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    private static (McpMachine Machine, HubFixture Hub) Open()
    {
        var machine = new McpMachine();
        return (machine, new HubFixture(host: machine.Host));
    }

    /// <summary>Ein Dienst, in dem der Eintrag schon festgelegt ist.</summary>
    private static async Task<(McpMachine Machine, HubFixture Hub)> OpenSetAsync(string? variable = null)
    {
        var (machine, hub) = Open();
        string[] args = variable is null ? ["mcp", "set", Url] : ["mcp", "set", Url, "--token-var", variable];
        (await CliRunner.RunAsync(CliRunner.HostFor(hub), args)).Code.ShouldBe(ExitCode.Ok);
        return (machine, hub);
    }

    /// <summary>Ein Aufruf an einer Tastatur, an der der Nutzer diese Zeile tippt.</summary>
    private static CliHost Keyboard(HubFixture hub, string typed) =>
        CliRunner.HostFor(hub) with { Input = new StringReader(typed + "\n"), InputRedirected = false };

    /// <summary>Ein Aufruf ohne Terminal: aus einem Skript oder einer Leitung.</summary>
    private static CliHost Piped(HubFixture hub) =>
        CliRunner.HostFor(hub) with { Input = new StringReader("j\n"), InputRedirected = true };

    [Fact]
    public void The_help_names_the_command_and_its_parts()
    {
        Cli.Usage.ShouldContain("tirnanog mcp [--check");
        Cli.Usage.ShouldContain("apply <cli> [--replace] [--yes]");
        Cli.Usage.ShouldNotContain("Beschreibung folgt");
    }

    [Theory]
    [InlineData("mcp", "zu-viel")]
    [InlineData("mcp", "--unbekannt")]
    [InlineData("mcp", "set")]
    [InlineData("mcp", "apply")]
    [InlineData("mcp", "--yes")]
    [InlineData("mcp", "--replace")]
    [InlineData("mcp", "--name", "x")]
    [InlineData("mcp", "set", Url, "--check")]
    [InlineData("mcp", "set", Url, "--yes")]
    [InlineData("mcp", "remove", "codex", "--replace")]
    [InlineData("mcp", "apply", "codex", "--token-var", "X")]
    [InlineData("mcp", "apply", "codex", "--json")]
    [InlineData("mcp", "remove", "codex", "--json")]
    public async Task Wrong_calls_exit_with_usage_and_reach_no_service(params string[] args)
    {
        var (code, output, error) = await CliRunner.RunAsync(CliRunner.HostWithoutService(), args);

        code.ShouldBe(ExitCode.Usage);
        output.ShouldBeEmpty();
        error.ShouldStartWith("mcp");
    }

    [Fact]
    public async Task Without_a_service_the_command_fails_and_says_how_to_start_one()
    {
        var (code, output, error) = await CliRunner.RunAsync(CliRunner.HostWithoutService(), "mcp");

        code.ShouldBe(ExitCode.Failed);
        output.ShouldBeEmpty();
        error.ShouldContain("tirnanog serve");
    }

    // ---- Zeigen und festlegen ---------------------------------------------------------------------

    [Fact]
    public async Task Without_a_target_the_command_says_how_to_set_one()
    {
        var (_, hub) = Open();
        await using var _hub = hub;

        var (code, output, _) = await CliRunner.RunAsync(CliRunner.HostFor(hub), "mcp");

        code.ShouldBe(ExitCode.Ok);
        Lines(output)[^1].ShouldStartWith("Noch kein Eintrag festgelegt: tirnanog mcp set <url>");
    }

    [Fact]
    public async Task Set_stores_the_target_under_the_default_name_and_touches_no_cli()
    {
        var (machine, hub) = Open();
        await using var _hub = hub;

        var (code, output, _) = await CliRunner.RunAsync(CliRunner.HostFor(hub), "mcp", "set", Url, "--token-var", "GATEWAY_VAR");

        code.ShouldBe(ExitCode.Ok);
        Lines(output)[0].ShouldBe($"Festgelegt: mcpmcp → {Url} (Token aus der Variable GATEWAY_VAR)");
        hub.Hub.Mcp.Get().Target.ShouldBe(new McpTarget("mcpmcp", Url, "GATEWAY_VAR"));
        machine.Changes().ShouldBeEmpty();
        machine.Ran("codex").ShouldBeEmpty();
    }

    [Fact]
    public async Task Set_takes_another_name_and_refuses_what_breaks_a_rule()
    {
        var (_, hub) = Open();
        await using var _hub = hub;

        (await CliRunner.RunAsync(CliRunner.HostFor(hub), "mcp", "set", Url, "--name", "bifrost")).Code.ShouldBe(ExitCode.Ok);
        var (code, _, error) = await CliRunner.RunAsync(CliRunner.HostFor(hub), "mcp", "set", Url + "?wert=1");

        hub.Hub.Mcp.Get().Target.ShouldBe(new McpTarget("bifrost", Url));
        code.ShouldBe(ExitCode.Failed);
        error.ShouldStartWith("mcp set:");
    }

    [Fact]
    public async Task The_plain_command_asks_no_cli_and_check_asks_them_all()
    {
        var (machine, hub) = await OpenSetAsync();
        await using var _hub = hub;

        var (_, before, _) = await CliRunner.RunAsync(CliRunner.HostFor(hub), "mcp");
        machine.Ran("codex").ShouldBeEmpty();
        var (code, after, _) = await CliRunner.RunAsync(CliRunner.HostFor(hub), "mcp", "--check");

        code.ShouldBe(ExitCode.Ok);
        Lines(before).Single(l => l.StartsWith("codex", StringComparison.Ordinal)).ShouldContain("Noch nicht gelesen");
        machine.Ran("codex").ShouldBe(["mcp list --json"]);
        machine.Changes().ShouldBeEmpty();
        Cells(Lines(after).Single(l => l.StartsWith("codex", StringComparison.Ordinal))).ShouldBe(["codex", "fehlt", "-", "-"]);
    }

    [Fact]
    public async Task The_table_names_state_other_entries_and_a_hint_for_each_cli()
    {
        var (machine, hub) = await OpenSetAsync();
        await using var _hub = hub;
        machine.Entries["claude"]["mcpmcp"] = Url;
        machine.Entries["claude"]["zweiter"] = Elsewhere;
        machine.Entries["codex"]["mcpmcp"] = Elsewhere;

        var (_, output, _) = await CliRunner.RunAsync(CliRunner.HostFor(hub), "mcp", "--check");

        var lines = Lines(output);
        Cells(lines[0]).ShouldBe(["CLI", "STAND", "ANDERE EINTRÄGE", "HINWEIS"]);
        Cells(lines.Single(l => l.StartsWith("claude", StringComparison.Ordinal))).ShouldBe(["claude", "eingetragen", "zweiter", "-"]);
        Cells(lines.Single(l => l.StartsWith("codex", StringComparison.Ordinal))).ShouldBe(["codex", "anders eingetragen", "-", "-"]);
        Cells(lines.Single(l => l.StartsWith("generic", StringComparison.Ordinal))).Take(2).ShouldBe(["generic", "kennt kein MCP"]);
        lines.Single(l => l.StartsWith("opencode", StringComparison.Ordinal)).ShouldContain("liest den Stand hier deshalb nicht");
        lines.ShouldContain($"Eintrag: mcpmcp → {Url} (ohne Token)");
    }

    [Fact]
    public async Task Below_the_table_stand_the_commands_the_hub_would_run_and_those_for_the_user()
    {
        var (_, hub) = await OpenSetAsync("GATEWAY_VAR");
        await using var _hub = hub;

        var (_, output, _) = await CliRunner.RunAsync(CliRunner.HostFor(hub), "mcp", "--check");

        var lines = Lines(output);
        lines.ShouldContain($"tirnanog mcp apply codex   führt aus: codex mcp add mcpmcp --url {Url} --bearer-token-env-var GATEWAY_VAR");
        lines.Single(l => l.StartsWith("tirnanog mcp apply claude", StringComparison.Ordinal))
            .ShouldEndWith("--header 'Authorization: Bearer ${GATEWAY_VAR}'");
        lines.ShouldContain($"agy mcp add --header 'Authorization: Bearer <TOKEN>' mcpmcp {Url}");
        lines.ShouldNotContain(l => l.StartsWith("tirnanog mcp apply agy", StringComparison.Ordinal));
    }

    [Fact]
    public async Task With_json_the_raw_report_of_the_service_is_printed()
    {
        var (_, hub) = await OpenSetAsync();
        await using var _hub = hub;

        var (code, output, _) = await CliRunner.RunAsync(CliRunner.HostFor(hub), "mcp", "--check", "--json");

        code.ShouldBe(ExitCode.Ok);
        var report = JsonSerializer.Deserialize(output, ProtocolJson.Default.McpReport).ShouldNotBeNull();
        report.Entries.Single(e => e.HarnessId == "codex").State.ShouldBe(McpState.Absent);
        output.ShouldContain("\"state\":\"absent\"");
    }

    // ---- Eintragen --------------------------------------------------------------------------------

    [Fact]
    public async Task Apply_shows_the_command_asks_and_runs_it_after_a_yes()
    {
        var (machine, hub) = await OpenSetAsync();
        await using var _hub = hub;

        var (code, output, _) = await CliRunner.RunAsync(Keyboard(hub, "j"), "mcp", "apply", "codex");

        code.ShouldBe(ExitCode.Ok);
        var lines = Lines(output);
        lines.ShouldContain("Stand in codex: fehlt");
        lines.ShouldContain($"Befehl: codex mcp add mcpmcp --url {Url}");
        lines[^1].ShouldBe("Ausführen? [j/N] Eingetragen.");
        machine.Changes().ShouldBe([$"mcp add mcpmcp --url {Url}"]);
        machine.Entries["codex"]["mcpmcp"].ShouldBe(Url);
    }

    [Theory]
    [InlineData("n")]
    [InlineData("")]
    [InlineData("vielleicht")]
    public async Task Anything_but_a_yes_runs_nothing(string typed)
    {
        var (machine, hub) = await OpenSetAsync();
        await using var _hub = hub;

        var (code, output, _) = await CliRunner.RunAsync(Keyboard(hub, typed), "mcp", "apply", "codex");

        code.ShouldBe(ExitCode.Ok);
        Lines(output)[^1].ShouldBe("Ausführen? [j/N] Nichts ausgeführt.");
        machine.Changes().ShouldBeEmpty();
    }

    [Fact]
    public async Task Without_a_terminal_apply_runs_only_with_yes()
    {
        var (machine, hub) = await OpenSetAsync();
        await using var _hub = hub;

        var (refused, _, error) = await CliRunner.RunAsync(Piped(hub), "mcp", "apply", "codex");
        machine.Changes().ShouldBeEmpty();
        var (code, output, _) = await CliRunner.RunAsync(Piped(hub), "mcp", "apply", "codex", "--yes");

        refused.ShouldBe(ExitCode.Failed);
        error.ShouldContain("--yes");
        code.ShouldBe(ExitCode.Ok);
        Lines(output)[^1].ShouldBe("Eingetragen.");
        machine.Changes().Count.ShouldBe(1);
    }

    [Fact]
    public async Task Apply_on_a_present_entry_does_nothing_and_does_not_ask()
    {
        var (machine, hub) = await OpenSetAsync();
        await using var _hub = hub;
        machine.Entries["codex"]["mcpmcp"] = Url;

        var (code, output, _) = await CliRunner.RunAsync(Piped(hub), "mcp", "apply", "codex");

        code.ShouldBe(ExitCode.Ok);
        output.Trim().ShouldBe("Nichts zu tun: „mcpmcp“ steht in codex schon.");
        machine.Changes().ShouldBeEmpty();
    }

    [Fact]
    public async Task An_entry_that_differs_needs_replace()
    {
        var (machine, hub) = await OpenSetAsync();
        await using var _hub = hub;
        machine.Entries["claude"]["mcpmcp"] = Elsewhere;

        var (refused, _, error) = await CliRunner.RunAsync(Keyboard(hub, "j"), "mcp", "apply", "claude");
        machine.Changes().ShouldBeEmpty();
        var (code, output, _) = await CliRunner.RunAsync(Keyboard(hub, "j"), "mcp", "apply", "claude", "--replace");

        refused.ShouldBe(ExitCode.Failed);
        error.ShouldContain("--replace");
        code.ShouldBe(ExitCode.Ok);
        Lines(output).ShouldContain("Stand in claude: anders eingetragen");
        machine.Changes().ShouldBe(["mcp remove mcpmcp --scope user", $"mcp add --transport http --scope user mcpmcp {Url}"]);
    }

    [Fact]
    public async Task What_the_user_must_run_is_printed_and_not_run()
    {
        var (machine, hub) = await OpenSetAsync("GATEWAY_VAR");
        await using var _hub = hub;

        var (code, output, error) = await CliRunner.RunAsync(Keyboard(hub, "j"), "mcp", "apply", "agy", "--yes");

        code.ShouldBe(ExitCode.Failed);
        output.ShouldBeEmpty();
        error.ShouldContain("selbst ausführen");
        error.ShouldContain($"agy mcp add --header 'Authorization: Bearer <TOKEN>' mcpmcp {Url}");
        machine.Changes().ShouldBeEmpty();
    }

    [Fact]
    public async Task A_cli_the_hub_cannot_read_is_applied_to_only_with_replace_and_says_so_afterwards()
    {
        var (machine, hub) = await OpenSetAsync();
        await using var _hub = hub;

        var (refused, _, error) = await CliRunner.RunAsync(Keyboard(hub, "j"), "mcp", "apply", "opencode");
        var (code, output, _) = await CliRunner.RunAsync(Keyboard(hub, "j"), "mcp", "apply", "opencode", "--replace");

        refused.ShouldBe(ExitCode.Failed);
        error.ShouldContain("--replace");
        code.ShouldBe(ExitCode.Ok);
        Lines(output)[^1].ShouldStartWith("Ausführen? [j/N] Ausgeführt. Der Stand ist nicht lesbar:");
        machine.Changes().ShouldBe([$"mcp add --global mcpmcp --url {Url}"]);
    }

    [Theory]
    [InlineData("generic")]
    [InlineData("gibtsnicht")]
    public async Task A_cli_without_mcp_or_unknown_to_the_hub_fails(string harnessId)
    {
        var (machine, hub) = await OpenSetAsync();
        await using var _hub = hub;

        var (code, _, error) = await CliRunner.RunAsync(Keyboard(hub, "j"), "mcp", "apply", harnessId);

        code.ShouldBe(ExitCode.Failed);
        error.ShouldStartWith("mcp apply:");
        machine.Changes().ShouldBeEmpty();
    }

    [Fact]
    public async Task With_json_and_yes_apply_prints_the_report_after_the_command()
    {
        var (machine, hub) = await OpenSetAsync();
        await using var _hub = hub;

        var (code, output, _) = await CliRunner.RunAsync(Piped(hub), "mcp", "apply", "codex", "--yes", "--json");

        code.ShouldBe(ExitCode.Ok);
        JsonSerializer.Deserialize(output, ProtocolJson.Default.McpReport).ShouldNotBeNull()
            .Entries.Single(e => e.HarnessId == "codex").State.ShouldBe(McpState.Present);
        machine.Changes().Count.ShouldBe(1);
    }

    // ---- Entfernen --------------------------------------------------------------------------------

    [Fact]
    public async Task Remove_asks_and_runs_the_remove_command_of_the_cli()
    {
        var (machine, hub) = await OpenSetAsync();
        await using var _hub = hub;
        machine.Entries["codex"]["mcpmcp"] = Url;
        machine.Entries["codex"]["dritter"] = null;

        var (declined, _, _) = await CliRunner.RunAsync(Keyboard(hub, "n"), "mcp", "remove", "codex");
        machine.Changes().ShouldBeEmpty();
        var (code, output, _) = await CliRunner.RunAsync(Keyboard(hub, "ja"), "mcp", "remove", "codex");

        declined.ShouldBe(ExitCode.Ok);
        code.ShouldBe(ExitCode.Ok);
        Lines(output)[^1].ShouldBe("Entfernen? [j/N] Entfernt.");
        machine.Changes().ShouldBe(["mcp remove mcpmcp"]);
        machine.Entries["codex"].Keys.ShouldBe(["dritter"]);
    }

    [Fact]
    public async Task Remove_on_an_absent_entry_does_nothing()
    {
        var (machine, hub) = await OpenSetAsync();
        await using var _hub = hub;

        var (code, output, _) = await CliRunner.RunAsync(Piped(hub), "mcp", "remove", "codex");

        code.ShouldBe(ExitCode.Ok);
        output.Trim().ShouldBe("Nichts zu tun: „mcpmcp“ steht in codex nicht.");
        machine.Changes().ShouldBeEmpty();
    }

    [Fact]
    public async Task Remove_refuses_an_entry_with_another_address_and_names_the_file_where_there_is_no_command()
    {
        var (machine, hub) = await OpenSetAsync();
        await using var _hub = hub;
        machine.Entries["codex"]["mcpmcp"] = Elsewhere;

        var (other, _, otherError) = await CliRunner.RunAsync(Keyboard(hub, "j"), "mcp", "remove", "codex", "--yes");
        var (byHand, _, byHandError) = await CliRunner.RunAsync(Keyboard(hub, "j"), "mcp", "remove", "opencode", "--yes");

        other.ShouldBe(ExitCode.Failed);
        otherError.ShouldContain("andere Adresse");
        byHand.ShouldBe(ExitCode.Failed);
        byHandError.ShouldContain("opencode.json");
        machine.Changes().ShouldBeEmpty();
    }

    // ---- Die Freigabe gilt dem Gezeigten (Befund 10 des Reviews) ------------------------------------

    /// <summary>Eine Tastatur, an der zwischen Frage und Antwort etwas geschieht.</summary>
    private sealed class Meanwhile(string typed, Action before) : TextReader
    {
        public override string? ReadLine()
        {
            before();
            return typed;
        }
    }

    [Fact]
    public async Task A_target_another_client_sets_while_apply_asks_is_not_applied()
    {
        var (machine, hub) = await OpenSetAsync();
        await using var _hub = hub;
        var other = await hub.ConnectAsync();
        var host = CliRunner.HostFor(hub) with
        {
            Input = new Meanwhile(
                "j", () => other.SetMcpAsync(new McpTarget("mcpmcp", Elsewhere), TestContext.Current.CancellationToken).GetAwaiter().GetResult()),
            InputRedirected = false,
        };

        var (code, output, error) = await CliRunner.RunAsync(host, "mcp", "apply", "codex");

        output.ShouldContain($"Befehl: codex mcp add mcpmcp --url {Url}");
        code.ShouldBe(ExitCode.Failed);
        error.ShouldContain("nicht mehr der gezeigte");
        machine.Changes().ShouldBeEmpty();
    }

    [Fact]
    public async Task An_entry_another_client_sets_while_remove_asks_is_not_removed()
    {
        var (machine, hub) = await OpenSetAsync();
        await using var _hub = hub;
        machine.Entries["codex"]["mcpmcp"] = Url;
        machine.Entries["codex"]["anderer"] = Elsewhere;
        var other = await hub.ConnectAsync();
        var host = CliRunner.HostFor(hub) with
        {
            Input = new Meanwhile(
                "j", () => other.SetMcpAsync(new McpTarget("anderer", Elsewhere), TestContext.Current.CancellationToken).GetAwaiter().GetResult()),
            InputRedirected = false,
        };

        var (code, output, error) = await CliRunner.RunAsync(host, "mcp", "remove", "codex");

        output.ShouldContain("Eintrag „mcpmcp“ in codex");
        code.ShouldBe(ExitCode.Failed);
        error.ShouldContain("nicht mehr der gezeigte");
        machine.Changes().ShouldBeEmpty();
    }

    [Fact]
    public async Task Remove_never_runs_without_a_question_when_the_state_becomes_readable_in_between()
    {
        // Beim ersten Lesen ist der Stand nicht zu deuten, der Befehl fragt deshalb nicht; beim zweiten, im
        // Dienst, steht der Eintrag da. Entfernt wird trotzdem nichts.
        var (machine, hub) = await OpenSetAsync();
        await using var _hub = hub;
        machine.Entries["codex"]["mcpmcp"] = Url;
        machine.Garbled.Add("codex");
        var answer = machine.Host.OnQuery!;
        machine.Host.OnQuery = (path, arguments) =>
        {
            answer(path, arguments);
            if (arguments.StartsWith("mcp ", StringComparison.Ordinal))
            {
                machine.Garbled.Remove("codex");
            }
        };

        var (code, _, error) = await CliRunner.RunAsync(Keyboard(hub, "j"), "mcp", "remove", "codex");

        code.ShouldBe(ExitCode.Failed);
        error.ShouldContain("erst nach der Rückfrage");
        machine.Changes().ShouldBeEmpty();
        machine.Entries["codex"].Keys.ShouldBe(["mcpmcp"]);
    }
}
