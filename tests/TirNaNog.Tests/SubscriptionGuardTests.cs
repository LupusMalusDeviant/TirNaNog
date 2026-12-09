using TirNaNog.Core;

namespace TirNaNog.Tests;

/// <summary>Tests für SubscriptionGuard: der Abo-Schutz aus ADR 0001.</summary>
public sealed class SubscriptionGuardTests
{
    [Fact]
    public void Every_key_variable_is_removed()
    {
        var environment = new Dictionary<string, string?>();

        SubscriptionGuard.Scrub(environment, _ => null);

        foreach (var name in SubscriptionGuard.KeyVariables)
        {
            environment.ShouldContainKeyAndValue(name, null);
        }
    }

    [Fact]
    public void Only_variables_that_were_actually_set_are_reported()
    {
        var environment = new Dictionary<string, string?>();

        var removed = SubscriptionGuard.Scrub(environment, name => name == "ANTHROPIC_API_KEY" ? "sk-test" : null);

        removed.ShouldBe(["ANTHROPIC_API_KEY"]);
    }

    [Fact]
    public void A_key_planned_by_the_profile_is_removed_and_reported_too()
    {
        var environment = new Dictionary<string, string?> { ["OPENAI_API_KEY"] = "sk-test" };

        var removed = SubscriptionGuard.Scrub(environment, _ => null);

        removed.ShouldBe(["OPENAI_API_KEY"]);
        environment["OPENAI_API_KEY"].ShouldBeNull();
    }

    [Fact]
    public void Other_variables_stay_as_they_are()
    {
        // Vertrag 0004, Regel 21: der Schutz gilt für jedes Profil und fasst nur die Schlüsselvariablen an.
        var environment = new Dictionary<string, string?> { ["HTTP_PROXY"] = "http://proxy:3128", ["LEER"] = null };

        var removed = SubscriptionGuard.Scrub(environment, _ => "gesetzt");

        removed.ShouldBe(SubscriptionGuard.KeyVariables);
        environment["HTTP_PROXY"].ShouldBe("http://proxy:3128");
        environment.ShouldContainKeyAndValue("LEER", null);
        environment.Count.ShouldBe(2 + SubscriptionGuard.KeyVariables.Count);
    }

    [Theory]
    [InlineData("-p", "-p", "hallo")]
    [InlineData("--print", "--model", "x", "--print")]
    [InlineData("exec", "exec", "tu etwas")]
    [InlineData("run", "run")]
    [InlineData("--prompt", "--prompt", "tu etwas")]
    [InlineData("--print", "--print=json")]
    [InlineData("--prompt", "--session", "ses_1", "--prompt=tu etwas")]
    [InlineData("-p", "--settings", "x.json", "-p")]
    [InlineData("exec", "exec", "--print")]
    public void Headless_switch_is_found(string expected, params string[] arguments)
    {
        SubscriptionGuard.FindHeadlessSwitch(arguments).ShouldBe(expected);
    }

    [Theory]
    [InlineData]
    [InlineData("--model", "opus")]
    [InlineData("--resume", "exec")]
    [InlineData("--settings", "{}", "--session-id", "run")]
    [InlineData("resume", "0199a1b2-c3d4-7e5f-8a6b-7c8d9e0f1a2b", "--no-daemon")]
    [InlineData("--session", "ses_1", "run")]
    [InlineData("--printer", "x")]
    [InlineData("--prompt-file=x")]
    [InlineData("-px")]
    [InlineData("-c", "hooks.Stop=[{hooks=[{type='command',command='tirnanog signal --event Stop',timeout=10}]}]")]
    public void Interactive_arguments_pass(params string[] arguments)
    {
        SubscriptionGuard.FindHeadlessSwitch(arguments).ShouldBeNull();
    }

    [Fact]
    public void Every_headless_command_is_refused_in_first_place_and_only_there()
    {
        SubscriptionGuard.HeadlessCommands.ShouldBe(
            ["exec", "e", "run", "review", "acp", "serve", "api", "queue", "app-server", "exec-server", "mini"]);
        foreach (var command in SubscriptionGuard.HeadlessCommands)
        {
            SubscriptionGuard.FindHeadlessSwitch([command, "tu etwas"]).ShouldBe(command);
            SubscriptionGuard.FindHeadlessSwitch(["--cwd", command]).ShouldBeNull();
        }
    }
}
