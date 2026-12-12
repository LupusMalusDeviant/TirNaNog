using TirNaNog.Adapters;
using TirNaNog.Core;
using TirNaNog.Tests.Support;

namespace TirNaNog.Tests;

/// <summary>
/// Tests für den Adapter aus einer Beschreibung gegen Vertrag 0008, Regeln 4 bis 7. Die CLI „beispiel" ist
/// erfunden; gestartet wird nichts, geprüft wird, was der Adapter an Startangaben liefert.
/// </summary>
public sealed class DescribedAdapterTests
{
    private const string Full = """
        {
          "schema": 1,
          "id": "beispiel",
          "name": "Beispiel-CLI",
          "program": "beispiel",
          "version": { "arguments": ["version", "--kurz"] },
          "launch": { "arguments": ["chat"] },
          "resume": { "arguments": ["chat", "--continue"] },
          "model": { "arguments": ["--model", "{model}"] },
          "source": {
            "api": "openai-chat",
            "arguments": ["--anbieter", "eigen", "--model", "{model}", "--adresse={endpoint}"],
            "environment": { "OPENAI_BASE_URL": "{base}", "BEISPIEL_ZUGANG": "{key}", "BEISPIEL_MODELL": "{model}@{endpoint}" }
          },
          "keyVariables": ["BEISPIEL_API_KEY"],
          "skills": ["~/.agents/skills"]
        }
        """;

    private const string Small = """{ "schema": 1, "id": "klein", "name": "Kleine CLI", "program": "klein" }""";

    private static readonly Profile Eigen = new("beispiel-eigen", "Beispiel", "beispiel", Billing.Unknown, true, null);

    private static readonly SourceInfo Ollama =
        new("ollama", new Uri("http://127.0.0.1:11434"), [SourceApis.Anthropic, SourceApis.OpenAiChat, SourceApis.OpenAiResponses]);

    private static HarnessDescription Description(string text) =>
        HarnessDescriptionRules.Parse(text).Description.ShouldNotBeNull();

    private static DescribedAdapter Adapter(IHost host, string text = Full) => new(Description(text), host);

    private static LaunchRequest Request(Profile? profile = null, SourceInfo? source = null, string? model = null) =>
        new(
            "01JE0000000000000000000000", "zufall", @"C:\projekt", profile ?? Eigen, @"C:\daten", 80, 24, @"C:\hub\tirnanog.exe",
            source, model);

    private static Session Ended(string? harnessSessionId = null) =>
        new(
            Id: "01JE0000000000000000000001",
            Title: "Titel",
            ProfileId: "beispiel-eigen",
            HarnessId: "beispiel",
            ProjectId: null,
            Cwd: @"C:\projekt",
            State: SessionState.Exited,
            StateSince: Then,
            StateDetail: null,
            StateSource: StateSource.Process,
            Attention: false,
            Pid: null,
            HarnessSessionId: harnessSessionId,
            CreatedAt: Then,
            LastActivityAt: Then,
            EndedAt: Then,
            ExitCode: 0,
            Billing: Billing.Unknown);

    private static readonly DateTimeOffset Then = new(2026, 12, 11, 10, 0, 0, TimeSpan.Zero);

    [Fact]
    public void The_catalog_builds_an_adapter_with_id_and_name_of_the_description()
    {
        var adapter = AdapterCatalog.Describe(Description(Full), new FakeHost());

        adapter.ShouldBeOfType<DescribedAdapter>().Description.Program.ShouldBe("beispiel");
        adapter.Id.ShouldBe("beispiel");
        adapter.Name.ShouldBe("Beispiel-CLI");
    }

    [Fact]
    public void A_program_that_is_not_on_the_path_is_not_installed_and_is_never_run()
    {
        var host = new FakeHost();

        Adapter(host).Detect().ShouldBe(new HarnessInfo(Installed: false, Version: null, Path: null, VersionChecked: false));
        host.Queries.ShouldBeEmpty();
    }

    [Fact]
    public void Detection_asks_with_the_version_arguments_of_the_description_and_nothing_else()
    {
        var host = new FakeHost().Install("beispiel", "Beispiel-CLI, Fassung 3.14.1 (abc)");

        var info = Adapter(host).Detect();

        info.ShouldBe(new HarnessInfo(Installed: true, "3.14.1", @"C:\fake\beispiel.exe", VersionChecked: true));
        host.Queries.ShouldBe([(@"C:\fake\beispiel.exe", "version --kurz")]);
    }

    [Fact]
    public void Without_version_arguments_detection_asks_for_the_version_the_usual_way()
    {
        var host = new FakeHost().Install("klein", "0.9");

        Adapter(host, Small).Detect().Version.ShouldBe("0.9");
        host.Queries.ShouldBe([(@"C:\fake\klein.exe", "--version")]);
    }

    [Fact]
    public void A_description_names_what_the_adapter_can_do()
    {
        var full = Adapter(new FakeHost());
        var small = Adapter(new FakeHost(), Small);

        full.Capabilities.ShouldBe(new HarnessCapabilities(Signals: false, Resume: true, Usage: false, Skills: true, Mcp: false));
        small.Capabilities.ShouldBe(new HarnessCapabilities(Signals: false, Resume: false, Usage: false, Skills: false, Mcp: false));
        full.SourceApi.ShouldBe(SourceApis.OpenAiChat);
        small.SourceApi.ShouldBeNull();
    }

    [Fact]
    public void A_described_cli_has_no_signals_no_usage_and_no_mcp()
    {
        var adapter = Adapter(new FakeHost());

        adapter.Usage.ShouldBeNull();
        adapter.Mcp.ShouldBeNull();
        adapter.Feed.ShouldBeNull();
        adapter.CreateStreamSignals().ShouldBeNull();
        adapter.BeforeSubmit.ShouldBeNull();
        adapter.Interpret(new Signal("Stop", null)).ShouldBeNull();
    }

    [Fact]
    public void The_state_comes_from_output_and_quiet_like_for_the_shell()
    {
        var heuristic = Adapter(new FakeHost()).Heuristic.ShouldNotBeNull();

        heuristic.Observe("x"u8, TimeSpan.Zero).ShouldBe(new StateChange(SessionState.Working));
        heuristic.Observe([], CliAdapter.QuietAfter).ShouldBe(new StateChange(SessionState.Idle));
        heuristic.Observe([], TimeSpan.FromMilliseconds(500)).ShouldBeNull();
    }

    [Fact]
    public void A_launch_starts_the_program_interactively_with_the_launch_arguments()
    {
        var spec = Adapter(new FakeHost()).BuildLaunch(Request());

        spec.Program.ShouldBe("beispiel");
        spec.Arguments.ShouldBe(["chat"]);
        spec.Environment["TIRNANOG_SESSION"].ShouldBe("01JE0000000000000000000000");
        spec.Environment["TIRNANOG_TOKEN"].ShouldBe("zufall");
        spec.Files.ShouldBeEmpty();
        spec.HarnessSessionId.ShouldBeNull();
        SubscriptionGuard.FindHeadlessSwitch(spec.Arguments).ShouldBeNull();
    }

    [Fact]
    public void The_arguments_of_the_profile_follow_those_of_the_description()
    {
        var profile = Eigen with { Arguments = ["--farbe", "aus"] };

        Adapter(new FakeHost()).BuildLaunch(Request(profile)).Arguments.ShouldBe(["chat", "--farbe", "aus"]);
    }

    [Fact]
    public void The_key_variables_of_the_guard_and_of_the_description_leave_every_session()
    {
        var host = new FakeHost();
        host.Variables["BEISPIEL_API_KEY"] = "gesetzt";
        host.Variables["OPENAI_API_KEY"] = "gesetzt";

        var spec = Adapter(host).BuildLaunch(Request());

        foreach (var name in (string[])["ANTHROPIC_API_KEY", "OPENAI_API_KEY", "GEMINI_API_KEY", "GOOGLE_API_KEY", "BEISPIEL_API_KEY"])
        {
            spec.Environment.ShouldContainKey(name);
            spec.Environment[name].ShouldBeNull();
        }

        spec.Notices.Count.ShouldBe(2);
        spec.Notices.ShouldContain(n => n.StartsWith("BEISPIEL_API_KEY aus der Umgebung", StringComparison.Ordinal));
        spec.Notices.ShouldContain(n => n.StartsWith("OPENAI_API_KEY aus der Umgebung", StringComparison.Ordinal));
    }

    [Fact]
    public void A_variable_the_description_fills_with_the_key_leaves_a_session_without_a_source()
    {
        var host = new FakeHost();
        host.Variables["BEISPIEL_ZUGANG"] = "gesetzt";

        var spec = Adapter(host).BuildLaunch(Request());

        spec.Environment.ShouldContainKey("BEISPIEL_ZUGANG");
        spec.Environment["BEISPIEL_ZUGANG"].ShouldBeNull();
        spec.Notices.ShouldHaveSingleItem().ShouldStartWith("BEISPIEL_ZUGANG aus der Umgebung");
    }

    [Fact]
    public void A_key_variable_in_the_profile_does_not_reach_the_session()
    {
        var profile = Eigen with { Environment = new Dictionary<string, string?> { ["beispiel_api_key"] = "aus dem Profil" } };

        var spec = Adapter(new FakeHost()).BuildLaunch(Request(profile));

        spec.Environment["BEISPIEL_API_KEY"].ShouldBeNull();
        spec.Notices.ShouldHaveSingleItem();
    }

    [Fact]
    public void The_model_switch_carries_the_model_of_the_profile()
    {
        var adapter = Adapter(new FakeHost());

        adapter.ModelArguments("qwen3-coder:30b").ShouldBe(["--model", "qwen3-coder:30b"]);
        adapter.BuildLaunch(Request(model: "qwen3-coder:30b")).Arguments.ShouldBe(["chat", "--model", "qwen3-coder:30b"]);
    }

    [Fact]
    public void A_description_without_a_model_switch_takes_no_model()
    {
        var adapter = Adapter(new FakeHost(), Small);

        adapter.ModelArguments("qwen3-coder:30b").ShouldBeNull();
        Should.Throw<InvalidOperationException>(() => adapter.BuildLaunch(Request(model: "qwen3-coder:30b")));
    }

    [Theory]
    [InlineData("-p")]
    [InlineData("--print")]
    [InlineData("exec")]
    [InlineData("run")]
    [InlineData("zwei worte")]
    public void A_model_name_that_would_read_as_a_switch_or_a_command_is_refused(string model)
    {
        var adapter = Adapter(new FakeHost());

        adapter.ModelArguments(model).ShouldBeNull();
        adapter.Bind(Ollama, model).ShouldBeNull();
    }

    [Fact]
    public void A_model_name_is_text_and_fills_no_second_placeholder()
    {
        Adapter(new FakeHost()).ModelArguments("{endpoint}").ShouldBe(["--model", "{endpoint}"]);
    }

    [Fact]
    public void Binding_fills_the_placeholders_with_source_and_model()
    {
        var binding = Adapter(new FakeHost()).Bind(Ollama, "qwen3-coder:30b").ShouldNotBeNull();

        binding.Arguments.ShouldBe(
            ["--anbieter", "eigen", "--model", "qwen3-coder:30b", "--adresse=http://127.0.0.1:11434"]);
        binding.Environment["OPENAI_BASE_URL"].ShouldBe("http://127.0.0.1:11434/v1");
        binding.Environment["BEISPIEL_MODELL"].ShouldBe("qwen3-coder:30b@http://127.0.0.1:11434");
        binding.Files.ShouldBeEmpty();
    }

    [Fact]
    public void A_source_without_a_key_gets_the_placeholder_word_and_never_a_real_key()
    {
        var host = new FakeHost();
        host.Variables["BEISPIEL_ZUGANG"] = "echter-wert";

        var spec = Adapter(host).BuildLaunch(Request(source: Ollama, model: "qwen3-coder:30b"));

        spec.Environment["BEISPIEL_ZUGANG"].ShouldBe(HarnessDescriptionRules.NoKey);
        spec.Environment.Values.ShouldNotContain("echter-wert");
    }

    [Fact]
    public void A_launch_with_a_source_carries_the_binding_and_not_the_model_switch()
    {
        var spec = Adapter(new FakeHost()).BuildLaunch(Request(source: Ollama, model: "qwen3-coder:30b"));

        spec.Arguments.ShouldBe(
            ["chat", "--anbieter", "eigen", "--model", "qwen3-coder:30b", "--adresse=http://127.0.0.1:11434"]);
        spec.Environment["OPENAI_BASE_URL"].ShouldBe("http://127.0.0.1:11434/v1");
        spec.Environment["OPENAI_API_KEY"].ShouldBeNull();
        spec.Environment["BEISPIEL_API_KEY"].ShouldBeNull();
    }

    [Theory]
    [InlineData("anthropic", "http://127.0.0.1:8081")]
    [InlineData("openai-chat", "http://127.0.0.1:8081/v1")]
    [InlineData("openai-responses", "http://127.0.0.1:8081/v1")]
    public void The_base_of_a_source_on_this_machine_follows_its_api(string api, string expected)
    {
        var text = $$"""
            { "schema": 1, "id": "klein", "name": "Kleine CLI", "program": "klein",
              "source": { "api": "{{api}}", "environment": { "ADRESSE": "{base}" } } }
            """;
        var source = new SourceInfo("llama-server", new Uri("http://127.0.0.1:8081/"), [api]);

        Adapter(new FakeHost(), text).Bind(source, "modell").ShouldNotBeNull().Environment["ADRESSE"].ShouldBe(expected);
    }

    [Fact]
    public void A_source_that_speaks_another_api_cannot_be_bound()
    {
        var anthropicOnly = new SourceInfo("strata", new Uri("http://127.0.0.1:8090"), [SourceApis.Anthropic]);
        var adapter = Adapter(new FakeHost());

        adapter.Bind(anthropicOnly, "modell").ShouldBeNull();
        Should.Throw<InvalidOperationException>(() => adapter.BuildLaunch(Request(source: anthropicOnly, model: "modell")));
    }

    [Fact]
    public void A_description_without_a_source_cannot_be_bound()
    {
        Adapter(new FakeHost(), Small).Bind(Ollama, "modell").ShouldBeNull();
    }

    [Fact]
    public void Resume_takes_the_resume_arguments_in_place_of_the_launch_arguments()
    {
        var adapter = Adapter(new FakeHost());
        var profile = Eigen with { Arguments = ["--farbe", "aus"] };

        var spec = adapter.BuildResume(Ended(), Request(profile, model: "qwen3-coder:30b")).ShouldNotBeNull();

        spec.Program.ShouldBe("beispiel");
        spec.Arguments.ShouldBe(["chat", "--continue", "--farbe", "aus", "--model", "qwen3-coder:30b"]);
        spec.Environment["TIRNANOG_SESSION"].ShouldBe("01JE0000000000000000000000");
        spec.Environment["BEISPIEL_API_KEY"].ShouldBeNull();
        spec.HarnessSessionId.ShouldBeNull();
    }

    [Fact]
    public void Resume_needs_no_session_id_of_the_cli_and_uses_none()
    {
        var adapter = Adapter(new FakeHost());

        var without = adapter.BuildResume(Ended(), Request()).ShouldNotBeNull();
        var with = adapter.BuildResume(Ended("irgendeine-kennung"), Request()).ShouldNotBeNull();

        with.Arguments.ShouldBe(without.Arguments);
        with.Arguments.ShouldNotContain("irgendeine-kennung");
    }

    [Fact]
    public void Resume_with_a_source_carries_the_binding()
    {
        var spec = Adapter(new FakeHost()).BuildResume(Ended(), Request(source: Ollama, model: "modell")).ShouldNotBeNull();

        spec.Arguments.ShouldBe(["chat", "--continue", "--anbieter", "eigen", "--model", "modell", "--adresse=http://127.0.0.1:11434"]);
        spec.Environment["OPENAI_BASE_URL"].ShouldBe("http://127.0.0.1:11434/v1");
    }

    [Fact]
    public void A_description_without_resume_cannot_resume()
    {
        Adapter(new FakeHost(), Small).BuildResume(Ended(), Request()).ShouldBeNull();
    }

    [Theory]
    [InlineData("~/.agents/skills", SkillReads.Target)]
    [InlineData("~\\\\.agents\\\\skills\\\\", SkillReads.Target)]
    [InlineData("~/.beispiel/skills", SkillReads.None)]
    [InlineData("C:\\\\Skills", SkillReads.None)]
    public void A_cli_is_a_target_of_the_sync_when_it_reads_the_standard_folder(string folder, SkillReads expected)
    {
        var text = $$"""{ "schema": 1, "id": "klein", "name": "Kleine CLI", "program": "klein", "skills": ["{{folder}}"] }""";

        var adapter = Adapter(new FakeHost(), text);

        adapter.Skills.ShouldBe(expected);
        adapter.Capabilities.Skills.ShouldBe(expected != SkillReads.None);
    }

    [Fact]
    public void A_description_put_together_by_hand_is_checked_again_before_anything_could_start()
    {
        var good = Description(Small);
        var host = new FakeHost();

        Should.Throw<ArgumentException>(() => new DescribedAdapter(good with { Id = "claude" }, host));
        Should.Throw<ArgumentException>(() => new DescribedAdapter(good with { Program = "klein --print" }, host));
        Should.Throw<ArgumentException>(() => new DescribedAdapter(good with { LaunchArguments = ["-p", "tu etwas"] }, host));
        Should.Throw<ArgumentException>(() => new DescribedAdapter(good with { ResumeArguments = ["exec"] }, host));
        Should.Throw<ArgumentException>(() => new DescribedAdapter(good with { VersionArguments = [] }, host));
        Should.Throw<ArgumentException>(() => new DescribedAdapter(good with { VersionArguments = ["--yolo"] }, host));
        Should.Throw<ArgumentException>(() => new DescribedAdapter(good with { VersionArguments = ["install", "-g", "paket"] }, host));
        Should.Throw<ArgumentException>(() => new DescribedAdapter(good with { LaunchArguments = ["--api-key", "wert"] }, host));
        Should.Throw<ArgumentException>(() => new DescribedAdapter(good with { UpdateArguments = ["run"] }, host));
        host.Queries.ShouldBeEmpty();
    }

    [Fact]
    public void The_guard_removes_additional_key_variables_once_each()
    {
        var environment = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);

        var removed = SubscriptionGuard.Scrub(
            environment, name => name.StartsWith("BEISPIEL", StringComparison.Ordinal) ? "gesetzt" : null,
            ["BEISPIEL_API_KEY", "beispiel_api_key", "OPENAI_API_KEY"]);

        removed.ShouldBe(["BEISPIEL_API_KEY"]);
        environment.Count.ShouldBe(SubscriptionGuard.KeyVariables.Count + 1);
        environment.Values.ShouldAllBe(value => value == null);
    }
}
