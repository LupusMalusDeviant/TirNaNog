using TirNaNog.Adapters;
using TirNaNog.App.Model;
using TirNaNog.Core;
using TirNaNog.Protocol;
using TirNaNog.Tests.Support;

namespace TirNaNog.Tests;

/// <summary>
/// Tests für das Modell der Ansicht „Quellen" (Vertrag 0004, Oberfläche): der Stand der Quellen, wie Quellen
/// und Modelle heißen, was sich an einer Quelle tun lässt und was an einer Eingabe nicht taugt.
/// </summary>
public sealed class SourceBoardTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 9, 21, 0, 0, TimeSpan.Zero);

    private static readonly string[] AllApis = [SourceApis.Anthropic, SourceApis.OpenAiChat, SourceApis.OpenAiResponses];

    private static ModelSource Source(
        string id = "ollama",
        string kind = "ollama",
        string? name = null,
        SourceState state = SourceState.Running,
        bool managed = false,
        string? program = @"C:\Programme\Ollama\ollama.exe",
        string? version = "0.40.13",
        string? detail = null,
        bool toolCalls = true,
        IReadOnlyList<string>? apis = null,
        DateTimeOffset? checkedAt = null,
        params SourceModel[] models) =>
        new(id, kind, name ?? id, "http://127.0.0.1:11434", program, ["serve"], apis ?? AllApis, toolCalls, state, detail, version,
            managed, models, checkedAt ?? Now);

    private static SourceDraft Draft(
        string name = "Qwen lokal", string endpoint = "http://127.0.0.1:8080", string? program = null, params string[] arguments) =>
        new("llama-server", name, endpoint, program, arguments);

    // ---- Stand ------------------------------------------------------------------------------------

    [Fact]
    public void Sources_are_listed_by_name_and_do_not_jump_when_a_state_changes()
    {
        var board = new SourceBoard();
        board.Replace([Source("s", name: "Strata"), Source("o", name: "Ollama"), Source("q", name: "qwen lokal")]);

        board.Apply(Source("s", name: "Strata", state: SourceState.Failed));

        board.Ordered().Select(s => s.Name).ShouldBe(["Ollama", "qwen lokal", "Strata"]);
        board.Find("s")!.State.ShouldBe(SourceState.Failed);
        board.Count.ShouldBe(3);
    }

    [Fact]
    public void A_list_replaces_everything_and_a_removal_takes_one_away()
    {
        var board = new SourceBoard();
        board.Replace([Source("a"), Source("b")]);

        board.Replace([Source("b"), Source("c")]);
        board.Remove("b");

        board.Ordered().Select(s => s.Id).ShouldBe(["c"]);
        board.Find("a").ShouldBeNull();
        board.Find(null).ShouldBeNull();
    }

    [Fact]
    public void A_change_never_makes_the_last_question_look_older()
    {
        // source.changed kommt nur bei einer Änderung und kann einen älteren Zeitpunkt tragen als die Liste.
        var board = new SourceBoard();
        board.Replace([Source(checkedAt: Now)]);

        board.Apply(Source(state: SourceState.Stopped, checkedAt: Now.AddSeconds(-30)));
        board.Find("ollama")!.CheckedAt.ShouldBe(Now);
        board.Find("ollama")!.State.ShouldBe(SourceState.Stopped);

        board.Apply(Source(checkedAt: Now.AddSeconds(15)));
        board.Find("ollama")!.CheckedAt.ShouldBe(Now.AddSeconds(15));
    }

    [Fact]
    public void The_selection_stays_while_the_source_exists_and_falls_to_the_first_otherwise()
    {
        var board = new SourceBoard();
        board.Selection("x").ShouldBeNull();

        board.Replace([Source("b", name: "B"), Source("a", name: "A")]);

        board.Selection("b").ShouldBe("b");
        board.Selection("weg").ShouldBe("a");
        board.Selection(null).ShouldBe("a");
    }

    // ---- Benennungen ------------------------------------------------------------------------------

    [Fact]
    public void The_kinds_are_the_ones_the_service_knows()
    {
        // Die Oberfläche kennt die Adapter nicht und führt Namen und übliche Adresse selbst; hier fiele auf, wenn sie abweichen.
        SourceText.Kinds.Select(k => (k.Id, k.Name)).ShouldBe(SourceCatalog.All.Select(k => (k.Id, k.Name)));
        SourceText.Kinds[^1].Id.ShouldBe(SourceRules.CompatibleKind);
        SourceText.Kinds[^1].DefaultEndpoint.ShouldBeEmpty();
        SourceText.Kinds.Single(k => k.Id == OllamaSource.KindId).DefaultEndpoint.ShouldBe(OllamaSource.DefaultEndpoint);
        foreach (var kind in SourceText.Kinds.Where(k => k.DefaultEndpoint.Length > 0))
        {
            SourceRules.NormalizeEndpoint(kind.DefaultEndpoint, out _).ShouldBe(kind.DefaultEndpoint);
        }

        SourceText.KindName("llama-server").ShouldBe("llama-server");
        SourceText.KindName("neu-im-dienst").ShouldBe("neu-im-dienst");
    }

    [Theory]
    [InlineData(SourceState.Running, "läuft", Tone.Done)]
    [InlineData(SourceState.Starting, "startet", Tone.Working)]
    [InlineData(SourceState.Stopped, "gestoppt", Tone.Idle)]
    [InlineData(SourceState.Failed, "gescheitert", Tone.Failed)]
    [InlineData(SourceState.Unknown, "noch nicht gefragt", Tone.Idle)]
    public void Each_state_has_its_word_and_its_colour(SourceState state, string word, Tone tone)
    {
        SourceText.State(state).ShouldBe(word);
        SourceText.ToneOf(state).ShouldBe(tone);
    }

    [Fact]
    public void The_line_in_the_list_names_kind_version_models_and_what_is_missing()
    {
        var models = new[] { new SourceModel("a", false, false, 1), new SourceModel("b", false, true, null) };

        SourceText.ListLine(Source(models: models)).ShouldBe("Ollama 0.40.13 · 2 Modelle");
        SourceText.ListLine(Source(models: models[..1])).ShouldBe("Ollama 0.40.13 · 1 Modell");
        SourceText.ListLine(Source()).ShouldBe("Ollama 0.40.13 · kein Modell");
        SourceText.ListLine(Source(kind: "llama-server", state: SourceState.Stopped, version: null)).ShouldBe("llama-server");
        SourceText.ListLine(Source(kind: "strata", state: SourceState.Failed, version: null, toolCalls: false))
            .ShouldBe("Strata · ohne Werkzeugaufrufe");
    }

    [Theory]
    [InlineData(null, "–")]
    [InlineData(0L, "–")]
    [InlineData(308L, "unter 1 MB")]
    [InlineData(640_400_000L, "640 MB")]
    [InlineData(1_000_000_000L, "1,0 GB")]
    [InlineData(18_556_000_000L, "18,6 GB")]
    public void A_size_reads_the_way_one_says_it(long? bytes, string text)
    {
        SourceText.Size(bytes).ShouldBe(text);
    }

    [Fact]
    public void The_table_shows_local_models_first_and_says_where_each_one_runs()
    {
        var source = Source(models:
        [
            new SourceModel("kimi-k3:cloud", false, true, 308),
            new SourceModel("qwen3-coder:30b", true, false, 18_556_000_000),
            new SourceModel("deepseek-v4-pro:cloud", false, true, 344),
            new SourceModel("gemma3:4b", false, false, 3_300_000_000),
        ]);

        var lines = SourceText.Models(source);

        lines.Select(l => l.Name).ShouldBe(["gemma3:4b", "qwen3-coder:30b", "deepseek-v4-pro:cloud", "kimi-k3:cloud"]);
        lines[1].ShouldBe(new ModelLine("qwen3-coder:30b", "auf diesem Rechner", false, "geladen", true, "18,6 GB"));
        lines[0].Memory.ShouldBe("–");

        // E4: ein weitergereichtes Modell rechnet nicht hier; die 308 Bytes sind nur der Verweis.
        lines[3].ShouldBe(new ModelLine("kimi-k3:cloud", "über Ollama im Netz", true, "–", false, "–"));
        lines[1].Spoken.ShouldBe("qwen3-coder:30b, auf diesem Rechner, geladen");
        SourceText.NoModels(source).ShouldBeNull();
    }

    [Fact]
    public void An_empty_table_says_why()
    {
        SourceText.NoModels(Source()).ShouldBe("Die Quelle läuft und nennt kein Modell.");
        SourceText.NoModels(Source(state: SourceState.Stopped)).ShouldBe("Modelle nennt die Quelle erst, wenn sie läuft.");
    }

    [Fact]
    public void Each_cli_is_usable_only_with_the_language_it_needs()
    {
        // Vertrag 0004, Bindung je CLI: Claude Code anthropic, Codex openai-responses, OpenCode openai-chat, AGY keine.
        var all = SourceText.UsableWith(Source());
        var strata = SourceText.UsableWith(Source(kind: "strata", apis: SourceCatalog.Find("strata")!.Apis, toolCalls: false));

        all.Select(l => (l.Cli, l.Usable)).ShouldBe([("Claude Code", true), ("Codex", true), ("OpenCode", true), ("AGY", false)]);
        all[0].Text.ShouldBe("spricht Anthropic Messages");
        all[3].Text.ShouldBe("lässt sich an keine lokale Quelle binden");
        strata.Select(l => (l.Cli, l.Usable)).ShouldBe([("Claude Code", true), ("Codex", false), ("OpenCode", true), ("AGY", false)]);
        strata[1].Text.ShouldBe("braucht OpenAI Responses; das spricht diese Quelle nicht");
        strata[1].Spoken.ShouldBe("Codex: braucht OpenAI Responses; das spricht diese Quelle nicht");
    }

    // ---- Handgriffe -------------------------------------------------------------------------------

    [Fact]
    public void A_running_source_the_hub_did_not_start_can_be_neither_started_nor_stopped()
    {
        // E2 a.
        var actions = SourceText.Actions(Source());

        actions.CanStart.ShouldBeFalse();
        actions.CanStop.ShouldBeFalse();
        actions.CanRemove.ShouldBeTrue();
        actions.CanChangeStart.ShouldBeTrue();
        actions.Why.ShouldBe("Stoppen geht nur bei Quellen, die der Hub gestartet hat.");
    }

    [Theory]
    [InlineData(SourceState.Starting)]
    [InlineData(SourceState.Running)]
    [InlineData(SourceState.Failed)]
    public void A_source_the_hub_started_can_be_stopped_and_is_otherwise_locked(SourceState state)
    {
        // N18: erst stoppen, dann ändern oder entfernen. Auch eine gescheiterte kann noch einen Prozess haben.
        var actions = SourceText.Actions(Source(state: state, managed: true));

        actions.CanStop.ShouldBeTrue();
        actions.CanRemove.ShouldBeFalse();
        actions.CanChangeStart.ShouldBeFalse();
        actions.CanStart.ShouldBe(state == SourceState.Failed);
        actions.Why!.ShouldStartWith("Der Hub hat diese Quelle gestartet");
    }

    [Theory]
    [InlineData(SourceState.Stopped)]
    [InlineData(SourceState.Failed)]
    [InlineData(SourceState.Unknown)]
    public void A_source_at_rest_with_a_program_can_be_started(SourceState state)
    {
        var actions = SourceText.Actions(Source(state: state));

        actions.CanStart.ShouldBeTrue();
        actions.CanStop.ShouldBeFalse();
        actions.CanRemove.ShouldBeTrue();
        actions.Why.ShouldBeNull();
    }

    [Fact]
    public void Without_a_program_the_hub_only_shows_the_source()
    {
        var actions = SourceText.Actions(Source(state: SourceState.Stopped, program: null));

        actions.CanStart.ShouldBeFalse();
        actions.Why.ShouldBe("Kein Programm eingetragen: der Hub zeigt die Quelle, kann sie aber nicht starten.");
        SourceText.CommandLine(Source(program: null)).ShouldBeNull();
    }

    [Fact]
    public void The_command_line_quotes_what_carries_a_space()
    {
        var source = Source(program: @"C:\Program Files\llama\llama-server.exe") with { Arguments = ["-m", @"D:\Modelle\qwen 30b.gguf", "--port", "8080"] };

        SourceText.CommandLine(source)
            .ShouldBe("\"C:\\Program Files\\llama\\llama-server.exe\" -m \"D:\\Modelle\\qwen 30b.gguf\" --port 8080");
    }

    [Fact]
    public void The_time_of_the_last_question_reads_the_way_one_says_it()
    {
        SourceText.Asked(null, Now).ShouldBe("Noch nicht gefragt.");
        SourceText.Asked(Now, Now).ShouldBe("Zuletzt gefragt gerade eben.");
        SourceText.Asked(Now.AddSeconds(-6), Now).ShouldBe("Zuletzt gefragt vor 6 s.");
        SourceText.Asked(Now.AddMinutes(-12), Now).ShouldBe("Zuletzt gefragt vor 12 min.");

        // Die Uhr des Dienstes kann einen Hauch vorgehen.
        SourceText.Asked(Now.AddSeconds(1), Now).ShouldBe("Zuletzt gefragt gerade eben.");
    }

    // ---- Eingabe ----------------------------------------------------------------------------------

    [Fact]
    public void Arguments_are_one_per_line_so_that_one_may_carry_spaces()
    {
        var arguments = SourceText.ParseArguments("-m\r\n  D:\\Modelle\\qwen 30b.gguf  \n\n--port\n8080\n");

        arguments.ShouldBe(["-m", @"D:\Modelle\qwen 30b.gguf", "--port", "8080"]);
        SourceText.ParseArguments(null).ShouldBeEmpty();
        SourceText.ParseArguments("  \n ").ShouldBeEmpty();
        SourceText.ParseArguments(SourceText.ArgumentsText(arguments)).ShouldBe(arguments);
    }

    [Fact]
    public void A_complete_input_may_go_to_the_service()
    {
        SourceText.Problem(Draft()).ShouldBeNull();
        SourceText.Problem(Draft(program: @"C:\llama\llama-server.exe", arguments: ["-m", "x.gguf"])).ShouldBeNull();
    }

    [Fact]
    public void An_input_says_what_is_wrong_before_it_leaves()
    {
        SourceText.Problem(Draft(name: "  ")).ShouldBe("Der Name fehlt.");
        SourceText.Problem(Draft(endpoint: "http://192.168.1.20:8080"))!.ShouldContain("127.0.0.1");
        SourceText.Problem(Draft(endpoint: "http://127.0.0.1"))!.ShouldContain("Port");
        SourceText.Problem(Draft(endpoint: "https://127.0.0.1:8080"))!.ShouldContain("nur http");
        SourceText.Problem(Draft(arguments: ["--port", "8080"]))!.ShouldStartWith("Argumente ohne Programm");
    }

    // ---- Die Art „kompatibel" und Quellen im Netz (Vertrag 0008, Teil C) ----------------------------

    private static ModelSource Compatible(
        string endpoint = "https://api.mammut.example",
        string? basePath = "/v1",
        string? keyVariable = "MAMMUT_SCHLUESSEL",
        SourceState state = SourceState.Unknown,
        IReadOnlyList<string>? apis = null,
        params SourceModel[] models) =>
        new("mammut", SourceRules.CompatibleKind, "Mammut", endpoint, null, [], apis ?? [SourceApis.OpenAiChat, SourceApis.Anthropic], true, state,
            null, null, false, models, null)
        {
            BasePath = basePath,
            KeyVariable = keyVariable,

            // Woher der Schlüssel kommt, rechnet der Dienst aus (Vertrag 0009, Regel 6); hier ist nie einer gespeichert.
            Key = SecretRules.Origin(stored: false, keyVariable),
            Scope = SourceRules.ScopeOf(endpoint),
        };

    private static SourceDraft CompatibleDraft(
        string endpoint = "https://api.mammut.example",
        string? basePath = null,
        string? keyVariable = null,
        IReadOnlyList<string>? apis = null,
        string? program = null,
        bool toolCalls = true) =>
        new(SourceRules.CompatibleKind, "Mammut", endpoint, program, [], basePath, keyVariable, apis ?? [SourceApis.OpenAiChat], toolCalls);

    [Fact]
    public void A_source_in_the_network_is_never_called_not_yet_asked()
    {
        var network = Compatible();
        var here = Compatible("http://127.0.0.1:3000", state: SourceState.Running);

        SourceText.IsNetwork(network).ShouldBeTrue();
        SourceText.State(network).ShouldBe("im Netz");
        SourceText.IsNetwork(here).ShouldBeFalse();
        SourceText.State(here).ShouldBe("läuft");
        SourceText.NoModels(network).ShouldBe("Im Netz fragt der Hub nicht nach Modellen. Den Namen des Modells trägst du im Profil ein.");
        SourceText.NoModels(here).ShouldBe("Die Quelle antwortet und nennt dem Hub kein Modell. Den Namen des Modells trägst du im Profil ein.");
    }

    [Fact]
    public void The_hub_neither_starts_nor_stops_a_source_in_the_network()
    {
        var actions = SourceText.Actions(Compatible());

        actions.CanStart.ShouldBeFalse();
        actions.CanStop.ShouldBeFalse();
        actions.CanRemove.ShouldBeTrue();
        actions.CanChangeStart.ShouldBeTrue();
        actions.Why.ShouldBe("Eine Quelle im Netz startet und stoppt der Hub nicht.");
    }

    [Fact]
    public void The_connection_names_where_calls_go_and_the_variable_but_never_a_key()
    {
        var lines = SourceText.Connection(Compatible(basePath: "/api/v1"));

        lines.Select(l => l.Key).ShouldBe(["Liegt", "Aufrufe an", "Sprachen", "Schlüssel"]);
        lines[0].Value.ShouldStartWith("im Netz: der Hub schickt dieser Quelle keine Anfrage");
        lines[1].ShouldBe(new FactLine("Aufrufe an", "https://api.mammut.example/api/v1", Mono: true));
        lines[2].Value.ShouldBe("OpenAI Chat, Anthropic Messages");

        // Der Stand des Schlüssels heißt hier wie im Dialog der Quelle (Vertrag 0009, „Oberfläche").
        lines[3].Value.ShouldBe("aus der Variable MAMMUT_SCHLUESSEL");
        SourceText.Connection(Compatible("http://127.0.0.1:3000", keyVariable: null))[0].Value
            .ShouldStartWith("auf diesem Rechner: der Hub fragt nur ihre Liste der Modelle");
        SourceText.Connection(Compatible(keyVariable: null))[3].Value.ShouldBe("kein Schlüssel");
        SourceText.Connection(Compatible(keyVariable: null) with { Key = SourceKeyOrigin.Store, KeyProblem = SecretRules.LockedProblem })[3].Value
            .ShouldBe("Speicher ist zu");
        SourceText.Connection(Source()).ShouldBeEmpty();
    }

    [Fact]
    public void Claude_code_needs_a_base_path_that_ends_in_v1()
    {
        // Dieselbe Regel wie in der Bindung des Adapters (N61); die Oberfläche kennt die Adapter nicht.
        var plain = SourceText.UsableWith(Compatible(basePath: "/api"));
        var nested = SourceText.UsableWith(Compatible(basePath: "/api/v1"));

        plain[0].ShouldBe(new UseLine("Claude Code", "hängt /v1/messages selbst an: der Grundpfad muss auf /v1 enden, er ist /api", false));
        nested[0].Usable.ShouldBeTrue();
        plain[2].Usable.ShouldBeTrue();
        plain[3].Text.ShouldBe("lässt sich an keine Quelle binden");
        foreach (var basePath in new[] { "/api", "/api/v1", "/v1", "/", "/v1beta" })
        {
            var info = new SourceInfo(SourceRules.CompatibleKind, new Uri("https://api.mammut.example"), [SourceApis.Anthropic], basePath);
            (SourceText.BasePathBlock(Compatible(basePath: basePath), SourceApis.Anthropic) is null)
                .ShouldBe(new ClaudeAdapter(new FakeHost()).BindProblem(info) is null, basePath);
        }
    }

    [Fact]
    public void A_compatible_input_is_checked_with_the_rules_of_the_service()
    {
        SourceText.Problem(CompatibleDraft()).ShouldBeNull();
        SourceText.Problem(CompatibleDraft("http://127.0.0.1:3000", program: @"C:\x\server.exe")).ShouldBeNull();
        SourceText.Problem(CompatibleDraft("http://api.mammut.example"))!.ShouldContain("https");
        SourceText.Problem(CompatibleDraft("https://api.mammut.example/v1"))!.ShouldContain("Grundpfad");
        SourceText.Problem(CompatibleDraft(basePath: "v1"))!.ShouldContain("Schrägstrich");
        SourceText.Problem(CompatibleDraft(apis: [])).ShouldBe("Wähle mindestens eine Sprache: der Hub rät nicht, was die Quelle spricht.");
        SourceText.Problem(CompatibleDraft(keyVariable: "klein"))!.ShouldContain("Großbuchstaben");
        SourceText.Problem(CompatibleDraft(keyVariable: "TIRNANOG_X"))!.ShouldContain("TIRNANOG_");
        SourceText.Problem(CompatibleDraft(program: @"C:\x\server.exe")).ShouldBe("Eine Quelle im Netz hat kein Programm: der Hub startet sie nicht.");
    }

    [Fact]
    public void A_new_compatible_source_carries_its_fields_and_the_other_kinds_none_of_them()
    {
        var compatible = SourceText.Create(CompatibleDraft(keyVariable: "MAMMUT_SCHLUESSEL", apis: [SourceApis.OpenAiChat], toolCalls: false));
        var plain = SourceText.Create(Draft());

        compatible.Kind.ShouldBe("compatible");
        compatible.BasePath.ShouldBeNull();
        compatible.KeyVariable.ShouldBe("MAMMUT_SCHLUESSEL");
        compatible.Apis.ShouldBe([SourceApis.OpenAiChat]);
        compatible.ToolCalls.ShouldBe(false);
        SourceText.Create(CompatibleDraft(basePath: "/api/v1")).BasePath.ShouldBe("/api/v1");
        plain.BasePath.ShouldBeNull();
        plain.KeyVariable.ShouldBeNull();
        plain.Apis.ShouldBeNull();
        plain.ToolCalls.ShouldBeNull();
    }

    [Fact]
    public void Only_what_changed_goes_to_the_service()
    {
        var source = Compatible();
        var same = new SourceDraft(
            source.Kind, source.Name, source.Endpoint, null, [], "/v1", "MAMMUT_SCHLUESSEL", [SourceApis.Anthropic, SourceApis.OpenAiChat], true);

        SourceText.Changes(source, same).ShouldBe(new SourceUpdateParams("mammut"));
        SourceText.Changes(source, same with { BasePath = null }).BasePath.ShouldBeNull();
        SourceText.Changes(source, same with { BasePath = "/api/v1" }).BasePath.ShouldBe("/api/v1");

        // Eine leere Variable heißt „ohne Schlüssel"; fehlt das Feld, bleibt sie, wie sie ist.
        SourceText.Changes(source, same with { KeyVariable = null }).KeyVariable.ShouldBe(string.Empty);
        SourceText.Changes(source, same with { KeyVariable = "ANDERE" }).KeyVariable.ShouldBe("ANDERE");
        SourceText.Changes(source, same with { Apis = [SourceApis.OpenAiChat] }).Apis.ShouldBe([SourceApis.OpenAiChat]);
        SourceText.Changes(source, same with { ToolCalls = false }).ToolCalls.ShouldBe(false);
        SourceText.Changes(source, same with { Name = "Mammut 2" }).ShouldBe(new SourceUpdateParams("mammut", Name: "Mammut 2"));
    }

    [Fact]
    public void A_change_to_another_kind_never_carries_the_fields_of_compatible()
    {
        var changes = SourceText.Changes(Source(), new SourceDraft("ollama", "Ollama 2", "http://127.0.0.1:11434", null, []));

        changes.Name.ShouldBe("Ollama 2");
        changes.Program.ShouldBe(string.Empty);
        changes.BasePath.ShouldBeNull();
        changes.KeyVariable.ShouldBeNull();
        changes.Apis.ShouldBeNull();
        changes.ToolCalls.ShouldBeNull();
    }

    [Fact]
    public void An_argument_that_carries_a_credential_never_leaves_the_dialog()
    {
        // Der Hub speichert keine Zugangsdaten (N17); der Dienst lehnt es ebenfalls ab.
        var problem = SourceText.Problem(Draft(program: @"C:\llama\llama-server.exe", arguments: ["--api-key", "geheim"]));

        problem.ShouldNotBeNull();
        problem.ShouldContain("--api-key");
        problem.ShouldNotContain("geheim");
    }
}
