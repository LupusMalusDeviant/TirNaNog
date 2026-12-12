using TirNaNog.Adapters;
using TirNaNog.Core;
using TirNaNog.Tests.Support;

namespace TirNaNog.Tests;

/// <summary>Tests für das, was alle Adapter gemeinsam haben (Vertrag 0003): finden, interaktiv starten, Abo schützen.</summary>
public sealed class AdaptersTests
{
    private static readonly Profile Abo = new("claude-abo", "Claude Code (Abo)", "claude", Billing.Subscription, true, null);

    private static readonly Profile Lokal = new("generic-shell", "PowerShell", "generic", Billing.Local, true, null);

    /// <summary>Je CLI eine Kennung in der Form, die sie selbst vergibt; nur damit lässt sich fortsetzen.</summary>
    private static readonly Dictionary<string, string> SessionIds = new()
    {
        ["claude"] = "3f6c2a9e-5b1d-4c7a-9e2f-0a1b2c3d4e5f",
        ["codex"] = "0199a1b2-c3d4-7e5f-8a6b-7c8d9e0f1a2b",
        ["opencode"] = "ses_19ae0c4d8000ABCDEFGHJKMNPQ",
        ["agy"] = "b7e1c2d3-4f5a-4b6c-8d7e-9f0a1b2c3d4e",
    };

    private static LaunchRequest Request(Profile profile) =>
        new("01JE0000000000000000000000", "zufall", @"C:\projekt", profile, @"C:\daten", 80, 24, @"C:\hub\tirnanog.exe");

    private static IHarnessAdapter Adapter(FakeHost host, string id) => AdapterCatalog.Create(host).Single(a => a.Id == id);

    [Fact]
    public void The_catalog_holds_the_four_clis_and_the_generic_shell()
    {
        AdapterCatalog.Create(new FakeHost()).Select(a => a.Id).ShouldBe(["claude", "codex", "opencode", "agy", "generic"]);
    }

    [Fact]
    public void Only_codex_asks_for_keys_before_a_submit()
    {
        AdapterCatalog.Create(new FakeHost()).Where(a => a.BeforeSubmit is not null).Select(a => a.Id).ShouldBe(["codex"]);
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

    [Theory]
    [InlineData("claude")]
    [InlineData("codex")]
    public void An_inherited_login_token_does_not_reach_a_subscription_session(string id)
    {
        // Claude Code zöge ANTHROPIC_AUTH_TOKEN der Anmeldung des Abos vor: das Abo würde still zur API-Abrechnung.
        var inherited = Guid.NewGuid().ToString("N");
        var host = new FakeHost();
        host.Variables["ANTHROPIC_AUTH_TOKEN"] = inherited;

        var spec = Adapter(host, id).BuildLaunch(Request(Abo));

        SubscriptionGuard.KeyVariables.ShouldContain("ANTHROPIC_AUTH_TOKEN");
        spec.Environment.ShouldContainKeyAndValue("ANTHROPIC_AUTH_TOKEN", null);
        spec.Notices.ShouldHaveSingleItem().ShouldContain("ANTHROPIC_AUTH_TOKEN");
        spec.Notices.ShouldAllBe(n => !n.Contains(inherited, StringComparison.Ordinal));
    }

    [Fact]
    public void A_local_launch_loses_the_key_variables_too()
    {
        // Vertrag 0004, Regel 21: bei jedem Profil, nicht nur bei denen über ein Abo.
        var host = new FakeHost();
        host.Variables["ANTHROPIC_API_KEY"] = "sk-geheim";

        var spec = Adapter(host, "generic").BuildLaunch(Request(Lokal));

        spec.Environment.Keys.ShouldBe(
            [.. SubscriptionGuard.KeyVariables, "TIRNANOG_SESSION", "TIRNANOG_TOKEN"], ignoreOrder: true);
        foreach (var name in SubscriptionGuard.KeyVariables)
        {
            spec.Environment[name].ShouldBeNull();
        }

        spec.Notices.Count.ShouldBe(1);
        spec.Notices[0].ShouldContain("ANTHROPIC_API_KEY");
        spec.Notices[0].ShouldNotContain("sk-");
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
    public void No_adapter_resumes_a_cli_headless()
    {
        foreach (var (id, session) in SessionIds)
        {
            var spec = Adapter(new FakeHost(), id).BuildResume(Recording.Ended(id, session), Request(Abo));

            spec.ShouldNotBeNull($"Adapter {id}");
            SubscriptionGuard.FindHeadlessSwitch(spec.Arguments).ShouldBeNull($"Adapter {id}");
        }
    }

    [Fact]
    public void A_resume_scrubs_the_key_variables_like_a_launch()
    {
        foreach (var (id, session) in SessionIds)
        {
            var host = new FakeHost();
            host.Variables["ANTHROPIC_API_KEY"] = "sk-geheim";

            var spec = Adapter(host, id).BuildResume(Recording.Ended(id, session), Request(Abo))!;

            foreach (var name in SubscriptionGuard.KeyVariables)
            {
                spec.Environment.ShouldContainKeyAndValue(name, null);
            }

            spec.Notices.Count.ShouldBe(1, $"Adapter {id}");
        }
    }

    [Fact]
    public void No_adapter_passes_a_model_or_a_switch_that_skips_the_users_approval()
    {
        string[] forbidden =
        [
            "--model", "-m", "--dangerously-skip-permissions", "--dangerously-bypass-hook-trust",
            "--dangerously-bypass-approvals-and-sandbox", "--yolo", "--full-auto",
        ];
        foreach (var (id, session) in SessionIds)
        {
            var adapter = Adapter(new FakeHost(), id);
            var arguments = adapter.BuildLaunch(Request(Abo)).Arguments
                .Concat(adapter.BuildResume(Recording.Ended(id, session), Request(Abo))!.Arguments);

            arguments.ShouldNotContain(a => forbidden.Contains(a), $"Adapter {id}");
        }
    }

    [Fact]
    public void The_four_clis_report_signals_and_can_resume()
    {
        foreach (var id in SessionIds.Keys)
        {
            // Ein Kontingent nennt jede bis auf OpenCode (Vertrag 0005, Regel 10).
            Adapter(new FakeHost(), id).Capabilities
                .ShouldBe(new HarnessCapabilities(Signals: true, Resume: true, Usage: id != "opencode", Skills: true, Mcp: true), $"Adapter {id}");
        }
    }

    [Fact]
    public void Each_cli_says_where_it_reads_skills_from()
    {
        // Vertrag 0006, Befund: Claude Code ist die Quelle, OpenCode liest sie mit, die anderen lesen das Ziel.
        Adapter(new FakeHost(), "claude").Skills.ShouldBe(SkillReads.Source);
        Adapter(new FakeHost(), "codex").Skills.ShouldBe(SkillReads.Target);
        Adapter(new FakeHost(), "agy").Skills.ShouldBe(SkillReads.Target);
        Adapter(new FakeHost(), "opencode").Skills.ShouldBe(SkillReads.Both);
        Adapter(new FakeHost(), "generic").Skills.ShouldBe(SkillReads.None);
    }

    [Fact]
    public void The_generic_shell_has_no_signals_and_cannot_resume()
    {
        var shell = Adapter(new FakeHost(), "generic");

        shell.Capabilities.ShouldBe(new HarnessCapabilities(Signals: false, Resume: false, Usage: false));
        shell.Interpret(new Signal("Stop", null)).ShouldBeNull();
        shell.BuildResume(Recording.Ended("generic", "cli-1"), Request(Lokal)).ShouldBeNull();
        shell.CreateStreamSignals().ShouldBeNull();
        shell.Feed.ShouldBeNull();
    }

    [Fact]
    public void Hook_commands_name_no_path_so_they_do_not_depend_on_where_the_hub_is_installed()
    {
        string[] commands =
        [
            ClaudeAdapter.Settings(), AgyAdapter.Settings(), .. CodexAdapter.Switches(),
        ];

        commands.ShouldAllBe(c => !c.Contains(".exe", StringComparison.OrdinalIgnoreCase) && !c.Contains('\\'));
        commands.ShouldContain(c => c.Contains("tirnanog signal --event ", StringComparison.Ordinal));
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
            .ShouldBe(new Profile("claude-abo", "Claude Code (Abo)", "claude", Billing.Subscription, true, null) { BuiltIn = true });
        var missing = AdapterCatalog.ProfileFor(codex, codex.Detect());
        missing.Startable.ShouldBeFalse();
        missing.Reason!.ShouldContain("Codex");
        AdapterCatalog.ProfileFor(shell, shell.Detect()).Id.ShouldBe("generic-shell");
    }

    [Theory]
    [InlineData("claude", "Claude Code (Abo)")]
    [InlineData("codex", "Codex (Abo)")]
    [InlineData("agy", "AGY (Abo)")]
    public void A_cli_that_belongs_to_a_provider_runs_over_the_subscription_there(string id, string name)
    {
        // Vertrag 0004, N44: „Abo" heißen nur die CLIs, die fest zu einem Anbieter gehören.
        var adapter = Adapter(new FakeHost(), id);

        AdapterCatalog.OwnLogin(adapter).ShouldBeFalse();
        var profile = AdapterCatalog.ProfileFor(adapter, adapter.Detect());
        profile.Billing.ShouldBe(Billing.Subscription);
        profile.Name.ShouldBe(name);
        profile.Id.ShouldBe(id + "-abo");
    }

    [Fact]
    public void OpenCode_belongs_to_no_provider_and_runs_over_its_own_login()
    {
        // Vertrag 0004, N44: an OpenCode bindet der Nutzer selbst Anbieter an, mit Abo oder mit Schlüssel.
        var opencode = Adapter(new FakeHost(), "opencode");

        AdapterCatalog.OwnLogin(opencode).ShouldBeTrue();
        var profile = AdapterCatalog.ProfileFor(opencode, opencode.Detect());
        profile.Billing.ShouldBe(Billing.Unknown);
        profile.Name.ShouldBe("OpenCode (eigene Anmeldung)");

        // Die Kennung bleibt, damit gespeicherte Sitzungen und Befehle weiter gelten.
        profile.Id.ShouldBe("opencode-abo");
    }

    [Fact]
    public void The_shell_runs_locally_and_over_no_login()
    {
        var shell = Adapter(new FakeHost(), "generic");

        AdapterCatalog.OwnLogin(shell).ShouldBeFalse();
        AdapterCatalog.ProfileFor(shell, shell.Detect()).Billing.ShouldBe(Billing.Local);
    }
}
