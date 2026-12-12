using TirNaNog.Adapters;
using TirNaNog.App.Model;
using TirNaNog.Core;
using TirNaNog.Tests.Support;

namespace TirNaNog.Tests;

/// <summary>
/// Tests für das Modell der Ansicht „Profile" (Vertrag 0004, Oberfläche, gewählte Variante A): der Stand der
/// Profile, wie sie heißen, was sich an einem tun lässt und was an einer Eingabe nicht taugt.
/// </summary>
public sealed class ProfileBoardTests
{
    private static readonly string[] AllApis = [SourceApis.Anthropic, SourceApis.OpenAiChat, SourceApis.OpenAiResponses];

    private static readonly Harness Claude = new("claude", "Claude Code", true, "2.1.340", @"C:\x\claude.exe", new(true, true, false));

    private static readonly Harness OpenCode = new("opencode", "OpenCode", true, "2.2.5", @"C:\x\opencode.exe", new(true, true, false));

    private static readonly Harness Agy = new("agy", "AGY", false, null, null, new(true, true, false));

    private static readonly Harness Shell = new("generic", "PowerShell", true, null, @"C:\x\pwsh.exe", new(false, false, false));

    private static Profile BuiltIn(string id, string name, string harnessId, Billing billing = Billing.Subscription) =>
        new(id, name, harnessId, billing, true, null) { BuiltIn = true };

    private static Profile Own(
        string name,
        string harnessId = "claude",
        string? sourceId = "ollama",
        string? model = "qwen3-coder:30b",
        Billing billing = Billing.Local,
        string? reason = null) =>
        new(ProfileRules.Slug(name), name, harnessId, billing, reason is null, reason) { SourceId = sourceId, Model = model };

    private static ModelSource Ollama(SourceState state = SourceState.Running, bool toolCalls = true, IReadOnlyList<string>? apis = null) => new(
        "ollama", "ollama", "Ollama", "http://127.0.0.1:11434", null, [], apis ?? AllApis, toolCalls, state, null, "0.40.13", false,
        state == SourceState.Running
            ? [new SourceModel("qwen3-coder:30b", Loaded: true, Remote: false, 18_600_000_000), new SourceModel("kimi-k3:cloud", Loaded: false, Remote: true, 400)]
            : [],
        DateTimeOffset.UnixEpoch);

    private static Session Running(string profileId, SessionState state = SessionState.Working) => new(
        "01JE0000000000000000000001", "Quellen anzeigen", profileId, "claude", null, @"C:\projekt", state,
        DateTimeOffset.UnixEpoch, null, StateSource.Process, false, 1, null, DateTimeOffset.UnixEpoch,
        DateTimeOffset.UnixEpoch, null, null);

    private static ProfileDraft Draft(
        string name = "Claude lokal",
        string harnessId = "claude",
        string? sourceId = "ollama",
        string? model = "qwen3-coder:30b",
        IReadOnlyList<string>? arguments = null,
        IReadOnlyDictionary<string, string?>? environment = null) =>
        new(name, harnessId, sourceId, model, arguments ?? [], environment ?? ProfileRules.NoEnvironment);

    // ---- Stand ------------------------------------------------------------------------------------

    [Fact]
    public void Own_profiles_are_listed_by_name_and_the_built_in_ones_as_the_service_names_them()
    {
        var board = new ProfileBoard();

        board.Replace(
        [
            BuiltIn("claude-abo", "Claude Code (Abo)", "claude"),
            BuiltIn("codex-abo", "Codex (Abo)", "codex"),
            BuiltIn("generic-shell", "PowerShell", "generic", Billing.Local),
            Own("zuletzt"),
            Own("Anfang"),
        ]);

        board.Own().Select(p => p.Name).ShouldBe(["Anfang", "zuletzt"]);
        board.BuiltIn().Select(p => p.Id).ShouldBe(["claude-abo", "codex-abo", "generic-shell"]);
        board.All().Select(p => p.Id).ShouldBe(["claude-abo", "codex-abo", "generic-shell", "anfang", "zuletzt"]);
        board.Count.ShouldBe(5);
    }

    [Fact]
    public void A_notice_adds_changes_or_removes_one_profile()
    {
        var board = new ProfileBoard();
        board.Replace([BuiltIn("claude-abo", "Claude Code (Abo)", "claude"), Own("Eins")]);

        board.Apply(Own("Zwei"));
        board.Apply(Own("Eins", reason: "Die Quelle Ollama läuft nicht."));
        board.Remove("zwei");
        board.Remove("gibt-es-nicht");

        board.Own().ShouldHaveSingleItem().Startable.ShouldBeFalse();
        board.Find("eins")!.Reason.ShouldBe("Die Quelle Ollama läuft nicht.");
        board.Find("zwei").ShouldBeNull();
        board.Find(null).ShouldBeNull();
    }

    [Fact]
    public void The_selection_stays_while_the_profile_exists_and_prefers_an_own_one_otherwise()
    {
        var board = new ProfileBoard();
        board.Selection(null).ShouldBeNull();
        board.Replace([BuiltIn("claude-abo", "Claude Code (Abo)", "claude")]);
        board.Selection(null).ShouldBe("claude-abo");

        board.Apply(Own("Eins"));

        board.Selection("claude-abo").ShouldBe("claude-abo");
        board.Selection("weg").ShouldBe("eins");
        board.Selection(null).ShouldBe("eins");
    }

    // ---- Benennungen ------------------------------------------------------------------------------

    [Fact]
    public void The_cli_table_says_what_the_adapters_of_the_service_say()
    {
        // Die Oberfläche kennt die Adapter nicht und führt Sprache und Modellschalter selbst; hier fiele auf, wenn sie abweichen.
        var adapters = AdapterCatalog.Create(new FakeHost());

        ProfileText.Clis.Select(c => c.Id).ShouldBe(adapters.Select(a => a.Id));
        foreach (var adapter in adapters)
        {
            var traits = ProfileText.Traits(adapter.Id);
            traits.Api.ShouldBe(adapter.SourceApi, adapter.Id);
            traits.ModelSwitch.ShouldBe(adapter.ModelArguments("x") is not null, adapter.Id);
            traits.Shell.ShouldBe(adapter.Id == AdapterCatalog.GenericId, adapter.Id);
            traits.OwnLogin.ShouldBe(AdapterCatalog.OwnLogin(adapter), adapter.Id);
        }

        ProfileText.Traits("neu-im-dienst").ShouldBe(new CliTraits("neu-im-dienst", null, false, false));
    }

    [Fact]
    public void A_profile_says_what_it_runs_on_and_names_the_source_that_passes_a_model_on()
    {
        ProfileText.Billing(BuiltIn("claude-abo", "Claude Code (Abo)", "claude"), null).ShouldBe("dein Abo");
        ProfileText.Billing(Own("Hier"), Ollama()).ShouldBe("lokal");
        ProfileText.Billing(Own("Netz", model: "kimi-k3:cloud", billing: Billing.Remote), Ollama()).ShouldBe("über Ollama ins Netz");
        ProfileText.Billing(Own("Netz", billing: Billing.Remote), null).ShouldBe("über die Quelle ins Netz");
        ProfileText.BillingKey(Billing.Subscription).ShouldBe("Abo");
        ProfileText.BillingKey(Billing.Local).ShouldBe("Lokal");
        ProfileText.BillingKey(Billing.Remote).ShouldBe("Netz");

        // Die eigene Anmeldung einer beschriebenen CLI sieht nie aus wie „lokal" (Vertrag 0008, Regel 6).
        ProfileText.BillingKey(Billing.Unknown).ShouldBe("Netz");
        ProfileText.BillingChip(Billing.Unknown).ShouldBe("eigen");
        ProfileText.BillingChip(Billing.Local).ShouldBe("lokal");
        ProfileText.BillingNote(Billing.Unknown).ShouldBe("läuft über die eigene Anmeldung der CLI");
        ProfileText.BillingNote(Billing.Subscription).ShouldBe("läuft über dein Abo");
    }

    [Fact]
    public void The_list_line_names_cli_source_and_model_or_the_reason_it_cannot_start()
    {
        ProfileText.ListLine(Own("Hier"), Claude, Ollama()).ShouldBe("Claude Code · Ollama · qwen3-coder:30b");
        ProfileText.ListLine(Own("Anders", sourceId: null, model: "opus", billing: Billing.Subscription), Claude, null)
            .ShouldBe("Claude Code · opus");
        ProfileText.ListLine(BuiltIn("claude-abo", "Claude Code (Abo)", "claude"), Claude, null).ShouldBe("Claude Code 2.1.340");
        ProfileText.ListLine(BuiltIn("generic-shell", "PowerShell", "generic", Billing.Local), Shell, null).ShouldBe("Terminal ohne CLI");
        ProfileText.ListLine(Own("Aus", reason: "Die Quelle Ollama läuft nicht."), Claude, Ollama(SourceState.Stopped))
            .ShouldBe("nicht startbar: Die Quelle Ollama läuft nicht.");
        ProfileText.ListLine(Own("Weg", sourceId: "fort"), null, null).ShouldBe("claude · fort · qwen3-coder:30b");
    }

    [Fact]
    public void The_cli_is_named_with_its_version_or_as_not_installed()
    {
        ProfileText.Cli(Own("x"), Claude).ShouldBe("Claude Code 2.1.340");
        ProfileText.Cli(Own("x", harnessId: "agy"), Agy).ShouldBe("AGY · nicht installiert");
        ProfileText.Cli(Own("x", harnessId: "generic"), Shell).ShouldBe("PowerShell");
        ProfileText.Cli(Own("x", harnessId: "fremd"), null).ShouldBe("fremd");
    }

    [Fact]
    public void A_disabled_cli_is_named_as_switched_off_and_not_as_missing()
    {
        // Eine abgeschaltete CLI meldet der Dienst als nicht installiert, weil er sie nicht sucht.
        var off = Claude with { Installed = false, Version = null, Path = null, Enabled = false };

        ProfileText.Cli(Own("x"), off).ShouldBe("Claude Code · abgeschaltet");
        ProfileText.Cli(Own("x", harnessId: "generic"), Shell with { Enabled = false }).ShouldBe("PowerShell · abgeschaltet");
        ProfileText.CliChoices([off, Agy]).ShouldBe(
        [
            new CliChoice("claude", "Claude Code", "abgeschaltet"),
            new CliChoice("agy", "AGY", "nicht installiert"),
        ]);
    }

    [Fact]
    public void A_cli_with_an_invalid_description_is_no_choice_for_a_profile()
    {
        var broken = new Harness("kaputt", "Kaputte CLI", false, null, null, new(false, false, false))
        {
            Origin = HarnessOrigin.Catalog,
            Problem = "launch.arguments: exec startet eine CLI ohne Terminal.",
        };

        ProfileText.CliChoices([Claude, broken]).Select(choice => choice.Id).ShouldBe(["claude"]);
    }

    [Fact]
    public void The_sentence_under_the_buttons_says_where_a_session_talks_to()
    {
        ProfileText.Why(BuiltIn("claude-abo", "Claude Code (Abo)", "claude"), null).ShouldStartWith("Läuft über dein Abo");
        ProfileText.Why(Own("Hier"), Ollama()).ShouldStartWith("Läuft ganz auf diesem Rechner: kein Abo, keine API.");
        ProfileText.Why(Own("Netz", billing: Billing.Remote), Ollama()).ShouldStartWith("Ollama reicht dieses Modell ins Netz weiter");
        ProfileText.Why(BuiltIn("generic-shell", "PowerShell", "generic", Billing.Local), null).ShouldStartWith("Ein Terminal ohne CLI");

        // Führt die Quelle das Modell gerade nicht, ist „lokal" nur die Annahme, nicht gesehen.
        ProfileText.Why(Own("Fehlt", model: "fehlt:1b"), Ollama()).ShouldStartWith("Gilt als lokal, solange die Quelle nichts anderes sagt");
        ProfileText.Why(Own("Aus"), Ollama(SourceState.Stopped)).ShouldStartWith("Gilt als lokal");

        // Was für jedes Profil gilt, steht bei jedem.
        foreach (var profile in new[] { Own("Hier"), BuiltIn("claude-abo", "Claude Code (Abo)", "claude") })
        {
            ProfileText.Why(profile, Ollama()).ShouldEndWith("Schlüsselvariablen entfernt der Hub bei jedem Profil aus der Sitzung.");
        }
    }

    [Fact]
    public void Runs_over_names_cli_source_model_and_language()
    {
        var lines = ProfileText.RunsOver(Own("Hier", harnessId: "opencode"), OpenCode, Ollama());

        lines.Select(l => (l.Key, l.Value)).ShouldBe(
        [
            ("CLI", "OpenCode 2.2.5"),
            ("Quelle", "Ollama · läuft · http://127.0.0.1:11434"),
            ("Modell", "qwen3-coder:30b · auf diesem Rechner · 18,6 GB"),
            ("Sprache", "OpenAI Chat"),
        ]);
    }

    [Fact]
    public void Runs_over_says_what_the_source_says_about_the_model_right_now()
    {
        ProfileText.ModelWithNote(Own("Netz", model: "kimi-k3:cloud"), Ollama()).ShouldBe("kimi-k3:cloud · über Ollama im Netz");
        ProfileText.ModelWithNote(Own("Fehlt", model: "fehlt:1b"), Ollama()).ShouldBe("fehlt:1b · führt die Quelle nicht");
        ProfileText.ModelWithNote(Own("Aus"), Ollama(SourceState.Stopped))
            .ShouldBe("qwen3-coder:30b · die Quelle nennt ihre Modelle erst, wenn sie läuft");
        ProfileText.ModelWithNote(Own("Weg"), null).ShouldBe("qwen3-coder:30b");
    }

    [Fact]
    public void Runs_over_warns_about_a_source_without_tool_calls_and_about_a_source_that_is_gone()
    {
        var strata = ProfileText.RunsOver(Own("Strata"), Claude, Ollama(toolCalls: false));
        var gone = ProfileText.RunsOver(Own("Weg", sourceId: "fort"), Claude, null);
        var agy = ProfileText.RunsOver(Own("AGY", harnessId: "agy"), Agy, Ollama());

        strata.Single(l => l.Key == "Werkzeuge").Value.ShouldContain("keine Werkzeugaufrufe");
        gone.Single(l => l.Key == "Quelle").Value.ShouldBe("fort · gibt es nicht mehr");
        agy.Single(l => l.Key == "Sprache").Value.ShouldContain("lässt sich an keine Quelle binden");
        ProfileText.RunsOver(Own("Hier"), Claude, Ollama()).ShouldAllBe(l => l.Key != "Werkzeuge");
    }

    [Fact]
    public void Without_a_source_runs_over_names_the_subscription_and_who_picks_the_model()
    {
        var abo = ProfileText.RunsOver(BuiltIn("claude-abo", "Claude Code (Abo)", "claude"), Claude, null);
        var named = ProfileText.RunsOver(Own("Anders", sourceId: null, model: "opus", billing: Billing.Subscription), Claude, null);
        var shell = ProfileText.RunsOver(BuiltIn("generic-shell", "PowerShell", "generic", Billing.Local), Shell, null);

        abo.Select(l => (l.Key, l.Value)).ShouldBe(
        [
            ("CLI", "Claude Code 2.1.340"),
            ("Quelle", "keine: die CLI nutzt dein Abo"),
            ("Modell", "wählt die CLI selbst; in der Sitzung umstellbar"),
        ]);
        named.Single(l => l.Key == "Modell").Value.ShouldBe("opus");
        shell.Select(l => l.Key).ShouldBe(["CLI", "Modell"]);
    }

    [Fact]
    public void Start_shows_arguments_and_environment_as_they_reach_the_cli()
    {
        var profile = Own("Hier") with
        {
            Arguments = ["--add-dir", @"X:\zwei drei", "--verbose"],
            Environment = new Dictionary<string, string?> { ["OPENCODE_DISABLE_AUTOUPDATE"] = "1", ["HTTP_PROXY"] = null },
        };

        var lines = ProfileText.Start(profile);
        var plain = ProfileText.Start(BuiltIn("claude-abo", "Claude Code (Abo)", "claude"));

        lines[0].ShouldBe(new FactLine("Argumente", "--add-dir \"X:\\zwei drei\" --verbose", Mono: true));
        lines[1].Value.Split(Environment.NewLine).ShouldBe(["HTTP_PROXY wird entfernt", "OPENCODE_DISABLE_AUTOUPDATE=1"]);
        lines[2].Key.ShouldBe("Dazu vom Hub");
        lines[2].Value.ShouldStartWith("Der Hub bindet die CLI an die Quelle und nennt das Modell.");
        plain.Select(l => l.Value).Take(2).ShouldBe(["keine eigenen", "keine eigene"]);
        plain.ShouldAllBe(l => !l.Mono);
        ProfileText.Start(BuiltIn("generic-shell", "PowerShell", "generic", Billing.Local))[2].Value.ShouldStartWith("Nichts");
    }

    // ---- Handgriffe -------------------------------------------------------------------------------

    [Fact]
    public void A_built_in_profile_can_be_started_and_copied_but_not_edited_or_removed()
    {
        var actions = ProfileText.Actions(BuiltIn("claude-abo", "Claude Code (Abo)", "claude"), []);

        actions.CanStart.ShouldBeTrue();
        actions.CanEdit.ShouldBeFalse();
        actions.CanRemove.ShouldBeFalse();
        actions.RemoveBlock.ShouldNotBeNull().ShouldContain("nur kopieren");
    }

    [Fact]
    public void A_profile_with_a_running_session_cannot_be_removed_and_names_the_session()
    {
        var profile = Own("Hier");

        var busy = ProfileText.Actions(profile, [Running(profile.Id)]);
        var ended = ProfileText.Actions(profile, [Running(profile.Id, SessionState.Exited), Running("anderes")]);

        busy.CanEdit.ShouldBeTrue();
        busy.CanRemove.ShouldBeFalse();
        busy.RemoveBlock.ShouldNotBeNull().ShouldContain("Quellen anzeigen");
        ended.CanRemove.ShouldBeTrue();
        ended.RemoveBlock.ShouldBeNull();
    }

    [Fact]
    public void A_profile_that_cannot_start_says_why()
    {
        var actions = ProfileText.Actions(Own("Aus", reason: "Die Quelle Ollama läuft nicht."), []);

        actions.CanStart.ShouldBeFalse();
        actions.StartBlock.ShouldBe("Die Quelle Ollama läuft nicht.");
    }

    // ---- Dialog -----------------------------------------------------------------------------------

    [Fact]
    public void The_cli_choices_say_which_cli_is_installed()
    {
        ProfileText.CliChoices([Claude, Agy, Shell]).ShouldBe(
        [
            new CliChoice("claude", "Claude Code", "2.1.340"),
            new CliChoice("agy", "AGY", "nicht installiert"),
            new CliChoice("generic", "PowerShell", "Terminal ohne CLI und ohne Modell"),
        ]);
    }

    [Fact]
    public void The_source_choices_start_with_none_and_lock_what_the_cli_can_never_talk_to()
    {
        var strata = Ollama(toolCalls: false, apis: [SourceApis.Anthropic, SourceApis.OpenAiChat]) with { Id = "strata", Kind = "strata", Name = "Strata" };
        var codex = new Harness("codex", "Codex", true, "0.175.0", null, new(true, true, false));

        var forClaude = ProfileText.SourceChoices(Claude, [Ollama(SourceState.Stopped), strata]);
        var forCodex = ProfileText.SourceChoices(codex, [Ollama(), strata]);
        var forAgy = ProfileText.SourceChoices(Agy, [Ollama()]);
        var forShell = ProfileText.SourceChoices(Shell, [Ollama()]);

        forClaude.Select(c => (c.Id, c.Startable)).ShouldBe([(null, true), ("ollama", true), ("strata", true)]);
        forClaude[0].Note.ShouldContain("dein Abo");

        // Eine Quelle, die gerade nicht läuft, bleibt wählbar: das lässt sich beheben.
        forClaude[1].Note.ShouldBe("Ollama · gestoppt");
        forClaude[2].Note.ShouldBe("Strata · läuft · ohne Werkzeugaufrufe");
        forCodex[2].ShouldBe(new SourceChoice("strata", "Strata", "Codex braucht OpenAI Responses; das spricht diese Quelle nicht", false));
        forCodex[1].Startable.ShouldBeTrue();
        forAgy[1].ShouldBe(new SourceChoice("ollama", "Ollama", "AGY lässt sich an keine lokale Quelle binden", false));
        forShell[1].Startable.ShouldBeFalse();
        forShell[0].Note.ShouldBe("ein Terminal braucht keine");
    }

    [Fact]
    public void The_environment_field_sets_with_an_equals_sign_and_removes_without()
    {
        var parsed = ProfileText.ParseEnvironment("  HTTP_PROXY \r\nMAX_THINKING_TOKENS=0\n\nLEER=\nMIT=a=b ", out var problem);

        problem.ShouldBeNull();
        parsed.ShouldNotBeNull().Count.ShouldBe(4);
        parsed.ShouldContainKeyAndValue("HTTP_PROXY", null);
        parsed["MAX_THINKING_TOKENS"].ShouldBe("0");
        parsed["LEER"].ShouldBe(string.Empty);
        parsed["MIT"].ShouldBe("a=b");
        ProfileText.ParseEnvironment(null, out _).ShouldNotBeNull().ShouldBeEmpty();
    }

    [Fact]
    public void The_environment_field_refuses_a_line_without_a_name_and_a_name_twice()
    {
        ProfileText.ParseEnvironment("=wert", out var nameless).ShouldBeNull();
        ProfileText.ParseEnvironment("A=1\na", out var twice).ShouldBeNull();

        nameless.ShouldNotBeNull().ShouldContain("keine Variable");
        twice.ShouldNotBeNull().ShouldContain("zweimal");
    }

    [Fact]
    public void What_the_field_shows_reads_back_as_the_same_environment()
    {
        var environment = new Dictionary<string, string?> { ["ZULETZT"] = "1", ["ANFANG"] = null, ["Mitte"] = "a b" };

        var text = ProfileText.EnvironmentText(environment);

        text.Split(Environment.NewLine).ShouldBe(["ANFANG", "Mitte=a b", "ZULETZT=1"]);
        ProfileText.ParseEnvironment(text, out _).ShouldNotBeNull().OrderBy(p => p.Key).ShouldBe(environment.OrderBy(p => p.Key));
    }

    [Fact]
    public void A_copy_gets_a_free_name_that_fits()
    {
        var longName = new string('n', ProfileRules.MaxNameLength);

        ProfileText.CopyName("Claude Code (Abo)", ["Claude Code (Abo)"]).ShouldBe("Claude Code (Abo) (Kopie)");
        ProfileText.CopyName("Eins", ["Eins", "eins (kopie)"]).ShouldBe("Eins (Kopie 2)");
        ProfileText.CopyName(longName, []).Length.ShouldBe(ProfileRules.MaxNameLength);
        ProfileText.CopyName(longName, []).ShouldEndWith(" (Kopie)");
    }

    [Fact]
    public void An_input_that_fits_may_go_to_the_service()
    {
        ProfileText.Problem(Draft()).ShouldBeNull();
        ProfileText.Problem(Draft(sourceId: null, model: null)).ShouldBeNull();
        ProfileText.Problem(Draft(sourceId: null, model: "opus")).ShouldBeNull();
        ProfileText.Problem(Draft(harnessId: "generic", sourceId: null, model: null, arguments: ["-NoProfile"])).ShouldBeNull();
        ProfileText.Problem(Draft(environment: new Dictionary<string, string?> { ["ANTHROPIC_API_KEY"] = null })).ShouldBeNull();
    }

    [Theory]
    [InlineData("name")]
    [InlineData("lang")]
    [InlineData("quelle-ohne-modell")]
    [InlineData("opencode-modell-ohne-quelle")]
    [InlineData("shell-modell")]
    [InlineData("modell-als-schalter")]
    [InlineData("headless")]
    [InlineData("zustimmung")]
    [InlineData("schluessel")]
    [InlineData("umlenken")]
    public void An_input_that_the_service_would_refuse_is_caught_before_it_leaves(string which)
    {
        var draft = which switch
        {
            "name" => Draft(name: "  "),
            "lang" => Draft(name: new string('n', ProfileRules.MaxNameLength + 1)),
            "quelle-ohne-modell" => Draft(model: null),
            "opencode-modell-ohne-quelle" => Draft(harnessId: "opencode", sourceId: null, model: "x"),
            "shell-modell" => Draft(harnessId: "generic", sourceId: null, model: "x"),
            "modell-als-schalter" => Draft(model: "--dangerously-skip-permissions"),
            "headless" => Draft(arguments: ["-p"]),
            "zustimmung" => Draft(arguments: ["--dangerously-skip-permissions"]),
            "schluessel" => Draft(environment: new Dictionary<string, string?> { ["GITHUB_TOKEN"] = "x" }),
            _ => Draft(environment: new Dictionary<string, string?> { ["ANTHROPIC_BASE_URL"] = "http://x" }),
        };

        ProfileText.Problem(draft).ShouldNotBeNullOrWhiteSpace();
    }

    [Fact]
    public void The_dialog_says_what_the_profile_would_run_on_before_it_exists()
    {
        ProfileText.Preview(Draft(sourceId: null, model: null), null).ShouldStartWith("Läuft über dein Abo");
        ProfileText.Preview(Draft(harnessId: "codex", sourceId: null, model: null), null).ShouldStartWith("Läuft über dein Abo");

        // Vertrag 0004, N44: OpenCode gehört zu keinem Anbieter; „Abo" stünde dort zu Unrecht.
        ProfileText.Preview(Draft(harnessId: "opencode", sourceId: null, model: null), null)
            .ShouldStartWith("Läuft über die eigene Anmeldung der CLI");
        ProfileText.Preview(Draft(harnessId: "generic", sourceId: null, model: null), null).ShouldStartWith("Läuft lokal: ein Terminal");
        ProfileText.Preview(Draft(), Ollama()).ShouldStartWith("Läuft lokal: das Modell rechnet auf diesem Rechner");
        ProfileText.Preview(Draft(model: "kimi-k3:cloud"), Ollama()).ShouldStartWith("Läuft über Ollama ins Netz");

        // Führt die Quelle das Modell gerade nicht, behauptet der Dialog nichts.
        ProfileText.Preview(Draft(), Ollama(SourceState.Stopped)).ShouldStartWith("Läuft lokal oder über die Quelle ins Netz");
        ProfileText.Preview(Draft(model: null), Ollama()).ShouldStartWith("Läuft lokal oder über die Quelle ins Netz");
    }

    [Fact]
    public void Create_leaves_out_what_is_empty()
    {
        var created = ProfileText.Create(Draft(sourceId: null, model: null));
        var full = ProfileText.Create(Draft(arguments: ["--verbose"], environment: new Dictionary<string, string?> { ["A"] = "1" }));

        created.ShouldBe(new Protocol.ProfileCreateParams("Claude lokal", "claude"));
        full.Arguments.ShouldBe(["--verbose"]);
        full.Environment.ShouldNotBeNull().ShouldContainKeyAndValue("A", "1");
        full.SourceId.ShouldBe("ollama");
    }

    [Fact]
    public void Only_what_changed_goes_to_the_service_and_an_empty_text_takes_source_and_model_away()
    {
        var profile = Own("Claude lokal") with
        {
            Arguments = ["--verbose"],
            Environment = new Dictionary<string, string?> { ["A"] = "1", ["B"] = null },
        };
        var same = Draft(arguments: ["--verbose"], environment: new Dictionary<string, string?> { ["B"] = null, ["A"] = "1" });

        var nothing = ProfileText.Changes(profile, same);
        var renamed = ProfileText.Changes(profile, same with { Name = "Neu" });
        var freed = ProfileText.Changes(profile, same with { SourceId = null, Model = null });
        var other = ProfileText.Changes(
            profile, same with { HarnessId = "codex", Arguments = [], Environment = new Dictionary<string, string?> { ["A"] = "2", ["B"] = null } });

        nothing.ShouldBe(new Protocol.ProfileUpdateParams(profile.Id));
        renamed.ShouldBe(new Protocol.ProfileUpdateParams(profile.Id, Name: "Neu"));
        freed.ShouldBe(new Protocol.ProfileUpdateParams(profile.Id, SourceId: string.Empty, Model: string.Empty));
        other.HarnessId.ShouldBe("codex");
        other.Arguments.ShouldNotBeNull().ShouldBeEmpty();
        other.Environment.ShouldNotBeNull()["A"].ShouldBe("2");
        other.Name.ShouldBeNull();
    }

    // ---- Quellen im Netz und beschriebene CLIs (Vertrag 0008) -------------------------------------

    private static readonly Harness Probe =
        new("probe", "Probe-CLI", true, "1.4.0", @"C:\x\probe.exe", new(false, false, false)) { Origin = HarnessOrigin.Own };

    private static ModelSource Mammut(string? basePath = "/v1", string? keyVariable = "MAMMUT_SCHLUESSEL") =>
        new("mammut", SourceRules.CompatibleKind, "Mammut", "https://api.mammut.example", null, [], AllApis, true, SourceState.Unknown,
            SourceRules.NetworkDetail, null, false, [], null)
        {
            BasePath = basePath,
            KeyVariable = keyVariable,
            Scope = SourceScopes.Network,
        };

    [Fact]
    public void A_profile_over_a_source_in_the_network_says_that_the_hub_never_asks_it()
    {
        var profile = Own("Claude im Netz", sourceId: "mammut", model: "claude-beispiel", billing: Billing.Remote);

        ProfileText.Billing(profile, Mammut()).ShouldBe("über Mammut ins Netz");
        ProfileText.BillingKey(profile.Billing).ShouldBe("Netz");
        ProfileText.Why(profile, Mammut()).ShouldStartWith("Mammut liegt im Netz:");
        ProfileText.Why(profile, Mammut()).ShouldContain("Der Hub fragt sie nie selbst");
        ProfileText.Why(profile, Mammut()).ShouldEndWith(
            "Den Schlüssel der Quelle bekommt nur die Sitzung, aus der Variable MAMMUT_SCHLUESSEL; alle anderen "
            + "Schlüsselvariablen entfernt der Hub wie bei jedem Profil.");
        ProfileText.Why(profile, Mammut(keyVariable: null)).ShouldEndWith("Schlüsselvariablen entfernt der Hub bei jedem Profil aus der Sitzung.");
        ProfileText.ModelWithNote(profile, Mammut()).ShouldBe("claude-beispiel · im Netz, vom Hub nicht geprüft");
    }

    [Fact]
    public void The_chip_in_the_list_stays_short_so_the_name_beside_it_stays_readable()
    {
        ProfileText.ListChip(Billing.Remote).ShouldBe("Netz");
        ProfileText.ListChip(Billing.Unknown).ShouldBe("eigene Anmeldung");
        ProfileText.ListChip(Billing.Subscription).ShouldBe("dein Abo");
        ProfileText.ListChip(Billing.Local).ShouldBe("lokal");
    }

    [Fact]
    public void Runs_over_names_the_key_variable_of_the_source_and_never_a_key()
    {
        var profile = Own("Claude im Netz", sourceId: "mammut", model: "claude-beispiel", billing: Billing.Remote);

        var lines = ProfileText.RunsOver(profile, Claude, Mammut());
        var without = ProfileText.RunsOver(profile, Claude, Mammut(keyVariable: null));

        lines.Single(l => l.Key == "Quelle").Value.ShouldBe("Mammut · im Netz · https://api.mammut.example");
        lines.Single(l => l.Key == "Schlüssel").Value.ShouldBe("aus der Variable MAMMUT_SCHLUESSEL; den Wert kennt nur die Sitzung");
        without.ShouldNotContain(l => l.Key == "Schlüssel");
    }

    [Fact]
    public void The_dialog_takes_a_typed_model_for_a_source_the_hub_does_not_ask()
    {
        ProfileText.ModelNote(Mammut()).ShouldStartWith("Im Netz fragt der Hub nicht nach Modellen: trage den Namen ein");
        ProfileText.ModelNote(Ollama()).ShouldStartWith("Eines aus der Liste wählen oder den Namen eintragen.");
        ProfileText.ModelNote(Ollama(SourceState.Stopped)).ShouldBe("Modelle nennt die Quelle erst, wenn sie läuft. Den Namen kannst du trotzdem eintragen.");
        ProfileText.ModelNote(null).ShouldBe("Diese Quelle gibt es nicht mehr; ihre Modelle sind unbekannt.");
        ProfileText.Problem(Draft(sourceId: "mammut", model: "claude-beispiel")).ShouldBeNull();
        ProfileText.Preview(Draft(sourceId: "mammut", model: "claude-beispiel"), Mammut()).ShouldStartWith("Läuft über Mammut ins Netz:");
    }

    [Fact]
    public void A_source_in_the_network_is_offered_with_its_place_and_blocked_by_a_wrong_base_path()
    {
        var choices = ProfileText.SourceChoices(Claude, [Mammut()]);
        var wrong = ProfileText.SourceChoices(Claude, [Mammut(basePath: "/api")]);
        var forAgy = ProfileText.SourceChoices(Agy, [Mammut()]);

        choices[1].ShouldBe(new SourceChoice("mammut", "Mammut", "Kompatibel · im Netz", true));
        wrong[1].Startable.ShouldBeFalse();
        wrong[1].Note.ShouldBe("Claude Code hängt /v1/messages selbst an: der Grundpfad muss auf /v1 enden, er ist /api");
        forAgy[1].Note.ShouldBe("AGY lässt sich an keine Quelle binden");
    }

    [Fact]
    public void A_described_cli_may_choose_any_source_and_a_model_and_the_service_decides()
    {
        // Was eine beschriebene CLI spricht und ob sie einen Schalter für ein Modell hat, steht nur beim Dienst.
        var choices = ProfileText.SourceChoices(Probe, [Ollama(), Mammut()]);

        ProfileText.Described(Probe).ShouldBeTrue();
        ProfileText.Described(Claude).ShouldBeFalse();
        ProfileText.Described(null).ShouldBeFalse();
        choices.ShouldAllBe(c => c.Startable);
        choices[1].Note.ShouldBe("Ollama · läuft · ob Probe-CLI damit reden kann, prüft der Dienst");
        ProfileText.Problem(Draft(harnessId: "probe", sourceId: null, model: "beispiel"), Probe).ShouldBeNull();
        ProfileText.Problem(Draft(harnessId: "probe", sourceId: null, model: "beispiel"))
            .ShouldBe("Diese CLI hat keinen Schalter für ein Modell; ohne Quelle wählst du es in der Sitzung.");
        ProfileText.Preview(Draft(harnessId: "probe", sourceId: null, model: null), null, Probe)
            .ShouldStartWith("Läuft über die eigene Anmeldung der CLI:");
        ProfileText.Preview(Draft(sourceId: null, model: null), null, Claude).ShouldStartWith("Läuft über dein Abo:");
        ProfileText.RunsOver(Own("Probe lokal", harnessId: "probe"), Probe, Ollama())
            .Single(l => l.Key == "Sprache").Value.ShouldBe("nennt die Beschreibung der CLI");
    }
}
