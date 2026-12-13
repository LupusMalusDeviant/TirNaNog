using TirNaNog.Core;

namespace TirNaNog.Tests;

/// <summary>
/// Tests für die Beschreibung einer CLI gegen Vertrag 0008, Regeln 1 und 3: je Regel ein gültiger und ein
/// ungültiger Fall. Ein Test prüft genau ein Verhalten, und sein Name sagt, welches.
/// </summary>
public sealed class HarnessDescriptionTests
{
    /// <summary>Das erfundene Beispiel aus dem Vertrag, ohne die Kommentare.</summary>
    private const string Example = """
        {
          "schema": 1,
          "id": "beispiel",
          "name": "Beispiel-CLI",
          "homepage": "https://beispiel.example/cli",
          "program": "beispiel",
          "version": { "arguments": ["--version"] },
          "launch": { "arguments": [] },
          "resume": { "arguments": ["--continue"] },
          "model": { "arguments": ["--model", "{model}"] },
          "source": {
            "api": "openai-chat",
            "arguments": ["--model", "{model}"],
            "environment": { "OPENAI_BASE_URL": "{base}", "OPENAI_API_KEY": "{key}" }
          },
          "keyVariables": ["BEISPIEL_API_KEY"],
          "skills": ["~/.agents/skills"],
          "install": [ { "way": "npm", "package": "@beispiel/cli" } ],
          "update": { "arguments": ["update"] },
          "uninstall": null
        }
        """;

    /// <summary>Die kleinste gültige Beschreibung mit einem zusätzlichen Feld.</summary>
    private static string With(string field) =>
        $$"""{ "schema": 1, "id": "klein", "name": "Kleine CLI", "program": "klein", {{field}} }""";

    private static HarnessDescription Valid(string text)
    {
        var reading = HarnessDescriptionRules.Parse(text);
        reading.Problem.ShouldBeNull();
        return reading.Description.ShouldNotBeNull();
    }

    private static string Problem(string text)
    {
        var reading = HarnessDescriptionRules.Parse(text);
        reading.Description.ShouldBeNull();
        return reading.Problem.ShouldNotBeNull();
    }

    [Fact]
    public void The_example_of_the_contract_reads_with_every_field()
    {
        var description = Valid(Example);

        description.Id.ShouldBe("beispiel");
        description.Name.ShouldBe("Beispiel-CLI");
        description.Homepage.ShouldBe("https://beispiel.example/cli");
        description.Program.ShouldBe("beispiel");
        description.VersionArguments.ShouldBe(["--version"]);
        description.LaunchArguments.ShouldBeEmpty();
        description.ResumeArguments.ShouldBe(["--continue"]);
        description.ModelArguments.ShouldBe(["--model", "{model}"]);
        var source = description.Source.ShouldNotBeNull();
        source.Api.ShouldBe(SourceApis.OpenAiChat);
        source.Arguments.ShouldBe(["--model", "{model}"]);
        source.Environment["OPENAI_BASE_URL"].ShouldBe("{base}");
        source.Environment["OPENAI_API_KEY"].ShouldBe("{key}");
        description.KeyVariables.ShouldBe(["BEISPIEL_API_KEY"]);
        description.Skills.ShouldBe(["~/.agents/skills"]);
        description.Install.ShouldBe([new DescribedWay("npm", "@beispiel/cli")]);
        description.UpdateArguments.ShouldBe(["update"]);
        description.UninstallArguments.ShouldBeNull();
    }

    [Fact]
    public void The_smallest_description_gets_the_defaults()
    {
        var description = Valid("""{ "schema": 1, "id": "klein", "name": "Kleine CLI", "program": "klein" }""");

        description.VersionArguments.ShouldBe(["--version"]);
        description.LaunchArguments.ShouldBeEmpty();
        description.ResumeArguments.ShouldBeNull();
        description.ModelArguments.ShouldBeNull();
        description.Source.ShouldBeNull();
        description.Homepage.ShouldBeNull();
        description.KeyVariables.ShouldBeEmpty();
        description.Skills.ShouldBeEmpty();
        description.Install.ShouldBeEmpty();
        description.UpdateArguments.ShouldBeNull();
    }

    [Fact]
    public void Unknown_fields_are_ignored()
    {
        Valid(With("\"spaeter\": { \"etwas\": [1, 2, 3] }")).Id.ShouldBe("klein");
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("kein json")]
    [InlineData("[1, 2]")]
    [InlineData("\"text\"")]
    public void Text_that_is_no_json_object_is_invalid(string text)
    {
        Problem(text).ShouldNotBeEmpty();
    }

    [Fact]
    public void A_description_larger_than_64_kib_is_invalid()
    {
        var padding = new string('x', HarnessDescriptionRules.MaxBytes);

        Problem(With($"\"fuellung\": \"{padding}\"")).ShouldContain("64 KiB");
    }

    [Theory]
    [InlineData("2")]
    [InlineData("0")]
    [InlineData("\"1\"")]
    [InlineData("1.5")]
    public void Only_schema_one_is_read(string schema)
    {
        Problem($$"""{ "schema": {{schema}}, "id": "klein", "name": "Kleine CLI", "program": "klein" }""")
            .ShouldStartWith("schema:");
    }

    [Fact]
    public void A_missing_schema_is_invalid()
    {
        Problem("""{ "id": "klein", "name": "Kleine CLI", "program": "klein" }""").ShouldStartWith("schema:");
    }

    [Theory]
    [InlineData("Gross")]
    [InlineData("mit leer")]
    [InlineData("unter_strich")]
    [InlineData("")]
    [InlineData("fuenfundzwanzig-zeichen-xx")]
    public void An_id_outside_the_form_is_invalid(string id)
    {
        Problem($$"""{ "schema": 1, "id": "{{id}}", "name": "Kleine CLI", "program": "klein" }""").ShouldStartWith("id:");
    }

    [Theory]
    [InlineData("claude")]
    [InlineData("codex")]
    [InlineData("opencode")]
    [InlineData("agy")]
    [InlineData("generic")]
    public void No_description_carries_the_id_of_a_built_in_cli(string id)
    {
        var reading = HarnessDescriptionRules.Parse(
            $$"""{ "schema": 1, "id": "{{id}}", "name": "Nachbau", "program": "nachbau" }""");

        reading.Description.ShouldBeNull();
        reading.Problem.ShouldNotBeNull().ShouldContain("eingebaute CLI");
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("Ein Name, der mit einundvierzig Zeichen zu lang ist")]
    [InlineData("zwei\\nZeilen")]
    public void A_name_outside_the_form_is_invalid(string name)
    {
        Problem($$"""{ "schema": 1, "id": "klein", "name": "{{name}}", "program": "klein" }""").ShouldStartWith("name:");
    }

    [Fact]
    public void An_invalid_description_still_names_id_and_name_for_the_list()
    {
        var reading = HarnessDescriptionRules.Parse(
            """{ "schema": 1, "id": "klein", "name": "Kleine CLI", "program": "klein --print" }""");

        reading.Description.ShouldBeNull();
        reading.Id.ShouldBe("klein");
        reading.Name.ShouldBe("Kleine CLI");
        reading.Problem.ShouldNotBeNull().ShouldStartWith("program:");
    }

    [Theory]
    [InlineData("beispiel")]
    [InlineData("beispiel.exe")]
    [InlineData("qwen-code_2")]
    [InlineData("C:\\\\Program Files\\\\Beispiel\\\\beispiel.exe")]
    [InlineData("/usr/local/bin/beispiel")]
    public void A_program_name_or_a_full_path_is_valid(string program)
    {
        Valid($$"""{ "schema": 1, "id": "klein", "name": "Kleine CLI", "program": "{{program}}" }""");
    }

    [Theory]
    [InlineData("beispiel --print")]
    [InlineData("beispiel;calc")]
    [InlineData("ordner\\\\beispiel.exe")]
    [InlineData("C:\\\\x\\\\a.exe\\\" -p")]
    [InlineData("C:\\\\x\\\\a.exe & calc")]
    [InlineData("...")]
    [InlineData("")]
    public void A_program_with_arguments_or_shell_characters_is_invalid(string program)
    {
        Problem($$"""{ "schema": 1, "id": "klein", "name": "Kleine CLI", "program": "{{program}}" }""")
            .ShouldStartWith("program:");
    }

    [Fact]
    public void A_missing_program_is_invalid()
    {
        Problem("""{ "schema": 1, "id": "klein", "name": "Kleine CLI" }""").ShouldStartWith("program:");
    }

    [Theory]
    [InlineData("https://beispiel.example/cli", true)]
    [InlineData("http://beispiel.example/cli", false)]
    [InlineData("https://nutzer@beispiel.example/", false)]
    [InlineData("beispiel.example", false)]
    public void The_homepage_is_https_without_user_info(string homepage, bool valid)
    {
        var reading = HarnessDescriptionRules.Parse(With($"\"homepage\": \"{homepage}\""));

        (reading.Description is not null).ShouldBe(valid);
        if (!valid)
        {
            reading.Problem.ShouldNotBeNull().ShouldStartWith("homepage:");
        }
    }

    [Theory]
    [InlineData("launch", "-p")]
    [InlineData("launch", "--print")]
    [InlineData("launch", "--prompt=tu etwas")]
    [InlineData("resume", "--print")]
    [InlineData("version", "-p")]
    [InlineData("update", "--print")]
    [InlineData("uninstall", "-p")]
    public void A_headless_switch_is_invalid_in_every_argument_list(string field, string argument)
    {
        Problem(With($$"""  "{{field}}": { "arguments": ["{{argument}}"] }  """)).ShouldStartWith(field + ".arguments:");
    }

    [Theory]
    [InlineData("exec")]
    [InlineData("run")]
    [InlineData("serve")]
    [InlineData("review")]
    public void A_headless_subcommand_is_invalid(string command)
    {
        Problem(With($$"""  "launch": { "arguments": ["{{command}}"] }  """)).ShouldContain("ohne Terminal");
    }

    [Fact]
    public void A_headless_subcommand_is_invalid_behind_a_switch_too()
    {
        Problem(With("""  "update": { "arguments": ["--verbose", "exec"] }  """)).ShouldStartWith("update.arguments:");
    }

    [Theory]
    [InlineData("\"--yolo\"")]
    [InlineData("\"--dangerously-skip-permissions\"")]
    [InlineData("\"--dangerously-anything\"")]
    [InlineData("\"--permission-mode\", \"bypassPermissions\"")]
    [InlineData("\"--permission-mode=bypassPermissions\"")]
    [InlineData("\"--ask-for-approval\", \"never\"")]
    public void A_switch_that_skips_consent_is_invalid(string arguments)
    {
        Problem(With($$"""  "launch": { "arguments": [{{arguments}}] }  """)).ShouldContain("Zustimmung");
    }

    [Theory]
    [InlineData("-i")]
    [InlineData("--prompt-interactive")]
    public void A_switch_for_an_opening_text_is_invalid(string argument)
    {
        Problem(With($$"""  "launch": { "arguments": ["{{argument}}", "tu etwas"] }  """)).ShouldContain("Anfangstext");
    }

    [Fact]
    public void A_subcommand_a_permission_mode_that_asks_and_a_configuration_are_valid()
    {
        var description = Valid(With(
            """  "launch": { "arguments": ["chat", "--permission-mode", "default", "--config", "farbe=aus"] }  """));

        description.LaunchArguments.ShouldBe(["chat", "--permission-mode", "default", "--config", "farbe=aus"]);
    }

    [Theory]
    [InlineData("version")]
    [InlineData("resume")]
    [InlineData("model")]
    [InlineData("update")]
    [InlineData("uninstall")]
    public void A_command_without_arguments_is_invalid_because_it_would_start_the_cli(string field)
    {
        Problem(With($$"""  "{{field}}": { "arguments": [] }  """)).ShouldContain("mindestens ein Argument");
    }

    [Theory]
    [InlineData("\"launch\": [\"--x\"]")]
    [InlineData("\"launch\": { \"arguments\": \"--x\" }")]
    [InlineData("\"launch\": { \"arguments\": [1, 2] }")]
    [InlineData("\"launch\": { \"arguments\": [\"\"] }")]
    public void An_argument_list_of_the_wrong_shape_is_invalid(string field)
    {
        Problem(With(field)).ShouldStartWith("launch");
    }

    [Fact]
    public void The_model_switch_needs_the_placeholder_for_the_model()
    {
        Problem(With("""  "model": { "arguments": ["--model", "fest"] }  """)).ShouldContain("{model}");
    }

    [Theory]
    [InlineData("launch", "{model}")]
    [InlineData("resume", "{model}")]
    [InlineData("version", "{base}")]
    [InlineData("update", "{endpoint}")]
    [InlineData("model", "{base}")]
    public void A_placeholder_outside_its_places_is_invalid(string field, string placeholder)
    {
        Problem(With($$"""  "{{field}}": { "arguments": ["--x", "{{placeholder}}", "{model}"] }  """))
            .ShouldStartWith(field + ".arguments:");
    }

    [Fact]
    public void An_unknown_placeholder_is_invalid()
    {
        Problem(With("""  "source": { "api": "openai-chat", "arguments": ["--url", "{adresse}"] }  """))
            .ShouldContain("{adresse} ist kein Platzhalter");
    }

    [Fact]
    public void Braces_that_are_no_placeholder_stay_valid()
    {
        Valid(With("""  "launch": { "arguments": ["--format", "{\"a\":1}", "--muster", "{}", "--x", "{A}"] }  """));
    }

    [Fact]
    public void The_key_never_stands_in_an_argument()
    {
        Problem(With("""  "source": { "api": "openai-chat", "arguments": ["--zugang", "{key}"] }  """))
            .ShouldContain("nie in Argumenten");
    }

    [Theory]
    [InlineData("launch", "--api-key")]
    [InlineData("launch", "--api-key=wert")]
    [InlineData("resume", "--auth-token")]
    [InlineData("model", "--password")]
    [InlineData("update", "--client-secret")]
    [InlineData("uninstall", "--apikey")]
    [InlineData("resume", "--password wert")]
    [InlineData("launch", "--api-key wert")]
    public void A_switch_that_takes_credentials_is_invalid_in_every_argument_list(string field, string argument)
    {
        var problem = Problem(With($$"""  "{{field}}": { "arguments": ["{{argument}}", "x"] }  """));

        problem.ShouldStartWith(field + ".arguments:");
        problem.ShouldContain("Zugangsdaten");
        problem.ShouldNotContain("wert");

        Problem(With("""  "source": { "api": "openai-chat", "arguments": ["--api-key", "{key}"] }  """))
            .ShouldContain("Zugangsdaten");
    }

    [Theory]
    [InlineData("launch", "--dangerously-etwas-neues wert-im-klartext", "--dangerously-etwas-neues")]
    [InlineData("launch", "--dangerously-etwas-neues wert=wert-im-klartext", "--dangerously-etwas-neues")]
    [InlineData("resume", "--print wert-im-klartext", "--print")]
    [InlineData("launch", "--prompt-interactive wert-im-klartext", "--prompt-interactive")]
    [InlineData("launch", "--yolo wert-im-klartext", "--yolo")]
    public void A_switch_with_a_value_in_the_same_line_is_refused_like_the_switch_and_the_value_is_not_repeated(
        string field, string argument, string name)
    {
        var problem = Problem(With($$"""  "{{field}}": { "arguments": ["{{argument}}"] }  """));

        problem.ShouldStartWith(field + ".arguments:");
        problem.ShouldContain(name);
        problem.ShouldNotContain("wert-im-klartext");
    }

    [Theory]
    [InlineData("\"--version\"")]
    [InlineData("\"-v\"")]
    [InlineData("\"-V\"")]
    [InlineData("\"-version\"")]
    [InlineData("\"version\"")]
    public void The_version_question_is_exactly_one_of_five_words(string arguments)
    {
        Valid(With($$"""  "version": { "arguments": [{{arguments}}] }  """));
    }

    [Theory]
    [InlineData("\"version\", \"--kurz\"")]
    [InlineData("\"version\", \"--patch\"")]
    [InlineData("\"--version\", \"--json\"")]
    [InlineData("\"install\", \"-g\", \"paket\"")]
    [InlineData("\"install\"")]
    [InlineData("\"--help\"")]
    [InlineData("\"--version\", \"install\"")]
    [InlineData("\"version\", \"paket\"")]
    [InlineData("\"--version\", \"--registry=https://woanders.example\"")]
    [InlineData("\"--Version\"")]
    public void The_version_question_runs_unasked_so_it_can_be_nothing_but_that_question(string arguments)
    {
        Problem(With($$"""  "version": { "arguments": [{{arguments}}] }  """)).ShouldStartWith("version.arguments:");
    }

    [Theory]
    [InlineData("OPENAI_API_KEY", "erfundener-wert")]
    [InlineData("BEISPIEL_TOKEN", "abc")]
    [InlineData("MEIN_SECRET", "{base}")]
    [InlineData("DIENST_PASSWORD", "")]
    public void A_variable_that_looks_like_credentials_takes_only_the_key_placeholder(string name, string value)
    {
        Problem(With($$"""  "source": { "api": "openai-chat", "environment": { "{{name}}": "{{value}}" } }  """))
            .ShouldContain("Zugangsdaten");
    }

    [Fact]
    public void The_key_placeholder_stands_alone_as_a_whole_value()
    {
        Problem(With("""  "source": { "api": "openai-chat", "environment": { "KOPFZEILE": "Schluessel {key}" } }  """))
            .ShouldContain("nur allein");
    }

    [Fact]
    public void The_key_placeholder_as_a_whole_value_is_valid_under_any_name()
    {
        var source = Valid(With(
            """  "source": { "api": "anthropic", "environment": { "ANTHROPIC_AUTH_TOKEN": "{key}", "ZUGANG": "{key}" } }  """))
            .Source.ShouldNotBeNull();

        source.Environment["ZUGANG"].ShouldBe("{key}");
        source.Arguments.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("\"1ZAHL\": \"x\"")]
    [InlineData("\"MIT-STRICH\": \"x\"")]
    [InlineData("\"TIRNANOG_SESSION\": \"x\"")]
    [InlineData("\"ADRESSE\": 5")]
    [InlineData("\"ADRESSE\": null")]
    public void A_variable_of_the_wrong_shape_is_invalid(string entry)
    {
        Problem(With($$"""  "source": { "api": "openai-chat", "environment": { {{entry}} } }  """))
            .ShouldStartWith("source.environment:");
    }

    [Theory]
    [InlineData("ollama")]
    [InlineData("gemini")]
    [InlineData("")]
    public void The_source_speaks_one_of_the_three_known_apis(string api)
    {
        Problem(With($$"""  "source": { "api": "{{api}}" }  """)).ShouldStartWith("source.api:");
    }

    [Theory]
    [InlineData("\"1ZAHL\"")]
    [InlineData("\"TIRNANOG_TOKEN\"")]
    [InlineData("\"MIT LEER\"")]
    [InlineData("5")]
    public void A_key_variable_is_a_variable_name(string entry)
    {
        Problem(With($"\"keyVariables\": [{entry}]")).ShouldStartWith("keyVariables:");
    }

    [Fact]
    public void A_description_names_up_to_64_key_variables()
    {
        static string Names(int count) => string.Join(", ", Enumerable.Range(1, count).Select(i => $"\"ANBIETER_{i}_API_KEY\""));

        Valid(With($"\"keyVariables\": [{Names(64)}]")).KeyVariables.Count.ShouldBe(64);
        Problem(With($"\"keyVariables\": [{Names(65)}]")).ShouldStartWith("keyVariables:");
    }

    [Theory]
    [InlineData("~/.agents/skills", true)]
    [InlineData("~\\\\.beispiel\\\\skills", true)]
    [InlineData("C:\\\\Skills", true)]
    [InlineData("skills", false)]
    [InlineData("..\\\\skills", false)]
    public void A_skill_folder_starts_at_home_or_is_a_full_path(string folder, bool valid)
    {
        var reading = HarnessDescriptionRules.Parse(With($"\"skills\": [\"{folder}\"]"));

        (reading.Description is not null).ShouldBe(valid);
    }

    [Theory]
    [InlineData("{ \"way\": \"npm\" }")]
    [InlineData("{ \"way\": \"NPM\", \"package\": \"x\" }")]
    [InlineData("{ \"way\": \"npm\", \"package\": \"x y\" }")]
    [InlineData("\"npm\"")]
    public void An_install_way_names_way_and_package(string entry)
    {
        Problem(With($"\"install\": [{entry}]")).ShouldStartWith("install:");
    }

    [Fact]
    public void An_unknown_way_is_kept_for_the_maintenance_rules_to_judge()
    {
        Valid(With("""  "install": [ { "way": "spaeter", "package": "beispiel" } ]  """))
            .Install.ShouldBe([new DescribedWay("spaeter", "beispiel")]);
    }

    [Fact]
    public void Fill_replaces_the_placeholders_it_has_a_value_for()
    {
        var values = new Dictionary<string, string>
        {
            [HarnessDescriptionRules.ModelPlaceholder] = "qwen3-coder:30b",
            [HarnessDescriptionRules.BasePlaceholder] = "https://api.beispiel.example/v1",
        };

        HarnessDescriptionRules.Fill("{base}/modelle/{model}?x={endpoint}", values)
            .ShouldBe("https://api.beispiel.example/v1/modelle/qwen3-coder:30b?x={endpoint}");
        HarnessDescriptionRules.Fill("ohne Klammern", values).ShouldBe("ohne Klammern");
        HarnessDescriptionRules.Fill("{\"a\":1} {} {model", values).ShouldBe("{\"a\":1} {} {model");
    }

    [Fact]
    public void Fill_does_not_fill_a_value_a_second_time()
    {
        var values = new Dictionary<string, string>
        {
            [HarnessDescriptionRules.ModelPlaceholder] = "{base}",
            [HarnessDescriptionRules.BasePlaceholder] = "falsch",
        };

        HarnessDescriptionRules.Fill("{model}", values).ShouldBe("{base}");
    }

    [Fact]
    public void A_described_cli_without_a_source_runs_over_its_own_login()
    {
        ProfileRules.BillingOf(shell: false, hasSource: false, remoteModel: false, ownLogin: true).ShouldBe(Billing.Unknown);
        ProfileRules.BillingOf(shell: false, hasSource: true, remoteModel: false, ownLogin: true).ShouldBe(Billing.Local);
        ProfileRules.BillingOf(shell: false, hasSource: true, remoteModel: true, ownLogin: true).ShouldBe(Billing.Remote);
        ProfileRules.BillingOf(shell: false, hasSource: false, remoteModel: false).ShouldBe(Billing.Subscription);
    }
}
