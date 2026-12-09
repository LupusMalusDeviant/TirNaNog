using TirNaNog.Adapters;
using TirNaNog.Core;
using TirNaNog.Tests.Support;

namespace TirNaNog.Tests;

/// <summary>Tests für die Adapter der Stufe A gegen Vertrag 0003: finden, interaktiv starten, Abo schützen.</summary>
public sealed class AdaptersTests
{
    private static readonly Profile Abo = new("claude-abo", "Claude Code (Abo)", "claude", Billing.Subscription, true, null);

    private static readonly Profile Lokal = new("generic-shell", "PowerShell", "generic", Billing.Local, true, null);

    private static LaunchRequest Request(Profile profile) =>
        new("01JE0000000000000000000000", "zufall", @"C:\projekt", profile, @"C:\daten", 80, 24);

    private static IHarnessAdapter Adapter(FakeHost host, string id) => AdapterCatalog.Create(host).Single(a => a.Id == id);

    [Fact]
    public void The_catalog_holds_the_four_clis_and_the_generic_shell()
    {
        AdapterCatalog.Create(new FakeHost()).Select(a => a.Id).ShouldBe(["claude", "codex", "opencode", "agy", "generic"]);
    }

    [Fact]
    public void A_cli_that_is_not_on_the_path_is_not_installed_and_is_never_run()
    {
        var host = new FakeHost();

        var info = Adapter(host, "codex").Detect();

        info.ShouldBe(new HarnessInfo(Installed: false, Version: null, Path: null, VersionChecked: false));
        host.Queries.ShouldBeEmpty();
    }

    [Fact]
    public void Detection_asks_only_for_the_version()
    {
        var host = new FakeHost().Install("claude", "2.1.340 (Claude Code)");

        var info = Adapter(host, "claude").Detect();

        info.ShouldBe(new HarnessInfo(Installed: true, "2.1.340", @"C:\fake\claude.exe", VersionChecked: true));
        host.Queries.ShouldBe([(@"C:\fake\claude.exe", "--version")]);
    }

    [Theory]
    [InlineData("2.1.340 (Claude Code)", "2.1.340")]
    [InlineData("codex-cli 0.174.0", "0.174.0")]
    [InlineData("agy version 1.5.27\nbuild abc", "1.5.27")]
    [InlineData("v2.2", "2.2")]
    [InlineData("keine Zahl", null)]
    [InlineData("", null)]
    [InlineData(null, null)]
    public void The_version_is_the_first_dotted_number_in_the_output(string? output, string? expected)
    {
        CliAdapter.ParseVersion(output).ShouldBe(expected);
    }

    [Theory]
    [InlineData("3.0.0", false)]
    [InlineData("2.9.1", true)]
    [InlineData("20.1.0", false)]
    [InlineData("unlesbar", false)]
    public void Another_major_version_than_the_checked_one_is_flagged(string output, bool expected)
    {
        var host = new FakeHost().Install("claude", output);

        Adapter(host, "claude").Detect().VersionChecked.ShouldBe(expected);
    }

    [Fact]
    public void The_generic_shell_has_no_checked_version()
    {
        var host = new FakeHost().Install("powershell", "irgendwas");

        Adapter(host, "generic").Detect().VersionChecked.ShouldBeTrue();
    }

    [Fact]
    public void A_launch_carries_session_and_token_in_the_environment()
    {
        var spec = Adapter(new FakeHost(), "claude").BuildLaunch(Request(Abo));

        spec.Program.ShouldBe("claude");
        spec.Environment["TIRNANOG_SESSION"].ShouldBe("01JE0000000000000000000000");
        spec.Environment["TIRNANOG_TOKEN"].ShouldBe("zufall");
    }

    [Fact]
    public void A_subscription_launch_removes_every_key_variable_and_names_those_that_were_set()
    {
        var host = new FakeHost();
        host.Variables["ANTHROPIC_API_KEY"] = "sk-geheim";
        host.Variables["OPENAI_API_KEY"] = "sk-auch";

        var spec = Adapter(host, "claude").BuildLaunch(Request(Abo));

        foreach (var name in SubscriptionGuard.KeyVariables)
        {
            spec.Environment.ShouldContainKeyAndValue(name, null);
        }

        spec.Notices.Count.ShouldBe(2);
        spec.Notices.ShouldContain(n => n.Contains("ANTHROPIC_API_KEY", StringComparison.Ordinal));
        spec.Notices.ShouldContain(n => n.Contains("OPENAI_API_KEY", StringComparison.Ordinal));
        spec.Notices.ShouldAllBe(n => !n.Contains("sk-", StringComparison.Ordinal));
    }

    [Fact]
    public void A_local_launch_leaves_the_environment_alone()
    {
        var host = new FakeHost();
        host.Variables["ANTHROPIC_API_KEY"] = "sk-geheim";

        var spec = Adapter(host, "generic").BuildLaunch(Request(Lokal));

        spec.Environment.Keys.ShouldBe(["TIRNANOG_SESSION", "TIRNANOG_TOKEN"], ignoreOrder: true);
        spec.Notices.ShouldBeEmpty();
    }

    [Fact]
    public void No_adapter_starts_a_cli_headless()
    {
        foreach (var adapter in AdapterCatalog.Create(new FakeHost()))
        {
            var spec = adapter.BuildLaunch(Request(adapter.Id == AdapterCatalog.GenericId ? Lokal : Abo));

            SubscriptionGuard.FindHeadlessSwitch(spec.Arguments).ShouldBeNull($"Adapter {adapter.Id}");
        }
    }

    [Fact]
    public void Stage_a_adapters_have_no_signals_and_cannot_resume()
    {
        foreach (var adapter in AdapterCatalog.Create(new FakeHost()))
        {
            adapter.Capabilities.ShouldBe(new HarnessCapabilities(Signals: false, Resume: false, Usage: false));
            adapter.Interpret(new Signal("Stop", null)).ShouldBeNull();
            adapter.BuildResume(Ended(), Request(Abo)).ShouldBeNull();
        }
    }

    [Fact]
    public void Output_means_working()
    {
        var heuristic = Adapter(new FakeHost(), "generic").Heuristic!;

        heuristic.Observe("PS> "u8, TimeSpan.Zero)!.State.ShouldBe(SessionState.Working);
    }

    [Fact]
    public void Two_quiet_seconds_mean_idle_and_less_means_nothing()
    {
        var heuristic = Adapter(new FakeHost(), "generic").Heuristic!;

        heuristic.Observe([], TimeSpan.FromSeconds(1.9)).ShouldBeNull();
        heuristic.Observe([], TimeSpan.FromSeconds(2))!.State.ShouldBe(SessionState.Idle);
    }

    [Fact]
    public void The_heuristic_never_claims_blocked_or_done()
    {
        var heuristic = Adapter(new FakeHost(), "claude").Heuristic!;

        var states = new[]
        {
            heuristic.Observe("Do you want to proceed? (y/n)"u8, TimeSpan.Zero)?.State,
            heuristic.Observe([], TimeSpan.FromMinutes(5))?.State,
        };

        states.ShouldNotContain(SessionState.Blocked);
        states.ShouldNotContain(SessionState.Done);
    }

    [Fact]
    public void Profiles_follow_the_adapter_and_say_why_they_cannot_start()
    {
        var host = new FakeHost().Install("claude", "2.1.340");
        var claude = Adapter(host, "claude");
        var codex = Adapter(host, "codex");
        var shell = Adapter(host, "generic");

        AdapterCatalog.ProfileFor(claude, claude.Detect())
            .ShouldBe(new Profile("claude-abo", "Claude Code (Abo)", "claude", Billing.Subscription, true, null));
        var missing = AdapterCatalog.ProfileFor(codex, codex.Detect());
        missing.Startable.ShouldBeFalse();
        missing.Reason!.ShouldContain("Codex");
        AdapterCatalog.ProfileFor(shell, shell.Detect()).Id.ShouldBe("generic-shell");
    }

    private static Session Ended() => new(
        "01JE0000000000000000000001", "Alt", "claude-abo", "claude", null, @"C:\projekt", SessionState.Exited,
        DateTimeOffset.UnixEpoch, null, StateSource.Process, false, null, "cli-1", DateTimeOffset.UnixEpoch,
        DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch, 0);
}
