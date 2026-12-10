using TirNaNog.Core;

namespace TirNaNog.Tests;

/// <summary>
/// Tests für die Regeln des MCP-Abgleichs (Vertrag 0006, Regeln 14 bis 17), soweit sie ohne Ein- und Ausgabe
/// auskommen. Ein Test prüft genau ein Verhalten, und sein Name sagt, welches.
/// </summary>
public sealed class McpRulesTests
{
    private static McpTarget Target(string url = "https://gateway.example/mcp", string name = "mcpmcp", string? variable = null) =>
        new(name, url, variable);

    [Theory]
    [InlineData("mcpmcp", true)]
    [InlineData("bifrost-2_a", true)]
    [InlineData("", false)]
    [InlineData("Bifrost", false)]
    [InlineData("mit leer", false)]
    [InlineData("punkt.punkt", false)]
    [InlineData("abcdefghijklmnopqrstuvwxyz0123456", false)]
    public void A_name_takes_lower_case_digits_dash_and_underscore_up_to_32(string name, bool valid)
    {
        McpRules.ValidName(name).ShouldBe(valid);
    }

    [Theory]
    [InlineData("BIFROST_TOKEN", true)]
    [InlineData("_X1", true)]
    [InlineData("bifrost_token", false)]
    [InlineData("1TOKEN", false)]
    [InlineData("MIT-STRICH", false)]
    [InlineData("ANTHROPIC_API_KEY", false)]
    [InlineData("OPENAI_API_KEY", false)]
    public void A_variable_takes_upper_case_and_is_no_key_variable_of_the_subscription_guard(string name, bool valid)
    {
        McpRules.ValidVariable(name).ShouldBe(valid);
    }

    [Fact]
    public void A_plain_target_has_no_problem()
    {
        McpRules.Problem(Target()).ShouldBeNull();
        McpRules.Problem(Target("http://192.0.2.7:8080/mcp", variable: "BIFROST_TOKEN")).ShouldBeNull();
    }

    [Theory]
    [InlineData("ftp://gateway.example/mcp")]
    [InlineData("gateway.example/mcp")]
    [InlineData("https://nutzer:geheim@gateway.example/mcp")]
    [InlineData("https://gateway.example/mcp?token=geheim")]
    [InlineData("https://gateway.example/mcp#geheim")]
    [InlineData("https://gateway.example/m cp")]
    [InlineData("https://gateway.example/%2e")]
    public void An_address_that_could_carry_a_token_or_is_no_http_address_is_refused(string url)
    {
        McpRules.Problem(Target(url)).ShouldNotBeNull().Field.ShouldBe("url");
    }

    [Fact]
    public void The_problem_names_the_field()
    {
        McpRules.Problem(Target(name: "Groß")).ShouldNotBeNull().Field.ShouldBe("name");
        McpRules.Problem(Target(variable: "klein")).ShouldNotBeNull().Field.ShouldBe("tokenVariable");
        McpRules.Problem(Target(variable: "GEMINI_API_KEY")).ShouldNotBeNull().Reason.ShouldContain("Abo-Schutz");
    }

    [Theory]
    [InlineData("https://gateway.example/mcp?token=geheim#x", "https://gateway.example/mcp")]
    [InlineData("https://nutzer:geheim@Gateway.Example:8443/mcp", "https://gateway.example:8443/mcp")]
    [InlineData("http://192.0.2.7:80/", "http://192.0.2.7/")]
    public void What_is_kept_of_a_read_address_has_no_user_no_query_and_no_fragment(string read, string kept)
    {
        McpRules.Shown(read).ShouldBe(kept);
    }

    [Theory]
    [InlineData("node")]
    [InlineData("C:\\tools\\server.exe")]
    [InlineData(null)]
    public void What_is_no_http_address_is_not_kept(string? read)
    {
        McpRules.Shown(read).ShouldBeNull();
    }

    [Theory]
    [InlineData("https://gateway.example/mcp", "https://GATEWAY.example/mcp/", true)]
    [InlineData("https://gateway.example/mcp", "https://gateway.example:443/mcp", true)]
    [InlineData("https://gateway.example/mcp", "http://gateway.example/mcp", false)]
    [InlineData("https://gateway.example/mcp", "https://gateway.example/MCP", false)]
    [InlineData("https://gateway.example/mcp", "https://gateway.example:8443/mcp", false)]
    [InlineData("https://gateway.example/mcp", null, false)]
    public void Two_addresses_are_the_same_up_to_host_case_default_port_and_a_trailing_slash(string one, string? other, bool same)
    {
        McpRules.SameAddress(one, other).ShouldBe(same);
    }

    [Fact]
    public void The_state_follows_from_name_and_address()
    {
        var target = Target();

        McpRules.Decide(target, []).ShouldBe(McpState.Absent);
        McpRules.Decide(target, [new McpSeen("anderer", "https://gateway.example/mcp")]).ShouldBe(McpState.Absent);
        McpRules.Decide(target, [new McpSeen("mcpmcp", "https://gateway.example/mcp")]).ShouldBe(McpState.Present);
        McpRules.Decide(target, [new McpSeen("mcpmcp", "https://woanders.example/mcp")]).ShouldBe(McpState.Differs);
    }

    [Fact]
    public void A_taken_name_without_an_address_differs()
    {
        // Ein stdio-Eintrag gleichen Namens, oder eine Ausgabe, die die Adresse nicht nennt.
        McpRules.Decide(Target(), [new McpSeen("mcpmcp", null)]).ShouldBe(McpState.Differs);
    }

    [Fact]
    public void A_switched_off_entry_with_the_right_address_is_still_present()
    {
        McpRules.Decide(Target(), [new McpSeen("mcpmcp", "https://gateway.example/mcp", Enabled: false)]).ShouldBe(McpState.Present);
    }

    [Fact]
    public void The_others_are_the_other_names_in_order_and_once()
    {
        McpRules.Others("mcpmcp", [new McpSeen("zeta", null), new McpSeen("mcpmcp", null), new McpSeen("alpha", null), new McpSeen("zeta", null)])
            .ShouldBe(["alpha", "zeta"]);
    }

    [Fact]
    public void A_command_line_quotes_what_powershell_would_otherwise_read()
    {
        McpRules.Line(["claude", "mcp", "add", "--header", "Authorization: Bearer ${BIFROST_TOKEN}", "mcpmcp", "https://gateway.example/mcp"])
            .ShouldBe("claude mcp add --header 'Authorization: Bearer ${BIFROST_TOKEN}' mcpmcp https://gateway.example/mcp");
        McpRules.Line(["agy", "mcp", "add", "--header", "Authorization: Bearer <TOKEN>", "x", "http://a/b"])
            .ShouldContain("'Authorization: Bearer <TOKEN>'");
    }

    [Fact]
    public void Every_state_has_words()
    {
        Enum.GetValues<McpState>().Select(McpRules.Label).Distinct().Count().ShouldBe(Enum.GetValues<McpState>().Length);
    }
}
