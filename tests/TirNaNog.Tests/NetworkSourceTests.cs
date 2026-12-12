using System.Text;
using System.Text.Json;
using TirNaNog.Adapters;
using TirNaNog.Core;
using TirNaNog.Dienst;
using TirNaNog.Protocol;
using TirNaNog.Tests.Support;

namespace TirNaNog.Tests;

/// <summary>
/// Tests für die Art <c>compatible</c> und Quellen im Netz gegen Vertrag 0008, Regeln 19 bis 25 und N58 bis
/// N63: die Regeln im Kern, was die Adapter einer CLI mitgeben, was der Dienst führt und fragt. Kein Test
/// spricht mit einem Rechner im Netz; die Adressen dort sind erfunden, und der Schlüssel ist ein erfundener
/// Wert in einer erfundenen Variable.
/// </summary>
public sealed class NetworkSourceTests
{
    private const string Mammut = "https://api.mammut.example";

    private const string KeyName = "MAMMUT_SCHLUESSEL";

    /// <summary>Der Wert der Schlüsselvariable: er darf nirgends stehen außer in der Umgebung des Prozesses.</summary>
    private const string KeyValue = "wert-den-niemand-sehen-darf-4711";

    private const string Model = "qwen3-coder-plus";

    private static readonly string[] All = [SourceApis.Anthropic, SourceApis.OpenAiChat, SourceApis.OpenAiResponses];

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    private static FakeHost Machine() => new FakeHost()
        .Install("claude", "2.1.345 (Claude Code)")
        .Install("codex", "codex-cli 0.177.1")
        .Install("opencode", "2.2.5")
        .Install("powershell", "5.1");

    private static IHarnessAdapter Adapter(string id, FakeHost? host = null) =>
        AdapterCatalog.Create(host ?? new FakeHost()).Single(a => a.Id == id);

    private static SourceInfo Remote(string basePath = "/v1", string? key = KeyName, params string[] apis) =>
        new(SourceRules.CompatibleKind, new Uri(Mammut), apis.Length == 0 ? All : apis, basePath, key);

    private static SourceAddParams Compatible(
        string name = "Mammut",
        string endpoint = Mammut,
        string? basePath = null,
        string? keyVariable = KeyName,
        IReadOnlyList<string>? apis = null,
        bool? toolCalls = null,
        string? program = null) =>
        new(SourceRules.CompatibleKind, name, endpoint, program, null, basePath, keyVariable, apis ?? All, toolCalls);

    private static async Task<RpcException> FailsAsync(Func<Task> call) => await Should.ThrowAsync<RpcException>(call);

    private static bool Holds(IReadOnlyList<string> arguments, params string[] run) =>
        Enumerable.Range(0, Math.Max(0, arguments.Count - run.Length + 1))
            .Any(start => arguments.Skip(start).Take(run.Length).SequenceEqual(run));

    /// <summary>Steht der Wert in einer Datei unter diesem Ordner? Geprüft wird in UTF-8 und UTF-16.</summary>
    private static List<string> FilesHolding(string folder, string value)
    {
        var hits = new List<string>();
        foreach (var file in Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories))
        {
            byte[] bytes;
            using (var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            {
                bytes = new byte[stream.Length];
                stream.ReadExactly(bytes);
            }

            if (Encoding.UTF8.GetString(bytes).Contains(value, StringComparison.Ordinal)
                || Encoding.Unicode.GetString(bytes).Contains(value, StringComparison.Ordinal))
            {
                hits.Add(file);
            }
        }

        return hits;
    }

    // ---- Regeln im Kern ---------------------------------------------------------------------------

    [Theory]
    [InlineData("https://api.mammut.example", "https://api.mammut.example")]
    [InlineData("  https://API.Mammut.example:443/ ", "https://api.mammut.example")]
    [InlineData("https://api.mammut.example:8443", "https://api.mammut.example:8443")]
    [InlineData("https://203.0.113.7", "https://203.0.113.7")]
    [InlineData("http://127.0.0.1:3000", "http://127.0.0.1:3000")]
    [InlineData("http://localhost:8080", "http://localhost:8080")]
    [InlineData("http://[::1]:8080", "http://[::1]:8080")]
    [InlineData("http://10.0.0.5", "http://10.0.0.5")]
    [InlineData("http://172.16.4.4:1234", "http://172.16.4.4:1234")]
    [InlineData("http://172.31.255.254:80", "http://172.31.255.254")]
    [InlineData("http://192.168.1.20:8080", "http://192.168.1.20:8080")]
    [InlineData("http://100.64.0.1:3000", "http://100.64.0.1:3000")]
    [InlineData("http://100.127.255.254", "http://100.127.255.254")]
    [InlineData("http://[fd00::1]:8080", "http://[fd00::1]:8080")]
    [InlineData("http://[fe80::1]:8080", "http://[fe80::1]:8080")]
    public void Rule_19_https_goes_anywhere_and_http_only_to_this_machine_and_private_networks(string given, string expected)
    {
        SourceRules.NormalizeCompatibleEndpoint(given, out var problem).ShouldBe(expected, problem);
        problem.ShouldBeNull();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("api.mammut.example")]
    [InlineData("ftp://api.mammut.example")]
    [InlineData("http://api.mammut.example")] // http an einen Namen im Netz
    [InlineData("http://heimserver:8080")] // der Hub löst keine Namen auf
    [InlineData("http://203.0.113.7")] // öffentliche Adresse
    [InlineData("http://172.15.0.1")]
    [InlineData("http://172.32.0.1")]
    [InlineData("http://192.169.1.1")]
    [InlineData("http://100.63.0.1")]
    [InlineData("http://100.128.0.1")]
    [InlineData("http://11.0.0.1")]
    [InlineData("http://[2001:db8::1]")]
    [InlineData("https://jemand@api.mammut.example")]
    [InlineData("https://api.mammut.example/v1")]
    [InlineData("https://api.mammut.example?modell=x")]
    [InlineData("https://api.mammut.example#teil")]
    public void Rule_19_refuses_other_addresses_with_a_reason(string? given)
    {
        SourceRules.NormalizeCompatibleEndpoint(given, out var problem).ShouldBeNull();
        problem.ShouldNotBeNullOrWhiteSpace();
    }

    [Theory]
    [InlineData("http://127.0.0.1:3000", SourceScopes.Machine)]
    [InlineData("http://localhost:8080", SourceScopes.Machine)]
    [InlineData("https://localhost", SourceScopes.Machine)]
    [InlineData("http://[::1]:8080", SourceScopes.Machine)]
    [InlineData("http://192.168.1.20:8080", SourceScopes.Network)]
    [InlineData("http://10.0.0.5", SourceScopes.Network)]
    [InlineData("https://api.mammut.example", SourceScopes.Network)]
    public void Where_a_source_lies_follows_from_its_address(string endpoint, string scope)
    {
        SourceRules.ScopeOf(endpoint).ShouldBe(scope);
    }

    [Theory]
    [InlineData(null, "/v1")]
    [InlineData("  ", "/v1")]
    [InlineData("/v1", "/v1")]
    [InlineData("/api", "/api")]
    [InlineData("/api/v1/", "/api/v1")]
    [InlineData("/openai-kompatibel/v1.2_beta", "/openai-kompatibel/v1.2_beta")]
    [InlineData("/", "/")]
    public void The_base_path_defaults_to_v1_and_loses_a_trailing_slash(string? given, string expected)
    {
        SourceRules.NormalizeBasePath(given, out var problem).ShouldBe(expected, problem);
        problem.ShouldBeNull();
    }

    [Theory]
    [InlineData("v1")]
    [InlineData("/v 1")]
    [InlineData("/v1?modell=x")]
    [InlineData("/v1#teil")]
    [InlineData("/api//v1")]
    [InlineData("/api/../v1")]
    [InlineData("/./v1")]
    [InlineData("/v1/chat:stream")]
    [InlineData("/größe")]
    public void A_base_path_with_other_characters_or_parts_is_refused(string given)
    {
        SourceRules.NormalizeBasePath(given, out var problem).ShouldBeNull();
        problem.ShouldNotBeNullOrWhiteSpace();
        SourceRules.NormalizeBasePath("/" + new string('a', SourceRules.MaxBasePathLength), out _).ShouldBeNull();
    }

    [Fact]
    public void Address_and_base_path_make_the_url_and_the_one_path_the_service_asks()
    {
        SourceRules.BaseUrl(Mammut, "/v1").ShouldBe("https://api.mammut.example/v1");
        SourceRules.BaseUrl("http://127.0.0.1:3000", "/api").ShouldBe("http://127.0.0.1:3000/api");
        SourceRules.BaseUrl(Mammut, "/").ShouldBe(Mammut);

        SourceRules.ModelsPath("/v1").ShouldBe("/v1/models");
        SourceRules.ModelsPath("/api").ShouldBe("/api/models");
        SourceRules.ModelsPath("/").ShouldBe("/models");
    }

    [Theory]
    [InlineData("/v1/models", true)]
    [InlineData("/api/models", true)]
    [InlineData("/api/v1/models", true)]
    [InlineData("/models", true)]
    [InlineData("/v1/chat/completions", false)]
    [InlineData("/v1/messages", false)]
    [InlineData("/v1/responses", false)]
    [InlineData("/v1/models/laden", false)]
    [InlineData("/v1/../chat/models", false)]
    [InlineData("//models", false)]
    [InlineData("/v1/models?x=1", false)]
    [InlineData("models", false)]
    public void Only_a_base_path_followed_by_models_is_the_path_of_a_model_list(string path, bool expected)
    {
        SourceRules.IsModelsPath(path).ShouldBe(expected);
    }

    [Theory]
    [InlineData("MAMMUT_SCHLUESSEL")]
    [InlineData("OPENWEBUI_KEY_2")]
    [InlineData("_INTERN")]
    public void A_key_variable_is_named_in_capitals_digits_and_underscores(string name)
    {
        SourceRules.KeyVariableProblem(name).ShouldBeNull();
    }

    [Theory]
    [InlineData("")]
    [InlineData("mammut_schluessel")]
    [InlineData("Mammut")]
    [InlineData("2FACH")]
    [InlineData("MAMMUT-KEY")]
    [InlineData("MAMMUT KEY")]
    [InlineData("MAMMUT=abc")]
    [InlineData("SCHLÜSSEL")]
    [InlineData("ANTHROPIC_API_KEY")]
    [InlineData("OPENAI_API_KEY")]
    [InlineData("GEMINI_API_KEY")]
    [InlineData("GOOGLE_API_KEY")]
    [InlineData("TIRNANOG_TOKEN")]
    public void Rule_23_refuses_other_names_and_the_key_variables_of_the_subscription_guard(string name)
    {
        SourceRules.KeyVariableProblem(name).ShouldNotBeNullOrWhiteSpace();
    }

    [Fact]
    public void Every_key_variable_of_the_subscription_guard_is_refused_as_the_key_of_a_source()
    {
        foreach (var name in SubscriptionGuard.KeyVariables)
        {
            SourceRules.KeyVariableProblem(name).ShouldNotBeNull(name);
        }

        SourceRules.KeyVariableProblem(new string('A', SourceRules.MaxKeyVariableLength)).ShouldBeNull();
        SourceRules.KeyVariableProblem(new string('A', SourceRules.MaxKeyVariableLength + 1)).ShouldNotBeNull();
    }

    [Fact]
    public void A_compatible_source_names_what_it_speaks()
    {
        SourceRules.ApisProblem([SourceApis.OpenAiChat]).ShouldBeNull();
        SourceRules.ApisProblem(All).ShouldBeNull();

        SourceRules.ApisProblem([]).ShouldNotBeNull();
        SourceRules.ApisProblem(["graphql"]).ShouldNotBeNull();
        SourceRules.ApisProblem([SourceApis.OpenAiChat, SourceApis.OpenAiChat]).ShouldNotBeNull();
    }

    [Fact]
    public void The_kind_compatible_has_no_fixed_languages_and_asks_only_its_model_list()
    {
        var kind = SourceCatalog.Find(SourceRules.CompatibleKind).ShouldNotBeNull();

        kind.Declared.ShouldBeTrue();
        kind.Apis.ShouldBeEmpty();
        kind.PathsOf("/api").ShouldBe(["/api/models"]);
        kind.PathsOf(null).ShouldBe(["/v1/models"]);
        SourceCatalog.All.Where(k => k.Id != SourceRules.CompatibleKind).ShouldAllBe(k => !k.Declared);
    }

    // ---- Bindung je CLI (N58 bis N63) -------------------------------------------------------------

    [Fact]
    public void N58_claude_code_gets_the_address_without_v1_and_only_the_name_of_the_key_variable()
    {
        var binding = Adapter("claude").Bind(Remote(), Model).ShouldNotBeNull();

        binding.Environment["ANTHROPIC_BASE_URL"].ShouldBe(Mammut);
        binding.Secrets.ShouldBe(new Dictionary<string, string> { [ClaudeAdapter.LoginVariable] = KeyName });

        // Kein Platzhalter neben dem Schlüssel: den Wert setzt erst der Dienst beim Start.
        binding.Environment.Keys.ShouldNotContain(ClaudeAdapter.LoginVariable);
        foreach (var name in ClaudeAdapter.ModelVariables)
        {
            binding.Environment[name].ShouldBe(Model);
        }

        Adapter("claude").Bind(Remote("/api/v1"), Model).ShouldNotBeNull()
            .Environment["ANTHROPIC_BASE_URL"].ShouldBe("https://api.mammut.example/api");
    }

    [Fact]
    public void N58_without_a_key_variable_claude_code_keeps_the_placeholder_login()
    {
        var binding = Adapter("claude").Bind(Remote(key: null), Model).ShouldNotBeNull();

        binding.Environment[ClaudeAdapter.LoginVariable].ShouldBe(ClaudeAdapter.SourceLogin);
        binding.Secrets.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("/api")]
    [InlineData("/")]
    [InlineData("/v1/anthropic")]
    public void N58_claude_code_cannot_bind_to_a_base_path_that_does_not_end_in_v1_and_says_why(string basePath)
    {
        var adapter = Adapter("claude");

        adapter.Bind(Remote(basePath), Model).ShouldBeNull();
        adapter.BindProblem(Remote(basePath)).ShouldNotBeNull().ShouldContain("/v1");
        adapter.BindProblem(Remote()).ShouldBeNull();
    }

    [Fact]
    public void N59_the_model_of_the_auto_mode_is_set_like_the_others()
    {
        ClaudeAdapter.ModelVariables.ShouldContain("CLAUDE_CODE_AUTO_MODE_MODEL");
    }

    [Fact]
    public void N60_codex_gets_address_with_base_path_and_the_name_of_the_key_variable()
    {
        var binding = Adapter("codex").Bind(Remote("/api/v1"), Model).ShouldNotBeNull();

        Holds(binding.Arguments, "-c", "model_providers.tirnanog.base_url='https://api.mammut.example/api/v1'").ShouldBeTrue();
        Holds(binding.Arguments, "-c", "model_providers.tirnanog.wire_api='responses'").ShouldBeTrue();
        Holds(binding.Arguments, "-c", $"model_providers.tirnanog.env_key='{KeyName}'").ShouldBeTrue();
        binding.Secrets.ShouldBeEmpty();

        var open = Adapter("codex").Bind(Remote(key: null), Model).ShouldNotBeNull();
        open.Arguments.ShouldAllBe(a => !a.Contains("env_key", StringComparison.Ordinal));
    }

    [Fact]
    public void Rule_25_a_cli_binds_only_to_a_source_that_speaks_its_language()
    {
        Adapter("codex").Bind(Remote(apis: [SourceApis.OpenAiChat]), Model).ShouldBeNull();
        Adapter("claude").Bind(Remote(apis: [SourceApis.OpenAiChat]), Model).ShouldBeNull();
        Adapter("opencode").Bind(Remote(apis: [SourceApis.OpenAiChat]), Model).ShouldNotBeNull();
        Adapter("opencode").Bind(Remote(apis: [SourceApis.Anthropic]), Model).ShouldBeNull();
        Adapter("agy").Bind(Remote(), Model).ShouldBeNull();
    }

    [Fact]
    public void N61_opencode_gets_address_with_base_path_and_reads_the_key_from_the_variable_itself()
    {
        var binding = Adapter("opencode").Bind(Remote("/api"), Model).ShouldNotBeNull();

        using var config = JsonDocument.Parse(binding.Environment[OpenCodeAdapter.ConfigVariable]!);
        var options = config.RootElement.GetProperty("provider").GetProperty("tirnanog").GetProperty("options");
        options.GetProperty("baseURL").GetString().ShouldBe("https://api.mammut.example/api");
        options.GetProperty("apiKey").GetString().ShouldBe($"{{env:{KeyName}}}");
        binding.Secrets.ShouldBeEmpty();

        var open = Adapter("opencode").Bind(Remote(key: null), Model).ShouldNotBeNull();
        using var plain = JsonDocument.Parse(open.Environment[OpenCodeAdapter.ConfigVariable]!);
        plain.RootElement.GetProperty("provider").GetProperty("tirnanog").GetProperty("options")
            .TryGetProperty("apiKey", out _).ShouldBeFalse();
    }

    [Fact]
    public void A_described_cli_names_the_variable_that_gets_the_key_and_keeps_its_placeholder_without_one()
    {
        const string Text = """
            { "schema": 1, "id": "beispiel", "name": "Beispiel-CLI", "program": "beispiel",
              "source": { "api": "openai-chat", "environment": { "BEISPIEL_ADRESSE": "{base}", "BEISPIEL_ZUGANG": "{key}" } } }
            """;
        var adapter = new DescribedAdapter(HarnessDescriptionRules.Parse(Text).Description.ShouldNotBeNull(), new FakeHost());

        var binding = adapter.Bind(Remote("/api"), Model).ShouldNotBeNull();
        binding.Environment["BEISPIEL_ADRESSE"].ShouldBe("https://api.mammut.example/api");
        binding.Environment.Keys.ShouldNotContain("BEISPIEL_ZUGANG");
        binding.Secrets.ShouldBe(new Dictionary<string, string> { ["BEISPIEL_ZUGANG"] = KeyName });

        var open = adapter.Bind(Remote("/api", key: null), Model).ShouldNotBeNull();
        open.Environment["BEISPIEL_ZUGANG"].ShouldBe(HarnessDescriptionRules.NoKey);
        open.Secrets.ShouldBeEmpty();
    }

    [Fact]
    public void N62_the_value_of_the_key_never_passes_through_an_adapter()
    {
        // Der Adapter könnte die Variable lesen – er tut es nicht: was er zurückgibt, nennt nur ihren Namen.
        var host = Machine();
        host.Variables[KeyName] = KeyValue;
        var profile = new Profile("eigenes", "Eigenes", "claude", Billing.Remote, true, null);

        foreach (var id in new[] { "claude", "codex", "opencode" })
        {
            var adapter = Adapter(id, host);
            var spec = adapter.BuildLaunch(new LaunchRequest(
                "01JE0000000000ABCDEFGHJKMN", "zufall", @"C:\projekt", profile with { HarnessId = id }, @"C:\daten", 80, 24,
                @"C:\hub\tirnanog.exe", Remote(), Model));

            var everything = string.Join(
                '\n',
                [
                    spec.ToString(), spec.Program, .. spec.Arguments, .. spec.Environment.Keys, .. spec.Environment.Values.Select(v => v ?? string.Empty),
                    .. spec.Notices, .. spec.Files.Select(f => f.ToString()), .. spec.Secrets.Keys, .. spec.Secrets.Values,
                    adapter.Bind(Remote(), Model)!.ToString(), Remote().ToString(),
                ]);
            everything.ShouldNotContain(KeyValue, Case.Sensitive, id);
            everything.ShouldContain(KeyName, Case.Sensitive, id);
        }

        host.Queries.ShouldAllBe(q => !q.Arguments.Contains(KeyValue, StringComparison.Ordinal));
    }

    // ---- Der Dienst: anlegen, führen, nicht fragen ------------------------------------------------

    [Fact]
    public async Task A_compatible_source_in_the_network_is_kept_as_named_and_never_asked()
    {
        await using var hub = new HubFixture();
        var client = await hub.ConnectAsync();

        var created = await client.AddSourceAsync(
            Compatible(apis: [SourceApis.OpenAiChat, SourceApis.Anthropic], toolCalls: false), Cancel);

        created.Id.ShouldBe("mammut");
        created.Kind.ShouldBe(SourceRules.CompatibleKind);
        created.Endpoint.ShouldBe(Mammut);
        created.BasePath.ShouldBe("/v1");
        created.Scope.ShouldBe(SourceScopes.Network);
        created.KeyVariable.ShouldBe(KeyName);
        created.Apis.ShouldBe([SourceApis.OpenAiChat, SourceApis.Anthropic]);
        created.ToolCalls.ShouldBeFalse();
        created.Program.ShouldBeNull();

        // Regel 20: fragen, auffrischen, Takt – der Hub schickt einer Quelle im Netz nichts.
        await client.RefreshSourcesAsync(null, Cancel);
        await client.RefreshSourcesAsync(created.Id, Cancel);
        hub.Time.Advance(TimeSpan.FromSeconds(60));
        var listed = (await client.ListSourcesAsync(Cancel)).ShouldHaveSingleItem();

        hub.Probe.Calls.ShouldBeEmpty();
        listed.State.ShouldBe(SourceState.Unknown);
        listed.StateDetail.ShouldBe("Im Netz: der Hub fragt nicht.");
        listed.Models.ShouldBeEmpty();
    }

    [Fact]
    public async Task Without_tool_calls_named_a_compatible_source_passes_them_through()
    {
        await using var hub = new HubFixture();
        var client = await hub.ConnectAsync();

        (await client.AddSourceAsync(Compatible(keyVariable: null), Cancel)).ToolCalls.ShouldBeTrue();
        (await client.ListSourcesAsync(Cancel)).ShouldHaveSingleItem().KeyVariable.ShouldBeNull();
    }

    [Fact]
    public async Task Add_refuses_what_breaks_rules_19_to_24_and_names_the_field()
    {
        await using var hub = new HubFixture();
        var client = await hub.ConnectAsync();
        var program = Path.Combine(hub.DataDir, "quelle.exe");
        await File.WriteAllTextAsync(program, string.Empty, Cancel);

        async Task RefusedAsync(SourceAddParams parameters, string field)
        {
            var error = await FailsAsync(() => client.AddSourceAsync(parameters, Cancel));
            error.Code.ShouldBe(ErrorCodes.SourceInvalid, parameters.ToString());
            error.Data!.Value.GetProperty("field").GetString().ShouldBe(field, parameters.ToString());
            error.Message.ShouldNotBeNullOrWhiteSpace();
        }

        await RefusedAsync(Compatible(endpoint: "http://api.mammut.example"), "endpoint");
        await RefusedAsync(Compatible(endpoint: "http://203.0.113.7:8080"), "endpoint");
        await RefusedAsync(Compatible(endpoint: "https://api.mammut.example/v1"), "endpoint");
        await RefusedAsync(Compatible(basePath: "api"), "basePath");
        await RefusedAsync(Compatible(basePath: "/v1?x=1"), "basePath");
        await RefusedAsync(Compatible(keyVariable: "mammut"), "keyVariable");
        await RefusedAsync(Compatible(keyVariable: "OPENAI_API_KEY"), "keyVariable");
        await RefusedAsync(Compatible(keyVariable: "ANTHROPIC_API_KEY"), "keyVariable");
        await RefusedAsync(Compatible(apis: []), "apis");
        await RefusedAsync(Compatible(apis: ["graphql"]), "apis");

        // Regel 24: eine Quelle im Netz hat kein Programm – auch nicht in einem privaten Netz.
        await RefusedAsync(Compatible(program: program), "program");
        await RefusedAsync(Compatible(endpoint: "http://192.168.1.20:8080", program: program), "program");

        // Bei den anderen Arten steht fest, was sie sprechen, und sie bleiben auf diesem Rechner.
        await RefusedAsync(new SourceAddParams("ollama", "Ollama", "http://127.0.0.1:11434", BasePath: "/api"), "basePath");
        await RefusedAsync(new SourceAddParams("ollama", "Ollama", "http://127.0.0.1:11434", KeyVariable: KeyName), "keyVariable");
        await RefusedAsync(new SourceAddParams("strata", "Strata", "http://127.0.0.1:18787", Apis: All), "apis");
        await RefusedAsync(new SourceAddParams("strata", "Strata", "http://127.0.0.1:18787", ToolCalls: true), "toolCalls");
        await RefusedAsync(new SourceAddParams("ollama", "Ollama", Mammut), "endpoint");
        await RefusedAsync(new SourceAddParams("llama-server", "Fern", "http://192.168.1.20:8080"), "endpoint");

        (await client.ListSourcesAsync(Cancel)).ShouldBeEmpty();
        hub.Probe.Calls.ShouldBeEmpty();
    }

    [Fact]
    public async Task Two_compatible_sources_share_an_address_only_under_different_base_paths()
    {
        await using var hub = new HubFixture();
        var client = await hub.ConnectAsync();
        await client.AddSourceAsync(Compatible(), Cancel);

        var same = await FailsAsync(() => client.AddSourceAsync(Compatible(name: "Zweite", basePath: "/v1/"), Cancel));
        same.Code.ShouldBe(ErrorCodes.SourceInvalid);
        same.Data!.Value.GetProperty("field").GetString().ShouldBe("endpoint");
        same.Message.ShouldContain("mammut");

        var other = await client.AddSourceAsync(Compatible(name: "Mammut Anthropic", basePath: "/anthropic/v1"), Cancel);
        other.BasePath.ShouldBe("/anthropic/v1");
        (await client.ListSourcesAsync(Cancel)).Count.ShouldBe(2);
    }

    [Fact]
    public async Task Rule_24_a_source_in_the_network_is_neither_started_nor_stopped()
    {
        await using var hub = new HubFixture();
        var client = await hub.ConnectAsync();
        var source = await client.AddSourceAsync(Compatible(), Cancel);

        foreach (var call in new Func<Task>[] { () => client.StartSourceAsync(source.Id, Cancel), () => client.StopSourceAsync(source.Id, Cancel) })
        {
            var refused = await FailsAsync(call);
            refused.Code.ShouldBe(ErrorCodes.SourceControl);
            refused.Message.ShouldBe("Eine Quelle im Netz startet und stoppt der Hub nicht.");
        }

        hub.Processes.Started.ShouldBeEmpty();
        hub.Processes.Terminated.ShouldBeEmpty();
        hub.Probe.Calls.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_compatible_source_on_this_machine_is_asked_for_its_model_list_and_any_answer_means_running()
    {
        const string Here = "http://127.0.0.1:3000";
        await using var hub = new HubFixture();
        var client = await hub.ConnectAsync();
        var source = await client.AddSourceAsync(Compatible(name: "Open WebUI", endpoint: Here, basePath: "/api"), Cancel);
        source.Scope.ShouldBe(SourceScopes.Machine);

        // Still: gestoppt.
        (await client.RefreshSourcesAsync(source.Id, Cancel)).ShouldHaveSingleItem().State.ShouldBe(SourceState.Stopped);

        // Eine Antwort ohne Liste – der Dienst fragt ohne Schlüssel, die Quelle will einen.
        hub.Probe.Answer(Here, "/api/models", 401, """{"detail":"Not authenticated"}""");
        var locked = (await client.RefreshSourcesAsync(source.Id, Cancel)).ShouldHaveSingleItem();
        locked.State.ShouldBe(SourceState.Running);
        locked.Models.ShouldBeEmpty();

        // Und mit Liste.
        hub.Probe.Answer(Here, "/api/models", 200, """{"object":"list","data":[{"id":"qwen3-coder-plus"},{"id":"llama4:70b"}]}""");
        var open = (await client.RefreshSourcesAsync(source.Id, Cancel)).ShouldHaveSingleItem();
        open.State.ShouldBe(SourceState.Running);
        open.Models.Select(m => m.Name).ShouldBe(["qwen3-coder-plus", "llama4:70b"]);

        hub.Probe.Calls.Distinct().ShouldBe([(Here, "/api/models")]);
    }

    [Fact]
    public async Task Update_changes_base_path_key_and_languages_and_a_new_address_moves_the_source_into_the_network()
    {
        const string Here = "http://127.0.0.1:3000";
        await using var hub = new HubFixture();
        var client = await hub.ConnectAsync();
        var source = await client.AddSourceAsync(Compatible(name: "Open WebUI", endpoint: Here, basePath: "/api"), Cancel);
        hub.Probe.Answer(Here, "/api/models", 200, """{"data":[{"id":"qwen3-coder-plus"}]}""");
        (await client.RefreshSourcesAsync(source.Id, Cancel)).ShouldHaveSingleItem().State.ShouldBe(SourceState.Running);

        var changed = await client.UpdateSourceAsync(
            new SourceUpdateParams(source.Id, BasePath: "/api/v1", KeyVariable: "OPENWEBUI_KEY", Apis: [SourceApis.OpenAiChat], ToolCalls: false),
            Cancel);
        changed.BasePath.ShouldBe("/api/v1");
        changed.KeyVariable.ShouldBe("OPENWEBUI_KEY");
        changed.Apis.ShouldBe([SourceApis.OpenAiChat]);
        changed.ToolCalls.ShouldBeFalse();
        changed.State.ShouldBe(SourceState.Unknown); // der alte Stand galt dem alten Pfad

        // Ein leerer Name nimmt den Schlüssel weg; was fehlt, bleibt.
        var open = await client.UpdateSourceAsync(new SourceUpdateParams(source.Id, KeyVariable: string.Empty), Cancel);
        open.KeyVariable.ShouldBeNull();
        open.BasePath.ShouldBe("/api/v1");

        var before = hub.Probe.Calls.Count;
        var moved = await client.UpdateSourceAsync(new SourceUpdateParams(source.Id, Endpoint: "http://192.168.1.20:3000"), Cancel);
        moved.Scope.ShouldBe(SourceScopes.Network);
        await client.RefreshSourcesAsync(null, Cancel);
        var listed = (await client.ListSourcesAsync(Cancel)).ShouldHaveSingleItem();
        listed.State.ShouldBe(SourceState.Unknown);
        listed.StateDetail.ShouldBe(SourceRules.NetworkDetail);
        listed.Models.ShouldBeEmpty();
        hub.Probe.Calls.Count.ShouldBe(before);

        var refused = await FailsAsync(() => client.UpdateSourceAsync(new SourceUpdateParams(source.Id, KeyVariable: "GEMINI_API_KEY"), Cancel));
        refused.Data!.Value.GetProperty("field").GetString().ShouldBe("keyVariable");
    }

    [Fact]
    public async Task A_compatible_source_survives_a_restart_with_what_the_user_named()
    {
        var dataDir = Directory.CreateTempSubdirectory("tirnanog-test-").FullName;
        try
        {
            await using (var first = new HubFixture(dataDir))
            {
                var client = await first.ConnectAsync();
                await client.AddSourceAsync(
                    Compatible(basePath: "/api", apis: [SourceApis.OpenAiChat], toolCalls: false), Cancel);
            }

            await using var second = new HubFixture(dataDir);
            var again = await second.ConnectAsync();
            var source = (await again.ListSourcesAsync(Cancel)).ShouldHaveSingleItem();

            source.Kind.ShouldBe(SourceRules.CompatibleKind);
            source.Endpoint.ShouldBe(Mammut);
            source.BasePath.ShouldBe("/api");
            source.Scope.ShouldBe(SourceScopes.Network);
            source.KeyVariable.ShouldBe(KeyName);
            source.Apis.ShouldBe([SourceApis.OpenAiChat]);
            source.ToolCalls.ShouldBeFalse();
            second.Probe.Calls.ShouldBeEmpty();
        }
        finally
        {
            try
            {
                Directory.Delete(dataDir, recursive: true);
            }
            catch (IOException)
            {
                // SQLite gibt die Datei unter Windows manchmal erst später frei.
            }
        }
    }

    // ---- Profile über eine Quelle im Netz ---------------------------------------------------------

    [Fact]
    public async Task Rules_21_and_22_a_profile_over_the_network_is_remote_and_takes_the_typed_model()
    {
        var host = Machine();
        host.Variables[KeyName] = KeyValue;
        await using var hub = new HubFixture(host: host);
        var client = await hub.ConnectAsync();
        await client.AddSourceAsync(Compatible(), Cancel);

        var profile = await client.CreateProfileAsync(new ProfileCreateParams("Claude über Mammut", "claude", "mammut", Model), Cancel);

        profile.Billing.ShouldBe(Billing.Remote);
        profile.Startable.ShouldBeTrue(profile.Reason);
        profile.Reason.ShouldBeNull();
        hub.Probe.Calls.ShouldBeEmpty();
    }

    [Fact]
    public async Task Rule_23_without_the_key_variable_set_the_profile_is_not_startable_and_says_which_variable()
    {
        var host = Machine();
        await using var hub = new HubFixture(host: host);
        var client = await hub.ConnectAsync();
        await client.AddSourceAsync(Compatible(), Cancel);

        var profile = await client.CreateProfileAsync(new ProfileCreateParams("Codex über Mammut", "codex", "mammut", Model), Cancel);
        profile.Startable.ShouldBeFalse();
        profile.Reason.ShouldNotBeNull().ShouldContain(KeyName);
        profile.Billing.ShouldBe(Billing.Remote);

        var refused = await FailsAsync(() => client.CreateSessionAsync(new SessionCreateParams(profile.Id, hub.DataDir, 80, 24), Cancel));
        refused.Code.ShouldBe(ErrorCodes.ProfileNotStartable);
        refused.Message.ShouldContain(KeyName);
        hub.Ptys.Started.ShouldBeEmpty();

        // Gesetzt: startbar. Gebraucht wird nur, dass sie gesetzt ist.
        host.Variables[KeyName] = KeyValue;
        (await client.ListProfilesAsync(Cancel)).Single(p => p.Id == profile.Id).Startable.ShouldBeTrue();
    }

    [Fact]
    public async Task N58_a_profile_whose_cli_cannot_use_the_base_path_says_why()
    {
        var host = Machine();
        host.Variables[KeyName] = KeyValue;
        await using var hub = new HubFixture(host: host);
        var client = await hub.ConnectAsync();
        await client.AddSourceAsync(Compatible(basePath: "/api"), Cancel);

        var claude = await client.CreateProfileAsync(new ProfileCreateParams("Claude", "claude", "mammut", Model), Cancel);
        claude.Startable.ShouldBeFalse();
        claude.Reason.ShouldNotBeNull().ShouldContain("/v1");
        claude.Reason.ShouldContain("/api");

        // OpenCode spricht denselben Grundpfad ohne Weiteres.
        var opencode = await client.CreateProfileAsync(new ProfileCreateParams("OpenCode", "opencode", "mammut", Model), Cancel);
        opencode.Startable.ShouldBeTrue(opencode.Reason);
    }

    [Fact]
    public async Task A_compatible_source_on_this_machine_without_a_model_list_takes_the_typed_model_once_it_answers()
    {
        const string Here = "http://127.0.0.1:3000";
        await using var hub = new HubFixture(host: Machine());
        var client = await hub.ConnectAsync();
        await client.AddSourceAsync(Compatible(name: "Open WebUI", endpoint: Here, basePath: "/api", keyVariable: null), Cancel);

        var profile = await client.CreateProfileAsync(new ProfileCreateParams("OpenCode lokal", "opencode", "open-webui", Model), Cancel);
        profile.Startable.ShouldBeFalse();
        profile.Reason.ShouldBe("Die Quelle Open WebUI läuft nicht.");
        profile.Billing.ShouldBe(Billing.Local);

        // Antwortet ohne Liste: der getippte Name gilt (Regel 21).
        hub.Probe.Answer(Here, "/api/models", 401, "{}");
        await client.RefreshSourcesAsync(null, Cancel);
        (await client.ListProfilesAsync(Cancel)).Single(p => p.Id == profile.Id).Startable.ShouldBeTrue();

        // Gibt sie eine Liste heraus, muss das Modell darin stehen – wie bei jeder Quelle auf diesem Rechner.
        hub.Probe.Answer(Here, "/api/models", 200, """{"data":[{"id":"anderes-modell"}]}""");
        await client.RefreshSourcesAsync(null, Cancel);
        var listed = (await client.ListProfilesAsync(Cancel)).Single(p => p.Id == profile.Id);
        listed.Startable.ShouldBeFalse();
        listed.Reason.ShouldBe($"Die Quelle Open WebUI führt das Modell {Model} nicht.");
    }

    // ---- Der Schlüssel beim Start einer Sitzung ---------------------------------------------------

    [Fact]
    public async Task Rule_23_the_value_reaches_only_the_environment_of_the_started_process()
    {
        var host = Machine();
        host.Variables[KeyName] = KeyValue;
        await using var hub = new HubFixture(host: host, recordSignals: true);
        var client = await hub.ConnectAsync();
        var source = await client.AddSourceAsync(Compatible(), Cancel);
        var profile = await client.CreateProfileAsync(new ProfileCreateParams("Claude über Mammut", "claude", "mammut", Model), Cancel);

        var session = await client.CreateSessionAsync(new SessionCreateParams(profile.Id, hub.DataDir, 80, 24), Cancel);

        // Claude Code braucht den Wert unter eigenem Namen: der Dienst setzt ihn für diesen einen Prozess.
        var start = hub.Ptys.Started.ShouldHaveSingleItem().Start;
        start.Environment[ClaudeAdapter.LoginVariable].ShouldBe(KeyValue);
        start.Environment["ANTHROPIC_BASE_URL"].ShouldBe(Mammut);
        start.Environment.Where(e => e.Key != ClaudeAdapter.LoginVariable)
            .ShouldAllBe(e => e.Value == null || !e.Value.Contains(KeyValue, StringComparison.Ordinal));
        start.Arguments.ShouldAllBe(a => !a.Contains(KeyValue, StringComparison.Ordinal));
        start.ToString().ShouldNotContain(KeyValue);

        // Keine Antwort, keine Mitteilung.
        string[] answers =
        [
            session.ToString(), profile.ToString(), source.ToString(),
            JsonSerializer.Serialize(session, ProtocolJson.Default.Session),
            .. (await client.ListSourcesAsync(Cancel)).Select(s => JsonSerializer.Serialize(s, ProtocolJson.Default.ModelSource)),
            .. (await client.ListProfilesAsync(Cancel)).Select(p => JsonSerializer.Serialize(p, ProtocolJson.Default.Profile)),
            .. (await client.ListSessionsAsync(true, Cancel)).Select(s => JsonSerializer.Serialize(s, ProtocolJson.Default.Session)),
        ];
        answers.ShouldAllBe(a => !a.Contains(KeyValue, StringComparison.Ordinal));
        hub.Notifications.All.ShouldAllBe(n => n.Params == null || !n.Params.Value.GetRawText().Contains(KeyValue, StringComparison.Ordinal));

        // Keine Ablage, kein Protokoll, keine Aufzeichnung, keine Startdatei: nichts unter dem Datenordner.
        FilesHolding(hub.DataDir, KeyValue).ShouldBeEmpty();
        FilesHolding(hub.DataDir, KeyName).ShouldNotBeEmpty(); // der Name steht in der Ablage – nur er
    }

    [Theory]
    [InlineData("codex")]
    [InlineData("opencode")]
    public async Task N62_a_cli_that_takes_the_name_gets_the_name_and_the_service_does_not_pass_the_value(string harnessId)
    {
        var host = Machine();
        host.Variables[KeyName] = KeyValue;
        await using var hub = new HubFixture(host: host, recordSignals: true);
        var client = await hub.ConnectAsync();
        await client.AddSourceAsync(Compatible(), Cancel);
        var profile = await client.CreateProfileAsync(new ProfileCreateParams("Über Mammut", harnessId, "mammut", Model), Cancel);

        await client.CreateSessionAsync(new SessionCreateParams(profile.Id, hub.DataDir, 80, 24), Cancel);

        var start = hub.Ptys.Started.ShouldHaveSingleItem().Start;
        string[] given = [.. start.Arguments, .. start.Environment.Values.Select(v => v ?? string.Empty)];
        given.ShouldAllBe(text => !text.Contains(KeyValue, StringComparison.Ordinal));
        given.ShouldContain(text => text.Contains(KeyName, StringComparison.Ordinal));
        start.Environment.GetValueOrDefault(ClaudeAdapter.LoginVariable).ShouldBeNull();
        hub.Notifications.All.ShouldAllBe(n => n.Params == null || !n.Params.Value.GetRawText().Contains(KeyValue, StringComparison.Ordinal));
        FilesHolding(hub.DataDir, KeyValue).ShouldBeEmpty();
    }

    [Fact]
    public async Task A_key_variable_that_vanishes_before_the_start_stops_the_session_with_a_reason_and_without_a_process()
    {
        var host = Machine();
        host.Variables[KeyName] = KeyValue;
        await using var hub = new HubFixture(host: host);
        var client = await hub.ConnectAsync();
        await client.AddSourceAsync(Compatible(), Cancel);
        var profile = await client.CreateProfileAsync(new ProfileCreateParams("Claude über Mammut", "claude", "mammut", Model), Cancel);

        host.Variables.Remove(KeyName);
        var refused = await FailsAsync(() => client.CreateSessionAsync(new SessionCreateParams(profile.Id, hub.DataDir, 80, 24), Cancel));

        refused.Code.ShouldBe(ErrorCodes.ProfileNotStartable);
        refused.Message.ShouldContain(KeyName);
        hub.Ptys.Started.ShouldBeEmpty();
    }

    // ---- HTTP geht nur an diesen Rechner ----------------------------------------------------------

    [Theory]
    [InlineData("https://api.mammut.example", "/v1/models")]
    [InlineData("https://203.0.113.7", "/v1/models")]
    [InlineData("http://192.168.1.20:3000", "/api/models")]
    [InlineData("http://10.0.0.5", "/v1/models")]
    [InlineData("http://100.64.0.1:3000", "/v1/models")]
    [InlineData("http://[fd00::1]:8080", "/v1/models")]
    public async Task The_one_class_that_talks_http_refuses_every_address_outside_this_machine(string endpoint, string path)
    {
        using var probe = new HttpSourceProbe();

        await Should.ThrowAsync<InvalidOperationException>(() => probe.GetAsync(endpoint, path, Cancel));
    }

    [Fact]
    public async Task On_this_machine_it_reads_the_model_list_under_the_base_path_with_get_and_without_a_key()
    {
        await using var server = new LoopbackServer().Answer("/api/models", 200, """{"data":[{"id":"qwen3-coder-plus"}]}""");
        using var probe = new HttpSourceProbe();

        var answer = await probe.GetAsync(server.Endpoint, "/api/models", Cancel);

        answer.ShouldNotBeNull().Status.ShouldBe(200);
        server.Requests.ShouldBe(["GET /api/models HTTP/1.1"]);
        var head = server.Heads.ShouldHaveSingleItem();
        head.ShouldNotContain("Authorization", Case.Insensitive);
        head.ShouldNotContain("api-key", Case.Insensitive);
    }

    [Theory]
    [InlineData("/api/chat/completions")]
    [InlineData("/api/v1/messages")]
    [InlineData("/api/responses")]
    [InlineData("/api/models/pull")]
    public async Task Under_another_base_path_it_still_asks_nothing_that_calls_a_model(string path)
    {
        await using var server = new LoopbackServer();
        using var probe = new HttpSourceProbe();

        await Should.ThrowAsync<InvalidOperationException>(() => probe.GetAsync(server.Endpoint, path, Cancel));
        server.Requests.ShouldBeEmpty();
    }
}
