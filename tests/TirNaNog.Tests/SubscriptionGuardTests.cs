using TirNaNog.Core;

namespace TirNaNog.Tests;

/// <summary>Tests für SubscriptionGuard: der Abo-Schutz aus ADR 0001.</summary>
public sealed class SubscriptionGuardTests
{
    [Fact]
    public void Subscription_profile_removes_every_key_variable()
    {
        var environment = new Dictionary<string, string?>();

        SubscriptionGuard.Scrub(Billing.Subscription, environment, _ => null);

        foreach (var name in SubscriptionGuard.KeyVariables)
        {
            environment.ShouldContainKeyAndValue(name, null);
        }
    }

    [Fact]
    public void Only_variables_that_were_actually_set_are_reported()
    {
        var environment = new Dictionary<string, string?>();

        var removed = SubscriptionGuard.Scrub(
            Billing.Subscription, environment, name => name == "ANTHROPIC_API_KEY" ? "sk-test" : null);

        removed.ShouldBe(["ANTHROPIC_API_KEY"]);
    }

    [Fact]
    public void A_key_planned_by_the_profile_is_removed_and_reported_too()
    {
        var environment = new Dictionary<string, string?> { ["OPENAI_API_KEY"] = "sk-test" };

        var removed = SubscriptionGuard.Scrub(Billing.Subscription, environment, _ => null);

        removed.ShouldBe(["OPENAI_API_KEY"]);
        environment["OPENAI_API_KEY"].ShouldBeNull();
    }

    [Fact]
    public void Local_profile_is_left_alone()
    {
        var environment = new Dictionary<string, string?> { ["OPENAI_API_KEY"] = "lokal" };

        var removed = SubscriptionGuard.Scrub(Billing.Local, environment, _ => "gesetzt");

        removed.ShouldBeEmpty();
        environment.ShouldBe(new Dictionary<string, string?> { ["OPENAI_API_KEY"] = "lokal" });
    }

    [Theory]
    [InlineData("-p", "-p", "hallo")]
    [InlineData("--print", "--model", "x", "--print")]
    [InlineData("exec", "exec", "tu etwas")]
    [InlineData("run", "run")]
    public void Headless_switch_is_found(string expected, params string[] arguments)
    {
        SubscriptionGuard.FindHeadlessSwitch(arguments).ShouldBe(expected);
    }

    [Theory]
    [InlineData]
    [InlineData("--model", "opus")]
    [InlineData("--resume", "exec")]
    [InlineData("--settings", "{}", "--session-id", "run")]
    public void Interactive_arguments_pass(params string[] arguments)
    {
        SubscriptionGuard.FindHeadlessSwitch(arguments).ShouldBeNull();
    }
}
