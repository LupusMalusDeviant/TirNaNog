using TirNaNog.Adapters;
using TirNaNog.Core;
using TirNaNog.Tests.Support;

namespace TirNaNog.Tests;

/// <summary>
/// Tests für die Regeln der Modell-Quellen ohne Ein- und Ausgabe (Vertrag 0004): Adressen (Regel 12), die
/// Beschreibung je Art (Regel 13, B1, B7) und die Deutung ihrer Antworten.
/// </summary>
public sealed class SourceRulesTests
{
    private static Dictionary<string, SourceAnswer> Answers(params (string Path, int Status, string Body)[] answers) =>
        answers.ToDictionary(a => a.Path, a => new SourceAnswer(a.Status, a.Body), StringComparer.Ordinal);

    [Theory]
    [InlineData("http://127.0.0.1:11434", "http://127.0.0.1:11434")]
    [InlineData(" http://localhost:8080/ ", "http://localhost:8080")]
    [InlineData("HTTP://LOCALHOST:8080", "http://localhost:8080")]
    [InlineData("http://[::1]:9000", "http://[::1]:9000")]
    public void A_local_http_address_with_a_port_is_accepted_and_brought_into_one_form(string given, string expected)
    {
        SourceRules.NormalizeEndpoint(given, out var problem).ShouldBe(expected);
        problem.ShouldBeNull();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("127.0.0.1:11434")]
    [InlineData("https://127.0.0.1:11434")]
    [InlineData("http://192.168.1.20:11434")]
    [InlineData("http://ollama.com:80")]
    [InlineData("http://127.0.0.1.example.com:11434")]
    [InlineData("http://127.0.0.2:11434")]
    [InlineData("http://0.0.0.0:11434")]
    [InlineData("http://127.0.0.1")]
    [InlineData("http://localhost")]
    [InlineData("http://127.0.0.1:11434/v1")]
    [InlineData("http://127.0.0.1:11434/?x=1")]
    [InlineData("http://nutzer:geheim@127.0.0.1:11434")]
    [InlineData("file:///C:/modelle")]
    public void Everything_else_is_refused_with_a_reason(string? given)
    {
        SourceRules.NormalizeEndpoint(given, out var problem).ShouldBeNull();
        problem.ShouldNotBeNullOrWhiteSpace();
    }

    [Fact]
    public void The_port_of_a_checked_address_is_read_from_it()
    {
        SourceRules.Port("http://127.0.0.1:11434").ShouldBe(11434);
    }

    [Theory]
    [InlineData("--api-key", "--api-key")]
    [InlineData("--api-key=abc", "--api-key")]
    [InlineData("--api_key", "--api_key")]
    [InlineData("--api-key-file", "--api-key-file")]
    [InlineData("--hf-token", "--hf-token")]
    [InlineData("-token", "-token")]
    [InlineData("--Password=x", "--Password")]
    [InlineData("--password wert in einer zeile", "--password")]
    [InlineData("--api-key\twert", "--api-key")]
    [InlineData("--hf-token  wert", "--hf-token")]
    public void An_argument_that_carries_a_credential_is_found(string argument, string expected)
    {
        SourceRules.FindSecretArgument(["--port", "8080", argument, "wert"]).ShouldBe(expected);
    }

    [Fact]
    public void Ordinary_arguments_pass_even_when_they_sound_similar()
    {
        SourceRules.FindSecretArgument(
            ["serve", "-m", @"C:\modelle\token-key.gguf", "--port", "8080", "--max-tokens", "512", "--ssl-key-file", "x.pem", "--keep", "4"])
            .ShouldBeNull();
    }

    [Theory]
    [InlineData("Ollama", "ollama", "ollama")]
    [InlineData("Qwen auf der zweiten Karte", "llama-server", "qwen-auf-der-zweiten-karte")]
    [InlineData("!!!", "strata", "strata")]
    public void The_id_comes_from_the_name_and_falls_back_to_the_kind(string name, string kind, string expected)
    {
        SourceRules.Slug(name, kind).ShouldBe(expected);
    }

    [Fact]
    public void The_catalog_knows_its_kinds_with_exactly_the_paths_of_rule_13()
    {
        SourceCatalog.All.Select(k => k.Id).ShouldBe(["ollama", "llama-server", "strata", "compatible"]);

        // compatible hat keinen festen Pfad: seiner hängt am Grundpfad der Quelle (Vertrag 0008, Regel 20).
        SourceCatalog.Find("compatible")!.Paths.ShouldBeEmpty();
        SourceCatalog.Find("ollama")!.Paths.ShouldBe(["/api/version", "/api/tags", "/api/ps"]);
        SourceCatalog.Find("llama-server")!.Paths.ShouldBe(["/health", "/v1/models"]);
        SourceCatalog.Find("strata")!.Paths.ShouldBe(["/v1/models"]);
        SourceCatalog.Paths.ShouldBe(["/api/version", "/api/tags", "/api/ps", "/health", "/v1/models"], ignoreOrder: true);
        SourceCatalog.Find("gibts-nicht").ShouldBeNull();
    }

    [Fact]
    public void No_path_the_service_may_ask_is_a_path_that_calls_a_model()
    {
        // Abo-Schutz und Regel 13: gelesen wird nur Auskunft. Diese Pfade nähmen eine Eingabe für ein Modell.
        string[] generating = ["/api/generate", "/api/chat", "/api/embed", "/v1/chat/completions", "/v1/completions",
            "/v1/responses", "/v1/messages", "/v1/embeddings", "/completion"];

        SourceCatalog.Paths.Intersect(generating).ShouldBeEmpty();
    }

    [Fact]
    public void What_each_kind_speaks_is_fixed_and_strata_passes_no_tool_calls()
    {
        // B1 und B7.
        string[] all = [SourceApis.Anthropic, SourceApis.OpenAiChat, SourceApis.OpenAiResponses];
        SourceCatalog.Find("ollama")!.Apis.ShouldBe(all);
        SourceCatalog.Find("llama-server")!.Apis.ShouldBe(all);
        SourceCatalog.Find("strata")!.Apis.ShouldBe([SourceApis.Anthropic, SourceApis.OpenAiChat]);
        SourceCatalog.Find("ollama")!.ToolCalls.ShouldBeTrue();
        SourceCatalog.Find("llama-server")!.ToolCalls.ShouldBeTrue();
        SourceCatalog.Find("strata")!.ToolCalls.ShouldBeFalse();
    }

    [Fact]
    public void Ollama_gives_its_version_and_models_and_marks_loaded_and_remote_ones()
    {
        var reading = new OllamaSource().Read(Answers(
            ("/api/version", 200, """{"version":"0.40.13"}"""),
            ("/api/tags", 200, FakeSourceProbe.OllamaTags),
            ("/api/ps", 200, """{"models":[{"name":"qwen3-coder:30b","size":21000000000}]}""")));

        reading.Alive.ShouldBeTrue();
        reading.Ready.ShouldBeTrue();
        reading.Version.ShouldBe("0.40.13");
        reading.Models.ShouldBe(
        [
            new SourceModel("qwen3-coder:30b", Loaded: true, Remote: false, 18556700000),
            new SourceModel("kimi-k3:cloud", Loaded: false, Remote: true, 308),
        ]);
    }

    [Fact]
    public void Ollama_without_an_answer_on_its_first_path_is_silent()
    {
        var reading = new OllamaSource().Read(Answers(("/api/tags", 200, FakeSourceProbe.OllamaTags)));

        reading.ShouldBe(SourceReading.Silent);
    }

    [Fact]
    public void Ollama_that_answers_only_its_version_runs_with_no_models()
    {
        var reading = new OllamaSource().Read(Answers(("/api/version", 200, """{"version":"0.40.13"}""")));

        reading.Ready.ShouldBeTrue();
        reading.Models.ShouldBeEmpty();
    }

    [Theory]
    [InlineData(200, "<html>Willkommen</html>")]
    [InlineData(200, "[1,2]")]
    [InlineData(404, "nicht gefunden")]
    public void Something_else_on_the_port_of_ollama_is_alive_but_not_ready(int status, string body)
    {
        var reading = new OllamaSource().Read(Answers(("/api/version", status, body)));

        reading.Alive.ShouldBeTrue();
        reading.Ready.ShouldBeFalse();
        reading.Loading.ShouldBeFalse();
        reading.Detail.ShouldBe("antwortet nicht wie Ollama");
    }

    [Fact]
    public void Broken_model_lists_cost_the_models_and_not_the_state()
    {
        var reading = new OllamaSource().Read(Answers(
            ("/api/version", 200, """{"version":"0.40.13"}"""),
            ("/api/tags", 200, """{"models":"kaputt"}"""),
            ("/api/ps", 500, "Fehler")));

        reading.Ready.ShouldBeTrue();
        reading.Models.ShouldBeEmpty();
    }

    [Fact]
    public void Llama_server_is_ready_with_its_one_loaded_model()
    {
        var reading = new LlamaServerSource().Read(Answers(
            ("/health", 200, """{"status":"ok"}"""),
            ("/v1/models", 200, """{"object":"list","data":[{"id":"qwen3-coder-30b-q4.gguf","object":"model","meta":{"size":18556700000}}]}""")));

        reading.Ready.ShouldBeTrue();
        reading.Version.ShouldBeNull();
        reading.Models.ShouldBe([new SourceModel("qwen3-coder-30b-q4.gguf", Loaded: true, Remote: false, 18556700000)]);
    }

    [Fact]
    public void Llama_server_that_still_reads_its_model_is_loading()
    {
        var reading = new LlamaServerSource().Read(Answers(
            ("/health", 503, """{"error":{"code":503,"message":"Loading model","type":"unavailable_error"}}""")));

        reading.Alive.ShouldBeTrue();
        reading.Ready.ShouldBeFalse();
        reading.Loading.ShouldBeTrue();
        reading.Detail.ShouldBe("lädt das Modell");
    }

    [Fact]
    public void Llama_server_with_another_status_is_not_ready_and_says_which()
    {
        var reading = new LlamaServerSource().Read(Answers(("/health", 401, "")));

        reading.Ready.ShouldBeFalse();
        reading.Loading.ShouldBeFalse();
        reading.Detail.ShouldBe("antwortet auf /health mit 401");
        new LlamaServerSource().Read(Answers()).ShouldBe(SourceReading.Silent);
    }

    [Fact]
    public void Strata_lists_its_models_without_sizes_and_names_each_once()
    {
        var reading = new StrataSource().Read(Answers(
            ("/v1/models", 200, """{"object":"list","data":[{"id":"strata-lokal"},{"id":"strata-lokal"},{"kein":"id"},{"id":"strata-gross"}]}""")));

        reading.Ready.ShouldBeTrue();
        reading.Models.ShouldBe(
        [
            new SourceModel("strata-lokal", Loaded: false, Remote: false, null),
            new SourceModel("strata-gross", Loaded: false, Remote: false, null),
        ]);
        new StrataSource().Read(Answers(("/v1/models", 500, "kaputt"))).Detail.ShouldBe("antwortet auf /v1/models mit 500");
        new StrataSource().Read(Answers()).ShouldBe(SourceReading.Silent);
    }
}
