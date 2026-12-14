using TirNaNog.Core;

namespace TirNaNog.Tests;

/// <summary>
/// Tests für die Regeln der Profile ohne Ein- und Ausgabe (Vertrag 0004, Regeln 19 und 22 bis 24): was in
/// Argumenten und Umgebung eines Profils nicht stehen darf, und worüber ein Profil läuft.
/// </summary>
public sealed class ProfileRulesTests
{
    [Theory]
    [InlineData]
    [InlineData("--verbose")]
    [InlineData("--add-dir", @"X:\anderes")]
    [InlineData("--log-level", "WARN")]
    [InlineData("--permission-mode", "plan")]
    [InlineData("--permission-mode=acceptEdits")]
    [InlineData("-a", "on-request")]
    [InlineData("-s", "workspace-write", "--search")]
    [InlineData("-NoProfile", "-ExecutionPolicy", "RemoteSigned")]
    [InlineData("--effort", "high", "--sandbox")]
    public void Arguments_that_keep_the_session_interactive_are_fine(params string[] arguments)
    {
        ProfileRules.ArgumentProblem(arguments).ShouldBeNull();
    }

    [Theory]
    [InlineData("ohne Terminal", "-p")]
    [InlineData("ohne Terminal", "--verbose", "--print")]
    [InlineData("ohne Terminal", "--prompt=mach das")]
    [InlineData("ohne Terminal", "exec")]
    [InlineData("ohne Terminal", "--verbose", "run")]
    [InlineData("ohne Terminal", "--log-level", "serve")]
    [InlineData("Anfangstext", "-i", "mach das")]
    [InlineData("Anfangstext", "--prompt-interactive", "mach das")]
    [InlineData("Anfangstext", "mach das")]
    [InlineData("Anfangstext", "--add-dir", @"X:\a", "und noch etwas")]
    [InlineData("Anfangstext", "--log-level=WARN", "hallo")]
    [InlineData("Zustimmung", "--dangerously-skip-permissions")]
    [InlineData("Zustimmung", "--allow-dangerously-skip-permissions")]
    [InlineData("Zustimmung", "--dangerously-bypass-approvals-and-sandbox")]
    [InlineData("Zustimmung", "--dangerously-bypass-hook-trust")]
    [InlineData("Zustimmung", "--dangerously-etwas-neues")]
    [InlineData("Zustimmung", "--yolo")]
    [InlineData("Zustimmung", "--auto")]
    [InlineData("Zustimmung", "--permission-mode", "bypassPermissions")]
    [InlineData("Zustimmung", "--permission-mode=bypassPermissions")]
    [InlineData("Zustimmung", "--ask-for-approval", "never")]
    [InlineData("Zustimmung", "--search", "-a", "never")]
    [InlineData("Konfiguration", "-c", "approval_policy=\"never\"")]
    [InlineData("Konfiguration", "--search", "-c", "sandbox_mode='danger-full-access'")]
    [InlineData("Konfiguration", "--config", "model_provider='anderer'")]
    [InlineData("Konfiguration", "--config=approval_policy=\"never\"")]
    [InlineData("Konfiguration", "--settings", @"X:\eigene.json")]
    [InlineData("Konfiguration", "--settings={\"permissions\":{\"defaultMode\":\"bypassPermissions\"}}")]
    [InlineData("Modell", "--model", "opus")]
    [InlineData("Modell", "-m", "gpt")]
    [InlineData("Modell", "--model=opus")]
    [InlineData("leer", "--verbose", " ")]
    [InlineData("Zugangsdaten", "--api-key", "wert-im-klartext")]
    [InlineData("Zugangsdaten", "--api-key=wert-im-klartext")]
    [InlineData("Zugangsdaten", "--verbose", "--auth-token", "wert-im-klartext")]
    [InlineData("Zugangsdaten", "--password=wert-im-klartext")]
    [InlineData("Zugangsdaten", "--client_secret", "wert-im-klartext")]
    [InlineData("Zugangsdaten", "--password wert-im-klartext")]
    [InlineData("Zugangsdaten", "--api-key wert-im-klartext")]
    public void Arguments_that_start_headless_skip_consent_or_name_a_model_are_refused(string hint, params string[] arguments)
    {
        var problem = ProfileRules.ArgumentProblem(arguments).ShouldNotBeNull();

        problem.ShouldContain(hint, Case.Insensitive);

        // Was hinter einem Schalter für Zugangsdaten steht, wiederholt die Meldung nicht.
        problem.ShouldNotContain("wert-im-klartext");
    }

    [Theory]
    [InlineData("ohne Terminal", "--print", "--print wert-im-klartext")]
    [InlineData("ohne Terminal", "--prompt", "--prompt wert-im-klartext")]
    [InlineData("Anfangstext", "--prompt-interactive", "--prompt-interactive wert-im-klartext")]
    [InlineData("Zustimmung", "--dangerously-etwas-neues", "--dangerously-etwas-neues wert-im-klartext")]
    [InlineData("Zustimmung", "--dangerously-etwas-neues", "--dangerously-etwas-neues wert=wert-im-klartext")]
    [InlineData("Zustimmung", "--yolo", "--yolo\u00a0wert-im-klartext")]
    [InlineData("Konfiguration", "--settings", "--settings wert-im-klartext")]
    [InlineData("Konfiguration", "-c", "-c wert-im-klartext")]
    [InlineData("Modell", "--model", "--model wert-im-klartext")]
    public void A_switch_with_a_value_in_the_same_line_is_refused_like_the_switch_and_the_value_is_not_repeated(
        string hint, string name, string argument)
    {
        // Eine Zeile der Oberfläche ist ein Argument: „--schalter wert“ kommt als eines an (Vertrag 0004, N46).
        var problem = ProfileRules.ArgumentProblem(["--verbose", argument]).ShouldNotBeNull();

        problem.ShouldContain(hint, Case.Insensitive);
        problem.ShouldContain(name);
        problem.ShouldNotContain("wert-im-klartext");
    }

    [Fact]
    public void A_value_that_skips_consent_is_found_behind_its_switch_in_the_same_line_too()
    {
        ProfileRules.ArgumentProblem(["--permission-mode bypassPermissions"]).ShouldNotBeNull().ShouldContain("Zustimmung");
        ProfileRules.ArgumentProblem(["--ask-for-approval   never"]).ShouldNotBeNull().ShouldContain("Zustimmung");

        ProfileRules.ArgumentProblem(["--permission-mode plan"]).ShouldBeNull();
        ProfileRules.ArgumentProblem([@"--add-dir X:\zwei"]).ShouldBeNull();
    }

    [Fact]
    public void A_switch_is_split_at_the_equals_sign_or_the_first_blank()
    {
        ProfileRules.Split("--schalter", "danach").ShouldBe(("--schalter", "danach"));
        ProfileRules.Split("--schalter", null).ShouldBe(("--schalter", null));
        ProfileRules.Split("--schalter=a b", "danach").ShouldBe(("--schalter", "a b"));
        ProfileRules.Split("--schalter= a", "danach").ShouldBe(("--schalter", " a"));
        ProfileRules.Split("--schalter   a=b ", "danach").ShouldBe(("--schalter", "a=b"));
    }

    [Fact]
    public void Arguments_without_a_credential_switch_come_back_as_they_are()
    {
        IReadOnlyList<string> arguments = ["--verbose", "--max-tokens", "4000", "--add-dir", @"X:\zwei", "--key-bindings=vim"];

        ProfileRules.Redact(arguments).ShouldBeSameAs(arguments);
        ProfileRules.Redact([]).ShouldBeEmpty();
    }

    [Fact]
    public void The_value_behind_a_credential_switch_is_blacked_out_and_nothing_else()
    {
        const string X = ProfileRules.Redacted;

        ProfileRules.Redact(["--api-key", "wert-im-klartext"]).ShouldBe(["--api-key", X]);
        ProfileRules.Redact(["--api-key=wert-im-klartext"]).ShouldBe(["--api-key=" + X]);
        ProfileRules.Redact(["--api-key wert-im-klartext"]).ShouldBe(["--api-key " + X]);
        ProfileRules.Redact(["--api-key   wert im klartext"]).ShouldBe(["--api-key " + X]);
        ProfileRules.Redact(["--api-key="]).ShouldBe(["--api-key=" + X]);
        ProfileRules.Redact(["--verbose", "--hf_token", "wert-im-klartext", "--add-dir", @"X:\zwei"])
            .ShouldBe(["--verbose", "--hf_token", X, "--add-dir", @"X:\zwei"]);
        ProfileRules.Redact(["--password=a", "--client-secret", "b", "--auth-token c"])
            .ShouldBe(["--password=" + X, "--client-secret", X, "--auth-token " + X]);

        // Ein Wert kann mit einem Strich beginnen; hinter dem Schalter am Ende steht keiner.
        ProfileRules.Redact(["--api-key", "-wert-im-klartext"]).ShouldBe(["--api-key", X]);
        ProfileRules.Redact(["--verbose", "--api-key"]).ShouldBe(["--verbose", "--api-key"]);
    }

    [Fact]
    public void Two_credential_switches_in_a_row_leave_no_value_standing()
    {
        const string X = ProfileRules.Redacted;

        // Der zweite Schalter steht an der Stelle des Wertes des ersten – und hat trotzdem seinen eigenen.
        ProfileRules.Redact(["--api-key", "--token", "wert-im-klartext"]).ShouldBe(["--api-key", X, X]);
        ProfileRules.Redact(["--api-key", "--token", "wert-im-klartext", "--verbose"])
            .ShouldBe(["--api-key", X, X, "--verbose"]);
        ProfileRules.Redact(["--api-key", "--token=wert-im-klartext", "danach"]).ShouldBe(["--api-key", X, "danach"]);
    }

    [Fact]
    public void An_environment_without_a_credential_variable_comes_back_as_it_is()
    {
        IReadOnlyDictionary<string, string?> environment = new Dictionary<string, string?>
        {
            ["EDITOR"] = "code",
            ["ANTHROPIC_BASE_URL"] = "http://127.0.0.1:9",
            ["OPENAI_API_KEY"] = null,
        };

        ProfileRules.RedactEnvironment(environment).ShouldBeSameAs(environment);
        ProfileRules.RedactEnvironment(ProfileRules.NoEnvironment).ShouldBeSameAs(ProfileRules.NoEnvironment);
    }

    [Fact]
    public void The_value_of_a_credential_variable_is_blacked_out_and_nothing_else()
    {
        var shown = ProfileRules.RedactEnvironment(new Dictionary<string, string?>
        {
            ["EDITOR"] = "code",
            ["MAMMUT_API_KEY"] = "wert-im-klartext",
            ["hf_token"] = "wert-im-klartext",
            ["OPENAI_API_KEY"] = null,
            ["DIENST_PASSWORD"] = string.Empty,
        });

        shown.OrderBy(v => v.Key, StringComparer.Ordinal).Select(v => (v.Key, v.Value)).ShouldBe(
        [
            ("DIENST_PASSWORD", ProfileRules.Redacted),
            ("EDITOR", "code"),
            ("MAMMUT_API_KEY", ProfileRules.Redacted),
            ("OPENAI_API_KEY", null),
            ("hf_token", ProfileRules.Redacted),
        ]);

        // Namen von Variablen unterscheiden unter Windows keine Großschreibung; so bleibt die Umgebung.
        shown["Mammut_Api_Key"].ShouldBe(ProfileRules.Redacted);
    }

    [Fact]
    public void A_switch_that_only_sounds_like_credentials_is_fine()
    {
        ProfileRules.ArgumentProblem(["--max-tokens", "4000", "--key-bindings", "vim"]).ShouldBeNull();
    }

    [Fact]
    public void Every_headless_switch_and_command_of_the_subscription_guard_is_refused_in_a_profile()
    {
        foreach (var headless in SubscriptionGuard.HeadlessSwitches)
        {
            ProfileRules.ArgumentProblem(["--verbose", headless]).ShouldNotBeNull(headless);
            ProfileRules.ArgumentProblem([headless + "=x"]).ShouldNotBeNull(headless);
        }

        foreach (var command in SubscriptionGuard.HeadlessCommands)
        {
            // Auch hinter einem Schalter: ob der einen Wert nimmt, weiß der Hub nicht.
            ProfileRules.ArgumentProblem([command]).ShouldNotBeNull(command);
            ProfileRules.ArgumentProblem(["--verbose", command]).ShouldNotBeNull(command);
        }
    }

    [Fact]
    public void Too_many_or_too_long_arguments_are_refused()
    {
        ProfileRules.ArgumentProblem([.. Enumerable.Repeat("--x", ProfileRules.MaxArguments)]).ShouldBeNull();
        ProfileRules.ArgumentProblem([.. Enumerable.Repeat("--x", ProfileRules.MaxArguments + 1)]).ShouldNotBeNull();
        ProfileRules.ArgumentProblem(["--x=" + new string('a', ProfileRules.MaxTextLength)]).ShouldNotBeNull();
        ProfileRules.ArgumentProblem(["--x\n--print"]).ShouldNotBeNull();
    }

    [Fact]
    public void An_environment_without_credentials_is_fine()
    {
        var environment = new Dictionary<string, string?>
        {
            ["OPENCODE_DISABLE_AUTOUPDATE"] = "1",
            ["HTTP_PROXY"] = "http://127.0.0.1:3128",
            ["MAX_THINKING_TOKENS"] = null,
            ["ANTHROPIC_API_KEY"] = null,
            ["ANTHROPIC_BASE_URL"] = null,
            ["MONKEY"] = null,
        };

        ProfileRules.EnvironmentProblem(environment).ShouldBeNull();
        ProfileRules.EnvironmentProblem(ProfileRules.NoEnvironment).ShouldBeNull();
    }

    [Theory]
    [InlineData("ANTHROPIC_API_KEY", "Zugangsdaten")]
    [InlineData("openai_api_key", "Zugangsdaten")]
    [InlineData("GITHUB_TOKEN", "Zugangsdaten")]
    [InlineData("ANTHROPIC_AUTH_TOKEN", "Zugangsdaten")]
    [InlineData("CLIENT_SECRET", "Zugangsdaten")]
    [InlineData("DB_PASSWORD", "Zugangsdaten")]
    [InlineData("PGPASSWD", "Zugangsdaten")]
    [InlineData("MONKEY", "Zugangsdaten")]
    [InlineData("ANTHROPIC_BASE_URL", "Quelle")]
    [InlineData("OPENAI_BASE_URL", "Quelle")]
    [InlineData("OPENAI_API_BASE", "Quelle")]
    [InlineData("CLAUDE_CODE_USE_BEDROCK", "Quelle")]
    [InlineData("CLAUDE_CODE_USE_VERTEX", "Quelle")]
    [InlineData("GOOGLE_GENAI_USE_VERTEXAI", "Quelle")]
    [InlineData("OPENCODE_CONFIG", "Quelle")]
    [InlineData("OPENCODE_CONFIG_CONTENT", "Quelle")]
    public void A_variable_that_holds_credentials_or_reroutes_the_cli_is_refused_when_set(string name, string hint)
    {
        ProfileRules.EnvironmentProblem(new Dictionary<string, string?> { [name] = "wert" })
            .ShouldNotBeNull().ShouldContain(hint);

        // Entfernen ist erlaubt (Regel 23).
        ProfileRules.EnvironmentProblem(new Dictionary<string, string?> { [name] = null }).ShouldBeNull();
    }

    [Theory]
    [InlineData("TIRNANOG_TOKEN")]
    [InlineData("TIRNANOG_SESSION")]
    [InlineData("tirnanog_pipe")]
    public void A_variable_of_the_hub_can_neither_be_set_nor_removed(string name)
    {
        ProfileRules.EnvironmentProblem(new Dictionary<string, string?> { [name] = "x" }).ShouldNotBeNull();
        ProfileRules.EnvironmentProblem(new Dictionary<string, string?> { [name] = null }).ShouldNotBeNull().ShouldContain("Hub");
    }

    [Theory]
    [InlineData("")]
    [InlineData("1ZAHL")]
    [InlineData("MIT LEER")]
    [InlineData("A=B")]
    [InlineData("ÜBER")]
    public void A_variable_needs_a_plain_name(string name)
    {
        ProfileRules.EnvironmentProblem(new Dictionary<string, string?> { [name] = "x" }).ShouldNotBeNull();
    }

    [Fact]
    public void Too_many_variables_or_a_value_with_control_characters_are_refused()
    {
        var many = Enumerable.Range(0, ProfileRules.MaxVariables + 1).ToDictionary(i => $"V{i}", _ => (string?)"x");

        ProfileRules.EnvironmentProblem(many).ShouldNotBeNull();
        ProfileRules.EnvironmentProblem(new Dictionary<string, string?> { ["A"] = "x\ny" }).ShouldNotBeNull();
        ProfileRules.EnvironmentProblem(new Dictionary<string, string?> { ["A"] = new string('x', ProfileRules.MaxTextLength + 1) })
            .ShouldNotBeNull();
    }

    [Theory]
    [InlineData("qwen3-coder:30b")]
    [InlineData("kimi-k3:cloud")]
    [InlineData("hf.co/unsloth/Qwen3-Coder-GGUF:Q4_K_M")]
    [InlineData(@"C:\modelle\qwen.gguf")]
    [InlineData("claude-opus-5-5[1m]")]
    public void Model_names_as_sources_list_them_are_fine(string model)
    {
        ProfileRules.ModelProblem(model).ShouldBeNull();
    }

    [Theory]
    [InlineData("--dangerously-skip-permissions")]
    [InlineData("-p")]
    [InlineData("zwei worte")]
    [InlineData("zeile\num")]
    public void A_model_name_cannot_pose_as_a_switch_or_carry_whitespace(string model)
    {
        ProfileRules.ModelProblem(model).ShouldNotBeNull();
    }

    [Fact]
    public void A_model_name_has_a_length_limit()
    {
        ProfileRules.ModelProblem(new string('m', ProfileRules.MaxModelLength)).ShouldBeNull();
        ProfileRules.ModelProblem(new string('m', ProfileRules.MaxModelLength + 1)).ShouldNotBeNull();
    }

    [Fact]
    public void Billing_follows_source_and_model_and_nothing_else()
    {
        ProfileRules.BillingOf(shell: false, hasSource: false, remoteModel: false).ShouldBe(Billing.Subscription);
        ProfileRules.BillingOf(shell: true, hasSource: false, remoteModel: false).ShouldBe(Billing.Local);
        ProfileRules.BillingOf(shell: false, hasSource: true, remoteModel: false).ShouldBe(Billing.Local);
        ProfileRules.BillingOf(shell: false, hasSource: true, remoteModel: true).ShouldBe(Billing.Remote);
    }

    [Theory]
    [InlineData("OpenCode mit Ollama", "opencode-mit-ollama")]
    [InlineData("Claude Code – Kimi (Netz)", "claude-code-kimi-netz")]
    [InlineData("Größe", "gro-e")]
    [InlineData("!!!", "profil")]
    public void The_id_comes_from_the_name(string name, string id)
    {
        ProfileRules.Slug(name).ShouldBe(id);
    }

    [Fact]
    public void The_billing_names_of_the_protocol_are_fixed()
    {
        var profile = new Profile("p", "P", "claude", Billing.Remote, true, null) { SourceId = "ollama", Model = "kimi-k3:cloud" };

        var json = System.Text.Json.JsonSerializer.Serialize(profile, TirNaNog.Protocol.ProtocolJson.Default.Profile);

        json.ShouldContain("\"billing\":\"remote\"");
        json.ShouldContain("\"sourceId\":\"ollama\"");
        json.ShouldContain("\"builtIn\":false");
        json.ShouldContain("\"arguments\":[]");
        json.ShouldContain("\"environment\":{}");
    }
}
