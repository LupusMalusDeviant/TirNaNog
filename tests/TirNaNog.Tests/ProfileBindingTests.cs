using System.Text.Json;
using TirNaNog.Adapters;
using TirNaNog.Core;
using TirNaNog.Tests.Support;

namespace TirNaNog.Tests;

/// <summary>
/// Tests für die Bindung einer CLI an eine Modell-Quelle (Vertrag 0004, Tabelle zur Bindung und Befund B1 bis
/// B7). Geprüft ist, was der Adapter der CLI mitgibt; ob die CLI damit an einer laufenden Quelle arbeitet,
/// zeigt erst die Abnahme (Planschritt 20).
/// </summary>
public sealed class ProfileBindingTests
{
    private static readonly string[] All = [SourceApis.Anthropic, SourceApis.OpenAiChat, SourceApis.OpenAiResponses];

    private static readonly SourceInfo Ollama = new("ollama", new Uri("http://127.0.0.1:11434"), All);

    private static readonly SourceInfo OllamaElsewhere = new("ollama", new Uri("http://127.0.0.1:11500"), All);

    private static readonly SourceInfo LlamaServer = new("llama-server", new Uri("http://localhost:18080"), All);

    private static readonly SourceInfo Strata =
        new("strata", new Uri("http://127.0.0.1:18787"), [SourceApis.Anthropic, SourceApis.OpenAiChat]);

    private static readonly Dictionary<string, string> SessionIds = new()
    {
        ["claude"] = "3f6c2a9e-5b1d-4c7a-9e2f-0a1b2c3d4e5f",
        ["codex"] = "0199a1b2-c3d4-7e5f-8a6b-7c8d9e0f1a2b",
        ["opencode"] = "ses_19ae0c4d8000ABCDEFGHJKMNPQ",
        ["agy"] = "b7e1c2d3-4f5a-4b6c-8d7e-9f0a1b2c3d4e",
    };

    private static IHarnessAdapter Adapter(string id, FakeHost? host = null) =>
        AdapterCatalog.Create(host ?? new FakeHost()).Single(a => a.Id == id);

    private static Profile Own(string harnessId, Billing billing = Billing.Local) =>
        new("eigenes", "Eigenes", harnessId, billing, true, null);

    private static LaunchRequest Request(Profile profile, SourceInfo? source = null, string? model = null) => new(
        "01JE0000000000ABCDEFGHJKMN", "zufall", @"C:\projekt", profile, @"C:\daten", 80, 24, @"C:\hub\tirnanog.exe",
        source, model);

    /// <summary>Steht diese Folge von Argumenten zusammenhängend in der Liste?</summary>
    private static bool Holds(IReadOnlyList<string> arguments, params string[] run) =>
        Enumerable.Range(0, Math.Max(0, arguments.Count - run.Length + 1))
            .Any(start => arguments.Skip(start).Take(run.Length).SequenceEqual(run));

    [Fact]
    public void Each_cli_speaks_one_language_to_a_source_and_agy_and_the_shell_none()
    {
        Adapter("claude").SourceApi.ShouldBe(SourceApis.Anthropic);
        Adapter("codex").SourceApi.ShouldBe(SourceApis.OpenAiResponses);
        Adapter("opencode").SourceApi.ShouldBe(SourceApis.OpenAiChat);
        Adapter("agy").SourceApi.ShouldBeNull();
        Adapter("generic").SourceApi.ShouldBeNull();
    }

    [Fact]
    public void Agy_and_the_shell_bind_to_no_source()
    {
        foreach (var source in new[] { Ollama, LlamaServer, Strata })
        {
            Adapter("agy").Bind(source, "qwen3-coder:30b").ShouldBeNull();
            Adapter("generic").Bind(source, "qwen3-coder:30b").ShouldBeNull();
        }
    }

    [Fact]
    public void Codex_cannot_use_strata_because_it_lacks_the_responses_api()
    {
        Adapter("codex").Bind(Strata, "qwen").ShouldBeNull();
        Adapter("claude").Bind(Strata, "qwen").ShouldNotBeNull();
        Adapter("opencode").Bind(Strata, "qwen").ShouldNotBeNull();
    }

    [Fact]
    public void Claude_code_gets_address_placeholder_login_and_the_model_for_every_role()
    {
        var binding = Adapter("claude").Bind(LlamaServer, "qwen3-coder:30b").ShouldNotBeNull();

        binding.Arguments.ShouldBe(["--model", "qwen3-coder:30b"]);
        binding.Files.ShouldBeEmpty();

        // Ohne /v1 und ohne Schrägstrich am Ende: Claude Code hängt den Pfad selbst an.
        binding.Environment["ANTHROPIC_BASE_URL"].ShouldBe("http://localhost:18080");

        // Der Platzhalter verhindert, dass die Anmeldung des Abos an die Quelle geht (B2).
        binding.Environment["ANTHROPIC_AUTH_TOKEN"].ShouldBe(ClaudeAdapter.SourceLogin);
        foreach (var name in ClaudeAdapter.ModelVariables)
        {
            binding.Environment[name].ShouldBe("qwen3-coder:30b");
        }

        ClaudeAdapter.ModelVariables.ShouldBe(
        [
            "ANTHROPIC_DEFAULT_OPUS_MODEL", "ANTHROPIC_DEFAULT_SONNET_MODEL", "ANTHROPIC_DEFAULT_HAIKU_MODEL",
            "ANTHROPIC_DEFAULT_FABLE_MODEL", "CLAUDE_CODE_SUBAGENT_MODEL", "CLAUDE_CODE_AUTO_MODE_MODEL",
        ]);
        binding.Environment.Count.ShouldBe(2 + ClaudeAdapter.ModelVariables.Count);
    }

    [Fact]
    public void Codex_uses_its_own_switch_for_an_ollama_at_the_default_address()
    {
        var binding = Adapter("codex").Bind(Ollama, "qwen3-coder:30b").ShouldNotBeNull();

        binding.Arguments.ShouldBe(["--oss", "--local-provider", "ollama", "-m", "qwen3-coder:30b"]);
        binding.Environment.ShouldBeEmpty();
        binding.Files.ShouldBeEmpty();
    }

    [Fact]
    public void Codex_gets_a_provider_of_its_own_for_every_other_source_always_with_the_address()
    {
        foreach (var source in new[] { LlamaServer, OllamaElsewhere })
        {
            var binding = Adapter("codex").Bind(source, "qwen").ShouldNotBeNull();

            binding.Arguments.ShouldBe(
            [
                "-c", "model_providers.tirnanog.name='Tir na nOg'",
                "-c", $"model_providers.tirnanog.base_url='{source.Address}/v1'",
                "-c", "model_providers.tirnanog.wire_api='responses'",
                "-c", "model_provider='tirnanog'",
                "-m", "qwen",
            ]);
            binding.Arguments.ShouldNotContain("--oss");
            binding.Environment.ShouldBeEmpty();
        }
    }

    [Fact]
    public void Opencode_runs_standalone_with_a_configuration_that_allows_only_the_source()
    {
        var binding = Adapter("opencode").Bind(Strata, "qwen3-coder:30b").ShouldNotBeNull();

        binding.Arguments.ShouldBe(["--standalone"]);
        binding.Files.ShouldBeEmpty();
        binding.Environment.Keys.ShouldBe([OpenCodeAdapter.ConfigVariable]);
        using var config = JsonDocument.Parse(binding.Environment[OpenCodeAdapter.ConfigVariable]!);
        var root = config.RootElement;
        root.GetProperty("enabled_providers").EnumerateArray().Select(p => p.GetString()).ShouldBe(["tirnanog"]);
        root.GetProperty("model").GetString().ShouldBe("tirnanog/qwen3-coder:30b");
        root.GetProperty("small_model").GetString().ShouldBe("tirnanog/qwen3-coder:30b");
        var provider = root.GetProperty("provider").GetProperty("tirnanog");
        provider.GetProperty("npm").GetString().ShouldBe("@ai-sdk/openai-compatible");
        provider.GetProperty("options").GetProperty("baseURL").GetString().ShouldBe("http://127.0.0.1:18787/v1");
        provider.GetProperty("models").EnumerateObject().Select(m => m.Name).ShouldBe(["qwen3-coder:30b"]);
        root.GetProperty("provider").EnumerateObject().Count().ShouldBe(1);
    }

    [Fact]
    public void A_model_name_with_quotes_stays_data_in_the_opencode_configuration()
    {
        const string Model = "seltsam\"},\"provider\":{\"openai\":{}";

        var binding = Adapter("opencode").Bind(Ollama, Model).ShouldNotBeNull();

        using var config = JsonDocument.Parse(binding.Environment[OpenCodeAdapter.ConfigVariable]!);
        config.RootElement.GetProperty("provider").EnumerateObject().Select(p => p.Name).ShouldBe(["tirnanog"]);
        config.RootElement.GetProperty("model").GetString().ShouldBe("tirnanog/" + Model);
    }

    [Fact]
    public void Without_a_source_a_model_goes_through_the_clis_own_switch()
    {
        Adapter("claude").ModelArguments("opus").ShouldBe(["--model", "opus"]);
        Adapter("codex").ModelArguments("gpt-x").ShouldBe(["-m", "gpt-x"]);
        Adapter("agy").ModelArguments("gemini-x").ShouldBe(["--model", "gemini-x"]);

        // OpenCode 2.2.5 hat keinen Schalter für das Modell, die Shell kein Modell.
        Adapter("opencode").ModelArguments("x").ShouldBeNull();
        Adapter("generic").ModelArguments("x").ShouldBeNull();
    }

    [Theory]
    [InlineData("claude")]
    [InlineData("codex")]
    [InlineData("opencode")]
    public void Start_and_resume_both_carry_the_binding_and_the_arguments_of_the_profile(string id)
    {
        var adapter = Adapter(id);
        var profile = Own(id) with { SourceId = "quelle", Model = "qwen", Arguments = ["--verbose", "--add-dir", @"X:\zwei"] };
        var request = Request(profile, LlamaServer, "qwen");
        var binding = adapter.Bind(LlamaServer, "qwen").ShouldNotBeNull();

        var launch = adapter.BuildLaunch(request);
        var resume = adapter.BuildResume(Recording.Ended(id, SessionIds[id]), request).ShouldNotBeNull();

        foreach (var spec in new[] { launch, resume })
        {
            Holds(spec.Arguments, "--verbose", "--add-dir", @"X:\zwei").ShouldBeTrue();
            Holds(spec.Arguments, [.. binding.Arguments]).ShouldBeTrue();
            foreach (var (name, value) in binding.Environment)
            {
                spec.Environment[name].ShouldBe(value);
            }

            SubscriptionGuard.FindHeadlessSwitch(spec.Arguments).ShouldBeNull();
            spec.Environment["TIRNANOG_SESSION"].ShouldBe(request.SessionId);
        }
    }

    [Fact]
    public void Codex_keeps_the_resume_command_in_front_of_everything_else()
    {
        var profile = Own("codex") with { Arguments = ["--search"], Model = "qwen", SourceId = "quelle" };

        var resume = Adapter("codex").BuildResume(Recording.Ended("codex", SessionIds["codex"]), Request(profile, Ollama, "qwen"))
            .ShouldNotBeNull();

        resume.Arguments.Take(2).ShouldBe(["resume", SessionIds["codex"]]);
        resume.Arguments.ShouldContain("--search");
        Holds(resume.Arguments, "--oss", "--local-provider", "ollama", "-m", "qwen").ShouldBeTrue();
    }

    [Fact]
    public void Opencode_keeps_session_and_folder_at_the_end()
    {
        var profile = Own("opencode") with { Model = "qwen", SourceId = "quelle" };

        var launch = Adapter("opencode").BuildLaunch(Request(profile, Ollama, "qwen"));

        launch.Arguments[^1].ShouldBe(@"C:\projekt");
        launch.Arguments[^3].ShouldBe("--session");
        launch.Arguments.ShouldContain("--standalone");
    }

    [Theory]
    [InlineData("claude", "--model")]
    [InlineData("codex", "-m")]
    [InlineData("agy", "--model")]
    public void A_subscription_profile_with_a_model_names_it_and_binds_nothing(string id, string modelSwitch)
    {
        var profile = Own(id, Billing.Subscription) with { Model = "anderes-modell" };

        var spec = Adapter(id).BuildLaunch(Request(profile, source: null, model: "anderes-modell"));

        Holds(spec.Arguments, modelSwitch, "anderes-modell").ShouldBeTrue();
        spec.Environment.Keys.ShouldNotContain("ANTHROPIC_BASE_URL");

        // Als Schlüsselvariable des Abo-Schutzes steht sie auf „entfernen“, nie mit einem Wert.
        spec.Environment.ShouldContainKeyAndValue("ANTHROPIC_AUTH_TOKEN", null);
        spec.Environment.Keys.ShouldNotContain(OpenCodeAdapter.ConfigVariable);
        spec.Arguments.ShouldNotContain("--oss");
        spec.Arguments.ShouldNotContain("--standalone");
    }

    [Fact]
    public void Without_a_model_in_the_profile_no_adapter_names_one()
    {
        // Regel 24: ein Modell kommt nur aus dem Profil.
        foreach (var adapter in AdapterCatalog.Create(new FakeHost()))
        {
            var spec = adapter.BuildLaunch(Request(Own(adapter.Id, Billing.Subscription)));

            spec.Arguments.ShouldNotContain("--model");
            spec.Arguments.ShouldNotContain("-m");
            spec.Environment.Keys.ShouldAllBe(name => !name.Contains("MODEL", StringComparison.OrdinalIgnoreCase));
        }
    }

    [Fact]
    public void The_environment_is_built_in_a_fixed_order_profile_then_keys_then_binding_then_hub()
    {
        var host = new FakeHost();
        host.Variables["ANTHROPIC_API_KEY"] = "gesetzt";
        host.Variables[ClaudeAdapter.LoginVariable] = "geerbt";
        var profile = Own("claude") with
        {
            SourceId = "quelle",
            Model = "qwen",
            Environment = new Dictionary<string, string?>
            {
                ["HTTP_PROXY"] = null,
                ["MAX_THINKING_TOKENS"] = "0",

                // Käme so nie durch die Prüfung des Dienstes; der Adapter darf sich darauf nicht verlassen.
                ["ANTHROPIC_BASE_URL"] = "https://woanders.example",
                ["TIRNANOG_TOKEN"] = "gefälscht",
                ["OPENAI_API_KEY"] = "auch-gefälscht",
            },
        };

        var spec = Adapter("claude", host).BuildLaunch(Request(profile, Ollama, "qwen"));

        spec.Environment.ShouldContainKeyAndValue("HTTP_PROXY", null);
        spec.Environment["MAX_THINKING_TOKENS"].ShouldBe("0");
        spec.Environment["ANTHROPIC_BASE_URL"].ShouldBe("http://127.0.0.1:11434");
        spec.Environment["TIRNANOG_TOKEN"].ShouldBe("zufall");
        foreach (var name in SubscriptionGuard.KeyVariables.Where(n => n != ClaudeAdapter.LoginVariable))
        {
            spec.Environment.ShouldContainKeyAndValue(name, null);
        }

        // Die geerbte Anmeldung fällt weg; danach setzt die Bindung den Wert für diese Quelle.
        spec.Environment[ClaudeAdapter.LoginVariable].ShouldBe(ClaudeAdapter.SourceLogin);

        spec.Notices.Count.ShouldBe(3);
        spec.Notices.ShouldContain(n => n.Contains(ClaudeAdapter.LoginVariable, StringComparison.Ordinal));
        spec.Notices.ShouldAllBe(n => !n.Contains("gefälscht", StringComparison.Ordinal)
            && !n.Contains("gesetzt", StringComparison.Ordinal)
            && !n.Contains("geerbt", StringComparison.Ordinal));
    }

    [Fact]
    public void Claude_code_keeps_its_hook_settings_next_to_the_binding()
    {
        var profile = Own("claude") with { SourceId = "quelle", Model = "qwen" };

        var spec = Adapter("claude").BuildLaunch(Request(profile, Ollama, "qwen"));

        spec.Files.ShouldHaveSingleItem().RelativePath.ShouldBe(ClaudeAdapter.SettingsFile);
        spec.Arguments.ShouldContain("--settings");
        spec.Arguments.ShouldContain("--session-id");
    }

    [Theory]
    [InlineData("agy")]
    [InlineData("generic")]
    public void An_adapter_that_cannot_bind_refuses_to_build_a_start_for_a_source(string id)
    {
        var profile = Own(id) with { SourceId = "quelle", Model = "qwen" };

        // Lieber kein Start als einer, der still etwas anderes anspricht als angezeigt.
        Should.Throw<InvalidOperationException>(() => Adapter(id).BuildLaunch(Request(profile, Ollama, "qwen")));
    }

    [Fact]
    public void A_source_without_a_model_or_a_model_without_a_switch_is_refused_too()
    {
        Should.Throw<InvalidOperationException>(
            () => Adapter("claude").BuildLaunch(Request(Own("claude"), Ollama, model: null)));
        Should.Throw<InvalidOperationException>(
            () => Adapter("opencode").BuildLaunch(Request(Own("opencode"), source: null, model: "x")));
        Should.Throw<InvalidOperationException>(
            () => Adapter("codex").BuildLaunch(Request(Own("codex"), Strata, "qwen")));
    }
}
