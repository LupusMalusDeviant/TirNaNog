using System.Text.Json;
using TirNaNog.Adapters;
using TirNaNog.Core;
using TirNaNog.Protocol;
using TirNaNog.Tests.Support;

namespace TirNaNog.Tests;

/// <summary>
/// Tests für die MCP-Bindungen der Adapter (Vertrag 0006, Regeln 16 bis 21) gegen Ausgaben, wie die CLIs sie
/// am 2026-12-10 an umgelegten Konfigurationen geliefert haben. Zugangsdaten stehen hier keine: wo eine CLI
/// einen Kopf oder eine Umgebung zeigt, steht der Platzhalter <see cref="Placeholder"/>. Ein Test prüft genau
/// ein Verhalten, und sein Name sagt, welches.
/// </summary>
public sealed class McpBindingTests
{
    /// <summary>Steht in den Ausgaben dort, wo eine CLI einen Wert zeigt, den der Hub nicht behalten darf.</summary>
    private const string Placeholder = "<KOPFWERT>";

    private const string ClaudePresent = $"""
        mcpmcp:
          Scope: User config (available in all your projects)
          Status: ✓ Connected
          Type: http
          URL: https://gateway.example/mcp
          Headers:
            X-Kopf: {Placeholder}

        To remove this server, run: claude mcp remove mcpmcp -s user
        """;

    private const string ClaudeStdio = """
        mcpmcp:
          Scope: User config (available in all your projects)
          Status: - Not checked (folder not trusted; run `claude` here)
          Type: stdio
          Command: node
          Args: nichts.js
        """;

    private const string CodexList = $$"""
        WARNING: proceeding, even though we could not create PATH aliases
        [
          {
            "name": "dritter",
            "enabled": false,
            "transport": { "type": "stdio", "command": "node", "args": ["nichts.js"], "env": { "NAME": "{{Placeholder}}" } },
            "auth_status": "unsupported"
          },
          {
            "name": "mcpmcp",
            "enabled": true,
            "transport": {
              "type": "streamable_http",
              "url": "https://gateway.example/mcp?wert={{Placeholder}}",
              "http_headers": { "X-Kopf": "{{Placeholder}}" }
            },
            "auth_status": "unsupported"
          }
        ]
        """;

    private const string AgyList = """
        NAME    TYPE   STATUS    COMMAND/URL
        mcpmcp  http   enabled   https://gateway.example/mcp
        lokal   stdio  disabled  node server.js --port 3
        """;

    private static readonly McpTarget Plain = new("mcpmcp", "https://gateway.example/mcp");

    private static readonly McpTarget WithVariable = new("mcpmcp", "https://gateway.example/mcp", "GATEWAY_VAR");

    private static McpBinding Binding(string id) =>
        AdapterCatalog.Create(new FakeHost()).Single(adapter => adapter.Id == id).Mcp.ShouldNotBeNull();

    private static string Json(IReadOnlyList<McpSeen> seen) => JsonSerializer.Serialize(seen, ProtocolJson.Default.IReadOnlyListMcpSeen);

    // ---- Wer eine Bindung hat ---------------------------------------------------------------------

    [Fact]
    public void The_four_clis_have_a_binding_and_the_shell_has_none()
    {
        AdapterCatalog.Create(new FakeHost()).ToDictionary(adapter => adapter.Id, adapter => (adapter.Mcp is not null, adapter.Capabilities.Mcp))
            .ShouldBe(
                new Dictionary<string, (bool, bool)>
                {
                    ["claude"] = (true, true),
                    ["codex"] = (true, true),
                    ["opencode"] = (true, true),
                    ["agy"] = (true, true),
                    ["generic"] = (false, false),
                },
                ignoreOrder: true);
    }

    // ---- Claude Code ------------------------------------------------------------------------------

    [Fact]
    public void Claude_is_asked_for_the_entry_and_for_a_name_nobody_has()
    {
        Binding("claude").ReadCommands("mcpmcp").ShouldBe([["mcp", "get", "mcpmcp"], ["mcp", "get", ClaudeMcp.Nobody]]);
    }

    [Fact]
    public void Claude_names_type_and_address_of_an_entry_and_the_others_in_its_complaint()
    {
        var seen = Binding("claude").Interpret(
            "mcpmcp",
            [ClaudePresent, $"No MCP server named \"{ClaudeMcp.Nobody}\". Configured servers: dritter, mcpmcp, zweiter"]);

        seen.ShouldBe([new McpSeen("mcpmcp", "https://gateway.example/mcp"), new McpSeen("dritter", null), new McpSeen("zweiter", null)]);
    }

    [Fact]
    public void Nothing_of_a_header_claude_prints_is_kept()
    {
        Json(Binding("claude").Interpret("mcpmcp", [ClaudePresent, null]).ShouldNotBeNull()).ShouldNotContain("KOPFWERT");
    }

    [Fact]
    public void Claude_complaining_about_the_name_means_absent_and_lists_the_others()
    {
        var seen = Binding("claude").Interpret(
            "mcpmcp", ["No MCP server named \"mcpmcp\". Configured servers: dritter, probe", null]);

        seen.ShouldBe([new McpSeen("dritter", null), new McpSeen("probe", null)]);
        McpRules.Decide(Plain, seen!).ShouldBe(McpState.Absent);
    }

    [Fact]
    public void Claude_without_any_entry_is_absent_too()
    {
        Binding("claude").Interpret("mcpmcp", ["No MCP server named \"mcpmcp\".", null]).ShouldBe([]);
    }

    [Fact]
    public void A_stdio_entry_of_the_same_name_in_claude_differs()
    {
        var seen = Binding("claude").Interpret("mcpmcp", [ClaudeStdio, null]).ShouldNotBeNull();

        seen.ShouldBe([new McpSeen("mcpmcp", null)]);
        McpRules.Decide(Plain, seen).ShouldBe(McpState.Differs);
    }

    [Theory]
    [InlineData("error: unknown command 'get'")]
    [InlineData("anderer:\n  Type: http\n  URL: https://gateway.example/mcp")]
    [InlineData("")]
    public void What_claude_prints_and_the_binding_cannot_read_is_unknown(string output)
    {
        Binding("claude").Interpret("mcpmcp", [output, null]).ShouldBeNull();
        Binding("claude").Interpret("mcpmcp", [null, null]).ShouldBeNull();
    }

    [Fact]
    public void Claude_takes_the_name_of_a_variable_and_replaces_it_itself()
    {
        var add = Binding("claude").Add(WithVariable);

        add.ByHand.ShouldBeFalse();
        add.Arguments.ShouldBe(
            ["mcp", "add", "--transport", "http", "--scope", "user", "mcpmcp", "https://gateway.example/mcp", "--header", "Authorization: Bearer ${GATEWAY_VAR}"]);
        Binding("claude").Add(Plain).Arguments.ShouldBe(["mcp", "add", "--transport", "http", "--scope", "user", "mcpmcp", "https://gateway.example/mcp"]);
    }

    [Fact]
    public void Claude_refuses_a_taken_name_and_removes_from_the_user_scope()
    {
        Binding("claude").AddReplaces.ShouldBeFalse();
        Binding("claude").Remove("mcpmcp").ShouldBe(["mcp", "remove", "mcpmcp", "--scope", "user"]);
    }

    // ---- Codex ------------------------------------------------------------------------------------

    [Fact]
    public void Codex_lists_name_address_and_whether_an_entry_is_on()
    {
        Binding("codex").ReadCommands("mcpmcp").ShouldBe([["mcp", "list", "--json"]]);
        Binding("codex").Interpret("mcpmcp", [CodexList])
            .ShouldBe([new McpSeen("dritter", null, Enabled: false), new McpSeen("mcpmcp", "https://gateway.example/mcp")]);
    }

    [Fact]
    public void Nothing_of_headers_environment_or_query_codex_prints_is_kept()
    {
        Json(Binding("codex").Interpret("mcpmcp", [CodexList]).ShouldNotBeNull()).ShouldNotContain("KOPFWERT");
    }

    [Fact]
    public void An_empty_list_from_codex_means_no_entries()
    {
        Binding("codex").Interpret("mcpmcp", ["[]"]).ShouldBe([]);
    }

    [Theory]
    [InlineData("Error: No such command")]
    [InlineData("[ { \"enabled\": true } ]")]
    [InlineData("[ kaputt")]
    public void What_codex_prints_and_the_binding_cannot_read_is_unknown(string output)
    {
        Binding("codex").Interpret("mcpmcp", [output]).ShouldBeNull();
        Binding("codex").Interpret("mcpmcp", [null]).ShouldBeNull();
    }

    [Fact]
    public void Codex_takes_the_name_of_a_variable()
    {
        var add = Binding("codex").Add(WithVariable);

        add.ByHand.ShouldBeFalse();
        add.Arguments.ShouldBe(["mcp", "add", "mcpmcp", "--url", "https://gateway.example/mcp", "--bearer-token-env-var", "GATEWAY_VAR"]);
        Binding("codex").Add(Plain).Arguments.ShouldBe(["mcp", "add", "mcpmcp", "--url", "https://gateway.example/mcp"]);
        Binding("codex").Remove("mcpmcp").ShouldBe(["mcp", "remove", "mcpmcp"]);
    }

    // ---- AGY --------------------------------------------------------------------------------------

    [Fact]
    public void Agy_prints_a_table_with_name_type_status_and_address()
    {
        Binding("agy").ReadCommands("mcpmcp").ShouldBe([["mcp", "list"]]);
        Binding("agy").Interpret("mcpmcp", [AgyList])
            .ShouldBe([new McpSeen("mcpmcp", "https://gateway.example/mcp"), new McpSeen("lokal", null, Enabled: false)]);
    }

    [Fact]
    public void A_table_without_rows_or_a_plain_no_from_agy_means_no_entries()
    {
        Binding("agy").Interpret("mcpmcp", ["NAME  TYPE  STATUS  COMMAND/URL\n"]).ShouldBe([]);
        Binding("agy").Interpret("mcpmcp", ["No MCP servers configured.\n"]).ShouldBe([]);
    }

    [Theory]
    [InlineData("Usage: agy.exe mcp <subcommand>")]
    [InlineData("NAME  TYPE  STATUS  COMMAND/URL\nkaputt")]
    public void What_agy_prints_and_the_binding_cannot_read_is_unknown(string output)
    {
        Binding("agy").Interpret("mcpmcp", [output]).ShouldBeNull();
    }

    [Fact]
    public void Agy_takes_the_value_only_literally_so_the_user_runs_that_command()
    {
        var add = Binding("agy").Add(WithVariable);

        add.ByHand.ShouldBeTrue();
        add.Arguments.ShouldBe(["mcp", "add", "--header", $"Authorization: Bearer {McpRules.TokenPlaceholder}", "mcpmcp", "https://gateway.example/mcp"]);
        Binding("agy").Add(Plain).Arguments.ShouldBe(["mcp", "add", "mcpmcp", "https://gateway.example/mcp"]);
        Binding("agy").Add(Plain).ByHand.ShouldBeFalse();
        Binding("agy").Remove("mcpmcp").ShouldBe(["mcp", "remove", "mcpmcp"]);
    }

    // ---- OpenCode ---------------------------------------------------------------------------------

    [Fact]
    public void The_hub_does_not_read_opencode_and_says_why()
    {
        var binding = Binding("opencode");

        binding.Unreadable.ShouldNotBeNull().ShouldContain("liest den Stand hier deshalb nicht");
        binding.ReadCommands("mcpmcp").ShouldBeEmpty();
        binding.Interpret("mcpmcp", []).ShouldBeNull();
    }

    [Fact]
    public void Opencode_takes_the_value_only_literally_and_has_no_command_to_remove()
    {
        var binding = Binding("opencode");

        binding.Add(Plain).Arguments.ShouldBe(["mcp", "add", "--global", "mcpmcp", "--url", "https://gateway.example/mcp"]);
        binding.Add(Plain).ByHand.ShouldBeFalse();
        binding.Add(WithVariable).ByHand.ShouldBeTrue();
        binding.Add(WithVariable).Arguments.ShouldContain($"Authorization=Bearer {McpRules.TokenPlaceholder}");
        binding.Remove("mcpmcp").ShouldBeNull();
        binding.RemoveByHand("mcpmcp").ShouldNotBeNull().ShouldContain("opencode.json");
    }

    // ---- Für alle ---------------------------------------------------------------------------------

    [Theory]
    [InlineData("claude")]
    [InlineData("codex")]
    [InlineData("opencode")]
    [InlineData("agy")]
    public void What_the_hub_would_run_carries_no_placeholder_and_what_the_user_runs_carries_it(string id)
    {
        var add = Binding(id).Add(WithVariable);

        add.Arguments.Any(argument => argument.Contains(McpRules.TokenPlaceholder, StringComparison.Ordinal)).ShouldBe(add.ByHand);
        Binding(id).Add(Plain).ByHand.ShouldBeFalse();
    }

    [Theory]
    [InlineData("claude")]
    [InlineData("codex")]
    [InlineData("opencode")]
    [InlineData("agy")]
    public void Every_command_of_a_binding_is_an_mcp_command_of_its_cli(string id)
    {
        var binding = Binding(id);

        binding.Program.ShouldBe(id);
        binding.Add(WithVariable).Arguments.Take(2).ShouldBe(["mcp", "add"]);
        (binding.Remove("mcpmcp") ?? ["mcp", "remove"]).Take(2).ShouldBe(["mcp", "remove"]);
        binding.ReadCommands("mcpmcp").ShouldAllBe(command => command[0] == "mcp" && (command[1] == "get" || command[1] == "list"));
    }
}
