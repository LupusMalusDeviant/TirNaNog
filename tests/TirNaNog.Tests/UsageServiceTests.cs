using System.Globalization;
using System.Text.Json;
using TirNaNog.Adapters;
using TirNaNog.Core;
using TirNaNog.Dienst;
using TirNaNog.Protocol;
using TirNaNog.Tests.Support;

namespace TirNaNog.Tests;

/// <summary>
/// Tests für den Verbrauch im Dienst gegen Vertrag 0005. Wann der Dienst liest, prüft der erste Teil an einem
/// <see cref="UsageManager"/> ohne Pipe und ohne Sekundentakt: der Test gibt Uhr und Takt vor. Statuszeile,
/// Methoden und Mitteilungen prüft der zweite Teil über die echte Pipe. Keine CLI wird gestartet; was ein
/// Auskunftsbefehl ausgibt, gibt der Test vor.
/// </summary>
public sealed class UsageServiceTests
{
    private const string AgyCall = "usage --json";

    private const string AgyUsage = """
        {"status":"SUCCESS","command":{"name":"usage","data":{"groups":[
          {"name":"Gemini Pro","buckets":[
            {"id":"gp-weekly","window":"weekly","remaining_fraction":0.75,"reset_time":"2026-12-14T08:00:00Z"},
            {"id":"gp-5h","window":"5h","remaining_fraction":1}]}]}}}
        """;

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    private static FakeHost AllClis() => new FakeHost()
        .Install("claude", "2.1.340 (Claude Code)")
        .Install("codex", "codex-cli 0.130.0")
        .Install("opencode", "2.2.5")
        .Install("agy", "1.4.0")
        .Install("powershell", "5.1");

    /// <summary>Eine Zeile, wie Codex sie nach einem Zug in seine Sitzungsdatei schreibt.</summary>
    private static string Rollout(DateTimeOffset at, double fiveHours, double week, DateTimeOffset now)
    {
        var stamp = at.UtcDateTime.ToString("yyyy-MM-ddTHH:mm:ss.fffZ", CultureInfo.InvariantCulture);
        var primary = fiveHours.ToString(CultureInfo.InvariantCulture);
        var secondary = week.ToString(CultureInfo.InvariantCulture);
        var soon = now.AddHours(2).ToUnixTimeSeconds();
        var later = now.AddDays(3).ToUnixTimeSeconds();
        var limits = $$"""{"primary":{"used_percent":{{primary}},"window_minutes":300,"resets_at":{{soon}}},"secondary":{"used_percent":{{secondary}},"window_minutes":10080,"resets_at":{{later}}},"plan_type":"plus"}""";
        var payload = $$"""{"type":"token_count","info":null,"rate_limits":{{limits}}}""";
        return $$"""{"timestamp":"{{stamp}}","type":"event_msg","payload":{{payload}}}""" + "\n";
    }

    /// <summary>Legt eine Sitzungsdatei dort ab, wo Codex sie hinschreibt; jede bekommt ihre Änderungszeit.</summary>
    private static string WriteRollout(string codexHome, string name, string content, int minutesAgo = 0)
    {
        var folder = Path.Combine(codexHome, "sessions", "2026", "12", "09");
        Directory.CreateDirectory(folder);
        var file = Path.Combine(folder, $"rollout-2026-12-09T10-00-00-{name}.jsonl");
        File.WriteAllText(file, content);
        File.SetLastWriteTimeUtc(file, DateTime.UtcNow.AddMinutes(-minutesAgo));
        return file;
    }

    private static Session Running(string harnessId, SessionState state, string id = "01JE0000000000000000000001") =>
        Recording.Ended(harnessId, null) with { Id = id, State = state, EndedAt = null };

    private static JsonElement Json(string text)
    {
        using var document = JsonDocument.Parse(text);
        return document.RootElement.Clone();
    }

    /// <summary>Ein Verbrauchs-Verwalter für sich: eigener Ordner, eigene Uhr, kein Takt außer dem des Tests.</summary>
    private sealed class Bench : IDisposable
    {
        private readonly SqliteUsageStore _store;

        public Bench(string? dir = null, ManualTime? time = null)
        {
            Dir = dir ?? Directory.CreateTempSubdirectory("tirnanog-test-").FullName;
            Time = time ?? new ManualTime();
            var options = new HubOptions(Dir, "unbenutzt")
            {
                SignalProgram = "tirnanog",
                HomeDir = Path.Combine(Dir, "home"),
                RecordSignals = false,
            };
            var adapters = AdapterCatalog.Create(Host);
            _store = new SqliteUsageStore(Dir);
            Usage = new UsageManager(_store, () => [.. adapters.Select(a => (a, a.Detect()))], options, Host, Time, new HubLog(null))
            {
                OnUsageChanged = report =>
                {
                    lock (_changes)
                    {
                        _changes.Add(report);
                    }
                },
            };
        }

        private readonly List<UsageReport> _changes = [];

        public string Dir { get; }

        public string CodexHome => Path.Combine(Dir, "home", ".codex");

        public FakeHost Host { get; } = new FakeHost().Install("codex", "codex-cli 0.130.0").Install("agy", "1.4.0");

        public ManualTime Time { get; }

        public UsageManager Usage { get; }

        public DateTimeOffset Now => Time.GetUtcNow();

        public IReadOnlyList<UsageReport> Changes(string harnessId)
        {
            lock (_changes)
            {
                return [.. _changes.Where(c => c.HarnessId == harnessId)];
            }
        }

        public UsageReport Of(string harnessId) => Usage.List().Single(r => r.HarnessId == harnessId);

        public int AgyQuestions
        {
            get
            {
                lock (Host.Queries)
                {
                    return Host.Queries.Count(q => q.Arguments == AgyCall);
                }
            }
        }

        public void Dispose() => _store.Dispose();
    }

    // ---- Wann der Dienst liest ----

    [Fact]
    public async Task At_the_start_of_the_service_codex_is_read_and_agy_is_not_asked()
    {
        using var bench = new Bench();
        var at = bench.Now.AddMinutes(-3);
        var file = WriteRollout(bench.CodexHome, "a", Rollout(at, 12, 41, bench.Now));
        var written = File.GetLastWriteTimeUtc(file);
        bench.Host.Answer("agy", AgyCall, AgyUsage);

        await bench.Usage.Tick([]);

        var codex = bench.Of("codex");
        codex.State.ShouldBe(UsageState.Fresh);
        codex.Origin.ShouldBe(UsageOrigin.File);
        codex.Plan.ShouldBe("plus");
        codex.AsOf.ShouldBe(at);
        codex.Problem.ShouldBeNull();
        codex.Windows.ShouldBe(
        [
            new UsageWindow("5h", 12, DateTimeOffset.FromUnixTimeSeconds(bench.Now.AddHours(2).ToUnixTimeSeconds())),
            new UsageWindow("week", 41, DateTimeOffset.FromUnixTimeSeconds(bench.Now.AddDays(3).ToUnixTimeSeconds())),
        ]);
        bench.AgyQuestions.ShouldBe(0);
        bench.Of("agy").State.ShouldBe(UsageState.Unknown);

        // Nur gelesen: die Datei von Codex ist danach dieselbe.
        File.GetLastWriteTimeUtc(file).ShouldBe(written);
        File.ReadAllText(file).ShouldBe(Rollout(at, 12, 41, bench.Now));
    }

    [Fact]
    public async Task The_first_question_after_the_start_already_sees_what_the_files_of_codex_say()
    {
        // Die Befehlszeile kann der erste Client sein und dem Sekundentakt des Dienstes zuvorkommen.
        var dataDir = Directory.CreateTempSubdirectory("tirnanog-test-").FullName;
        var time = new ManualTime();
        WriteRollout(Path.Combine(dataDir, "home", ".codex"), "a", Rollout(time.GetUtcNow(), 12, 41, time.GetUtcNow()));
        await using var hub = new HubFixture(dataDir, AllClis());
        var client = await hub.ConnectAsync();

        var codex = (await client.ListUsageAsync(Cancel)).Single(r => r.HarnessId == "codex");

        codex.State.ShouldBe(UsageState.Fresh);
        codex.Windows.Select(w => w.UsedPercent).ShouldBe([12, 41]);
    }

    [Fact]
    public async Task Without_a_codex_session_the_files_are_not_read_again()
    {
        using var bench = new Bench();
        WriteRollout(bench.CodexHome, "a", Rollout(bench.Now, 12, 41, bench.Now));
        await bench.Usage.Tick([]);
        WriteRollout(bench.CodexHome, "a", Rollout(bench.Now, 50, 60, bench.Now));
        bench.Time.Advance(TimeSpan.FromMinutes(5));

        await bench.Usage.Tick([]);
        await bench.Usage.Tick([Running("agy", SessionState.Working)]);

        bench.Of("codex").Windows[0].UsedPercent.ShouldBe(12);
    }

    [Fact]
    public async Task While_a_codex_session_runs_the_files_are_read_every_60_seconds()
    {
        using var bench = new Bench();
        WriteRollout(bench.CodexHome, "a", Rollout(bench.Now, 12, 41, bench.Now));
        await bench.Usage.Tick([]);
        WriteRollout(bench.CodexHome, "a", Rollout(bench.Now, 50, 60, bench.Now));
        var session = Running("codex", SessionState.Idle);

        bench.Time.Advance(TimeSpan.FromSeconds(59));
        await bench.Usage.Tick([session]);
        bench.Of("codex").Windows[0].UsedPercent.ShouldBe(12);

        bench.Time.Advance(TimeSpan.FromSeconds(1));
        await bench.Usage.Tick([session]);
        bench.Of("codex").Windows[0].UsedPercent.ShouldBe(50);
    }

    [Fact]
    public async Task After_a_turn_of_a_codex_session_the_files_are_read_at_once()
    {
        using var bench = new Bench();
        WriteRollout(bench.CodexHome, "a", Rollout(bench.Now, 12, 41, bench.Now));
        await bench.Usage.Tick([]);
        await bench.Usage.Tick([Running("codex", SessionState.Working)]);
        WriteRollout(bench.CodexHome, "a", Rollout(bench.Now, 50, 60, bench.Now));

        await bench.Usage.Tick([Running("codex", SessionState.Done)]);

        bench.Of("codex").Windows[0].UsedPercent.ShouldBe(50);
    }

    [Fact]
    public async Task Agy_is_asked_when_a_session_starts_and_then_every_10_minutes_while_it_runs()
    {
        using var bench = new Bench();
        bench.Host.Answer("agy", AgyCall, AgyUsage);
        var session = Running("agy", SessionState.Idle);
        await bench.Usage.Tick([]);
        bench.AgyQuestions.ShouldBe(0);

        await bench.Usage.Tick([session]);
        bench.AgyQuestions.ShouldBe(1);

        bench.Time.Advance(TimeSpan.FromMinutes(10) - TimeSpan.FromSeconds(1));
        await bench.Usage.Tick([session]);
        bench.AgyQuestions.ShouldBe(1);

        bench.Time.Advance(TimeSpan.FromSeconds(1));
        await bench.Usage.Tick([session]);
        bench.AgyQuestions.ShouldBe(2);

        // Ohne Sitzung fragt der Dienst nicht von selbst weiter.
        bench.Time.Advance(TimeSpan.FromHours(1));
        await bench.Usage.Tick([]);
        bench.AgyQuestions.ShouldBe(2);
    }

    [Fact]
    public async Task What_agy_answers_becomes_the_state_with_the_moment_of_asking()
    {
        using var bench = new Bench();
        bench.Host.Answer("agy", AgyCall, AgyUsage);

        var reports = await bench.Usage.RefreshAsync("agy", Cancel);

        var agy = reports.Single(r => r.HarnessId == "agy");
        agy.State.ShouldBe(UsageState.Fresh);
        agy.Origin.ShouldBe(UsageOrigin.Command);
        agy.AsOf.ShouldBe(bench.Now);
        agy.Windows.ShouldBe(
        [
            new UsageWindow("week", 25, new DateTimeOffset(2026, 12, 14, 8, 0, 0, TimeSpan.Zero), "Gemini Pro"),
            new UsageWindow("5h", 0, null, "Gemini Pro"),
        ]);
        lock (bench.Host.Queries)
        {
            bench.Host.Queries.Single(q => q.Arguments == AgyCall).Path.ShouldBe(bench.Host.Programs["agy"]);
        }
    }

    [Fact]
    public async Task Agy_is_never_asked_twice_within_60_seconds()
    {
        using var bench = new Bench();
        bench.Host.Answer("agy", AgyCall, AgyUsage);

        await bench.Usage.RefreshAsync("agy", Cancel);
        var again = await bench.Usage.RefreshAsync(null, Cancel);
        await bench.Usage.Tick([Running("agy", SessionState.Idle)]);

        bench.AgyQuestions.ShouldBe(1);
        again.Single(r => r.HarnessId == "agy").Windows.Count.ShouldBe(2);

        bench.Time.Advance(TimeSpan.FromSeconds(60));
        await bench.Usage.RefreshAsync("agy", Cancel);
        bench.AgyQuestions.ShouldBe(2);
    }

    [Fact]
    public async Task A_question_agy_does_not_answer_keeps_the_last_numbers_and_says_why()
    {
        using var bench = new Bench();
        bench.Host.Answer("agy", AgyCall, AgyUsage);
        await bench.Usage.RefreshAsync("agy", Cancel);
        var read = bench.Now;
        bench.Time.Advance(TimeSpan.FromSeconds(61));
        bench.Host.Answer("agy", AgyCall, null);

        var agy = (await bench.Usage.RefreshAsync("agy", Cancel)).Single(r => r.HarnessId == "agy");

        agy.State.ShouldBe(UsageState.Fresh);
        agy.AsOf.ShouldBe(read);
        agy.Windows.Count.ShouldBe(2);
        agy.Problem.ShouldBe("„agy usage --json“ hat nicht geantwortet.");

        bench.Time.Advance(TimeSpan.FromMinutes(15));
        bench.Of("agy").State.ShouldBe(UsageState.Stale);
    }

    [Fact]
    public async Task Output_agy_gives_instead_of_numbers_becomes_the_reason()
    {
        using var bench = new Bench();
        bench.Host.Answer("agy", AgyCall, "Error: not logged in as jemand@example.com\n  at main");

        var agy = (await bench.Usage.RefreshAsync("agy", Cancel)).Single(r => r.HarnessId == "agy");

        agy.State.ShouldBe(UsageState.Unknown);
        agy.Windows.ShouldBeEmpty();
        agy.Problem.ShouldBe("Error: not logged in as <Adresse>");
    }

    [Fact]
    public async Task A_good_answer_clears_the_reason_of_the_failure_before()
    {
        using var bench = new Bench();
        bench.Host.Answer("agy", AgyCall, "Error: offline");
        await bench.Usage.RefreshAsync("agy", Cancel);
        bench.Time.Advance(TimeSpan.FromSeconds(60));
        bench.Host.Answer("agy", AgyCall, AgyUsage);

        var agy = (await bench.Usage.RefreshAsync("agy", Cancel)).Single(r => r.HarnessId == "agy");

        agy.State.ShouldBe(UsageState.Fresh);
        agy.Problem.ShouldBeNull();
    }

    // ---- Was der Dienst aus den Dateien von Codex liest ----

    [Fact]
    public async Task Of_several_session_files_the_one_changed_last_counts()
    {
        using var bench = new Bench();
        WriteRollout(bench.CodexHome, "alt", Rollout(bench.Now, 99, 99, bench.Now), minutesAgo: 30);
        WriteRollout(bench.CodexHome, "neu", Rollout(bench.Now, 12, 41, bench.Now), minutesAgo: 1);
        WriteRollout(bench.CodexHome, "mittel", Rollout(bench.Now, 70, 70, bench.Now), minutesAgo: 10);

        var codex = (await bench.Usage.RefreshAsync("codex", Cancel)).Single(r => r.HarnessId == "codex");

        codex.Windows.Select(w => w.UsedPercent).ShouldBe([12, 41]);
    }

    [Fact]
    public async Task A_newest_file_without_limits_does_not_hide_the_one_before()
    {
        using var bench = new Bench();
        WriteRollout(bench.CodexHome, "mit", Rollout(bench.Now.AddMinutes(-4), 12, 41, bench.Now), minutesAgo: 5);
        WriteRollout(bench.CodexHome, "ohne", """{"timestamp":"2026-12-09T10:00:00Z","type":"session_meta","payload":{}}""" + "\n");

        var codex = (await bench.Usage.RefreshAsync("codex", Cancel)).Single(r => r.HarnessId == "codex");

        codex.Windows.Select(w => w.UsedPercent).ShouldBe([12, 41]);
        codex.AsOf.ShouldBe(bench.Now.AddMinutes(-4));
    }

    [Fact]
    public async Task Only_the_end_of_a_session_file_is_read()
    {
        using var bench = new Bench();
        var filler = """{"timestamp":"2026-12-09T10:00:00Z","type":"response_item","payload":{"text":"x"}}""" + "\n";
        var content = Rollout(bench.Now, 99, 99, bench.Now)
            + string.Concat(Enumerable.Repeat(filler, (600 * 1024 / filler.Length) + 1));
        WriteRollout(bench.CodexHome, "lang", content);

        var before = (await bench.Usage.RefreshAsync("codex", Cancel)).Single(r => r.HarnessId == "codex");
        before.State.ShouldBe(UsageState.Unknown);
        before.Problem.ShouldBe("In den jüngsten Sitzungsdateien von Codex steht kein Kontingent.");

        WriteRollout(bench.CodexHome, "lang", content + Rollout(bench.Now, 12, 41, bench.Now));
        var after = (await bench.Usage.RefreshAsync("codex", Cancel)).Single(r => r.HarnessId == "codex");
        after.Windows.Select(w => w.UsedPercent).ShouldBe([12, 41]);
    }

    [Fact]
    public async Task A_moved_codex_home_is_where_the_service_looks()
    {
        using var bench = new Bench();
        var moved = Path.Combine(bench.Dir, "woanders");
        bench.Host.Variables["CODEX_HOME"] = moved;
        WriteRollout(bench.CodexHome, "falsch", Rollout(bench.Now, 99, 99, bench.Now));
        WriteRollout(moved, "richtig", Rollout(bench.Now, 12, 41, bench.Now));

        var codex = (await bench.Usage.RefreshAsync("codex", Cancel)).Single(r => r.HarnessId == "codex");

        codex.Windows[0].UsedPercent.ShouldBe(12);
    }

    [Fact]
    public async Task Without_session_files_the_state_is_unknown_and_says_so()
    {
        using var bench = new Bench();

        var codex = (await bench.Usage.RefreshAsync("codex", Cancel)).Single(r => r.HarnessId == "codex");

        codex.State.ShouldBe(UsageState.Unknown);
        codex.Origin.ShouldBe(UsageOrigin.File);
        codex.Problem.ShouldBe("Codex hat auf diesem Rechner noch keine Sitzungsdateien geschrieben.");
    }

    [Fact]
    public async Task A_state_grows_old_loses_its_expired_windows_and_ends_as_unknown()
    {
        using var bench = new Bench();
        var start = bench.Now;
        WriteRollout(bench.CodexHome, "a", Rollout(start, 12, 41, start));
        await bench.Usage.RefreshAsync("codex", Cancel);

        bench.Time.Advance(TimeSpan.FromMinutes(15));
        var stale = bench.Of("codex");
        stale.State.ShouldBe(UsageState.Stale);
        stale.AsOf.ShouldBe(start);
        stale.Windows.Select(w => w.UsedPercent).ShouldBe([12, 41]);

        bench.Time.Advance(TimeSpan.FromHours(2));
        bench.Of("codex").Windows.Select(w => w.Id).ShouldBe(["week"]);

        bench.Time.Advance(TimeSpan.FromDays(3));
        var gone = bench.Of("codex");
        gone.State.ShouldBe(UsageState.Unknown);
        gone.Windows.ShouldBeEmpty();
        gone.Problem.ShouldBe(UsageRules.Expired);
        gone.Plan.ShouldBe("plus");
    }

    // ---- Was der Dienst meldet und behält ----

    [Fact]
    public async Task Only_a_change_of_numbers_windows_or_state_is_announced()
    {
        using var bench = new Bench();
        WriteRollout(bench.CodexHome, "a", Rollout(bench.Now, 12, 41, bench.Now));

        // Der Stand beim Start ist keine Änderung; das erste Lesen danach schon.
        await bench.Usage.Tick([]);
        bench.Changes("codex").Select(c => c.State).ShouldBe([UsageState.Fresh]);

        await bench.Usage.RefreshAsync("codex", Cancel);
        await bench.Usage.Tick([]);
        bench.Changes("codex").Count.ShouldBe(1);

        bench.Time.Advance(TimeSpan.FromMinutes(16));
        await bench.Usage.Tick([]);
        bench.Changes("codex").Select(c => c.State).ShouldBe([UsageState.Fresh, UsageState.Stale]);

        WriteRollout(bench.CodexHome, "a", Rollout(bench.Now, 13, 41, bench.Now));
        await bench.Usage.RefreshAsync("codex", Cancel);
        bench.Changes("codex").Select(c => c.Windows[0].UsedPercent).ShouldBe([12, 12, 13]);
        bench.Changes("codex")[^1].State.ShouldBe(UsageState.Fresh);
    }

    [Fact]
    public async Task The_last_state_is_there_again_after_a_restart_with_its_age()
    {
        var time = new ManualTime();
        string dir;
        DateTimeOffset read;
        using (var first = new Bench(time: time))
        {
            dir = first.Dir;
            first.Host.Answer("agy", AgyCall, AgyUsage);
            await first.Usage.RefreshAsync("agy", Cancel);
            read = first.Now;
        }

        time.Advance(TimeSpan.FromMinutes(20));
        using var second = new Bench(dir, time);

        var agy = second.Of("agy");
        agy.State.ShouldBe(UsageState.Stale);
        agy.AsOf.ShouldBe(read);
        agy.Windows.ShouldBe(
        [
            new UsageWindow("week", 25, new DateTimeOffset(2026, 12, 14, 8, 0, 0, TimeSpan.Zero), "Gemini Pro"),
            new UsageWindow("5h", 0, null, "Gemini Pro"),
        ]);
        second.AgyQuestions.ShouldBe(0);
    }

    [Fact]
    public async Task One_row_per_cli_is_kept_and_an_older_state_is_overwritten()
    {
        using var bench = new Bench();
        WriteRollout(bench.CodexHome, "a", Rollout(bench.Now, 12, 41, bench.Now));
        await bench.Usage.RefreshAsync("codex", Cancel);
        WriteRollout(bench.CodexHome, "a", Rollout(bench.Now, 50, 60, bench.Now));
        await bench.Usage.RefreshAsync("codex", Cancel);

        using var store = new SqliteUsageStore(bench.Dir);

        store.LoadAll().Single().Windows.Select(w => w.UsedPercent).ShouldBe([50, 60]);
    }

    [Theory]
    [InlineData("opencode")]
    [InlineData("gibt-es-nicht")]
    [InlineData("generic")]
    public async Task Refreshing_a_cli_without_a_source_changes_nothing_and_asks_nobody(string harnessId)
    {
        using var bench = new Bench();
        bench.Host.Install("opencode", "2.2.5").Install("powershell", "5.1");
        bench.Host.Answer("agy", AgyCall, AgyUsage);
        WriteRollout(bench.CodexHome, "a", Rollout(bench.Now, 12, 41, bench.Now));

        var reports = await bench.Usage.RefreshAsync(harnessId, Cancel);

        reports.Select(r => r.HarnessId).ShouldBe(["codex", "opencode", "agy"]);
        reports.Select(r => r.State).ShouldBe([UsageState.Unknown, UsageState.Unsupported, UsageState.Unknown]);
        bench.AgyQuestions.ShouldBe(0);
    }

    // ---- Über die Pipe ----

    [Fact]
    public async Task The_list_names_the_installed_clis_in_their_order_and_leaves_out_the_shell()
    {
        await using var hub = new HubFixture(host: AllClis());
        var client = await hub.ConnectAsync();

        var reports = await client.ListUsageAsync(Cancel);

        reports.Select(r => r.HarnessId).ShouldBe(["claude", "codex", "opencode", "agy", "signal"]);
        reports.Select(r => r.Origin).ShouldBe([UsageOrigin.StatusLine, UsageOrigin.File, null, UsageOrigin.Command, null]);
        var openCode = reports.Single(r => r.HarnessId == "opencode");
        openCode.State.ShouldBe(UsageState.Unsupported);
        openCode.Problem.ShouldBe("OpenCode nennt kein Kontingent.");
        (await client.ListHarnessesAsync(Cancel)).Where(h => h.Capabilities.Usage).Select(h => h.Id)
            .ShouldBe(["claude", "codex", "agy"]);
    }

    [Fact]
    public async Task A_cli_that_is_not_installed_is_not_in_the_list()
    {
        await using var hub = new HubFixture();
        var client = await hub.ConnectAsync();

        (await client.ListUsageAsync(Cancel)).Select(r => r.HarnessId).ShouldBe(["claude", "signal"]);
    }

    [Fact]
    public async Task Before_its_first_answer_claude_has_no_state_and_the_report_says_where_one_comes_from()
    {
        await using var hub = new HubFixture();
        var client = await hub.ConnectAsync();

        var claude = (await client.ListUsageAsync(Cancel)).Single(r => r.HarnessId == "claude");

        claude.State.ShouldBe(UsageState.Unknown);
        claude.Windows.ShouldBeEmpty();
        claude.Problem.ShouldNotBeNull().ShouldContain("ersten Antwort einer Claude Code-Sitzung des Hubs");
    }

    /// <summary>Was Claude Code der Statuszeile reicht, mit Fenstern, die von jetzt an noch laufen.</summary>
    private static JsonElement StatusLine(HubFixture hub, double fiveHours, double week)
    {
        var first = $"{{\"used_percentage\":{fiveHours.ToString(CultureInfo.InvariantCulture)},"
            + $"\"resets_at\":{hub.Time.GetUtcNow().AddHours(3).ToUnixTimeSeconds()}}}";
        var second = $"{{\"used_percentage\":{week.ToString(CultureInfo.InvariantCulture)},"
            + $"\"resets_at\":{hub.Time.GetUtcNow().AddDays(4).ToUnixTimeSeconds()}}}";
        return Json(
            "{\"session_id\":\"7d3c\",\"model\":{\"id\":\"claude-x\"},"
            + $"\"rate_limits\":{{\"five_hour\":{first},\"seven_day\":{second}}}}}");
    }

    private static Task ReportAsync(HubFixture hub, HubClient client, Session session, JsonElement? payload) =>
        client.ReportSignalAsync(
            new SignalReportParams(session.Id, hub.Ptys.Last.Start.Environment["TIRNANOG_TOKEN"]!, "statusline", payload), Cancel);

    private static async Task<UsageReport> WaitForUsageAsync(NotificationLog log, Func<UsageReport, bool> predicate)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(Cancel);
        timeout.CancelAfter(HubFixture.Limit);
        while (true)
        {
            foreach (var report in Announced(log))
            {
                if (predicate(report))
                {
                    return report;
                }
            }

            await Task.Delay(15, timeout.Token);
        }
    }

    private static IEnumerable<UsageReport> Announced(NotificationLog log) => log.All
        .Where(n => n.Method == Methods.UsageChanged)
        .Select(n => n.Params!.Value.Deserialize(ProtocolJson.Default.UsageReport)!);

    [Fact]
    public async Task What_a_subscription_session_hands_to_its_status_line_becomes_the_state_of_claude()
    {
        await using var hub = new HubFixture();
        var client = await hub.ConnectAsync();
        var session = await hub.CreateAsync(client, "claude-abo");
        var before = await client.GetSessionAsync(session.Id, Cancel);

        await ReportAsync(hub, client, session, StatusLine(hub, 10.4, 32));

        var claude = (await client.ListUsageAsync(Cancel)).Single(r => r.HarnessId == "claude");
        claude.State.ShouldBe(UsageState.Fresh);
        claude.Origin.ShouldBe(UsageOrigin.StatusLine);
        claude.AsOf.ShouldBe(hub.Time.GetUtcNow());
        claude.Problem.ShouldBeNull();
        claude.Windows.Select(w => (w.Id, w.UsedPercent)).ShouldBe([("5h", 10.4), ("week", 32)]);
        (await WaitForUsageAsync(hub.Notifications, r => r.HarnessId == "claude" && r.State == UsageState.Fresh))
            .Windows.Count.ShouldBe(2);

        // Die Statuszeile sagt nichts über den Zustand der Sitzung.
        var after = await client.GetSessionAsync(session.Id, Cancel);
        after.State.ShouldBe(before.State);
        after.StateSource.ShouldBe(before.StateSource);
    }

    [Fact]
    public async Task What_a_session_of_a_disabled_cli_hands_to_its_status_line_is_not_taken()
    {
        // Vertrag 0008, Regel 14: die Sitzung läuft weiter und meldet, aber die CLI hat im Hub keinen Verbrauch.
        await using var hub = new HubFixture();
        var client = await hub.ConnectAsync();
        var session = await hub.CreateAsync(client, "claude-abo");
        await client.SetHarnessEnabledAsync("claude", enabled: false, Cancel);

        await ReportAsync(hub, client, session, StatusLine(hub, 10.4, 32));

        (await client.ListUsageAsync(Cancel)).ShouldNotContain(r => r.HarnessId == "claude");
        Announced(hub.Notifications).ShouldNotContain(r => r.HarnessId == "claude" && r.State == UsageState.Fresh);

        // Nach dem Anschalten steht nichts da, was in der Zwischenzeit gemeldet wurde.
        await client.SetHarnessEnabledAsync("claude", enabled: true, Cancel);
        var claude = (await client.ListUsageAsync(Cancel)).Single(r => r.HarnessId == "claude");
        claude.State.ShouldBe(UsageState.Unknown);
        claude.Windows.ShouldBeEmpty();
    }

    [Fact]
    public async Task The_same_numbers_again_are_not_announced_and_new_ones_are()
    {
        await using var hub = new HubFixture();
        var client = await hub.ConnectAsync();
        var session = await hub.CreateAsync(client, "claude-abo");

        var same = StatusLine(hub, 10.4, 32);
        await ReportAsync(hub, client, session, same);
        hub.Time.Advance(TimeSpan.FromMinutes(1));
        await ReportAsync(hub, client, session, same);
        await ReportAsync(hub, client, session, StatusLine(hub, 55, 32));

        await WaitForUsageAsync(hub.Notifications, r => r.HarnessId == "claude" && r.Windows is [{ UsedPercent: 55 }, ..]);
        Announced(hub.Notifications)
            .Where(r => r.HarnessId == "claude" && r.State == UsageState.Fresh)
            .Select(r => r.Windows[0].UsedPercent)
            .ShouldBe([10.4, 55]);
    }

    [Fact]
    public async Task A_status_line_without_limits_leaves_the_last_state_as_it_is()
    {
        await using var hub = new HubFixture();
        var client = await hub.ConnectAsync();
        var session = await hub.CreateAsync(client, "claude-abo");
        await ReportAsync(hub, client, session, StatusLine(hub, 10.4, 32));

        await ReportAsync(hub, client, session, Json("""{"session_id":"7d3c","model":{"id":"claude-x"}}"""));
        await ReportAsync(hub, client, session, null);

        (await client.ListUsageAsync(Cancel)).Single(r => r.HarnessId == "claude")
            .Windows.Select(w => w.UsedPercent).ShouldBe([10.4, 32]);
    }

    [Fact]
    public async Task A_session_that_does_not_run_on_the_subscription_gets_no_status_line_and_reports_no_state()
    {
        const string local = "http://127.0.0.1:11434";
        await using var hub = new HubFixture();
        var client = await hub.ConnectAsync();
        await client.AddSourceAsync(new SourceAddParams("ollama", "Ollama", local), Cancel);
        hub.Probe.Ollama(local);
        await client.RefreshSourcesAsync(null, Cancel);
        var profile = await client.CreateProfileAsync(
            new ProfileCreateParams("Claude lokal", "claude", "ollama", "qwen3-coder:30b"), Cancel);
        var session = await hub.CreateAsync(client, profile.Id);
        session.Billing.ShouldBe(Billing.Local);

        await ReportAsync(hub, client, session, StatusLine(hub, 10.4, 32));

        File.ReadAllText(SettingsOfLastStart(hub)).ShouldNotContain("statusLine");
        (await client.ListUsageAsync(Cancel)).Single(r => r.HarnessId == "claude").State.ShouldBe(UsageState.Unknown);
    }

    private static string SettingsOfLastStart(HubFixture hub) =>
        hub.Ptys.Last.Start.Arguments.SkipWhile(a => a != "--settings").Skip(1).First();

    [Fact]
    public async Task A_subscription_session_of_claude_starts_with_the_status_line_of_the_hub()
    {
        await using var hub = new HubFixture();
        var client = await hub.ConnectAsync();

        await hub.CreateAsync(client, "claude-abo");

        var settings = Json(File.ReadAllText(SettingsOfLastStart(hub)));
        settings.GetProperty("statusLine").GetProperty("command").GetString().ShouldBe("tirnanog statusline");
        settings.GetProperty("statusLine").GetProperty("type").GetString().ShouldBe("command");
        settings.TryGetProperty("hooks", out _).ShouldBeTrue();
    }

    [Theory]
    [InlineData("home", "settings.json")]
    [InlineData("project", "settings.json")]
    [InlineData("project", "settings.local.json")]
    public async Task A_status_line_of_the_user_is_left_alone_and_the_hub_sets_none(string where, string name)
    {
        await using var hub = new HubFixture();
        var client = await hub.ConnectAsync();
        var folder = Path.Combine(where == "home" ? hub.Options.HomeDir : hub.DataDir, ".claude");
        Directory.CreateDirectory(folder);
        var own = """{"statusLine":{"type":"command","command":"mein-skript"}}""";
        File.WriteAllText(Path.Combine(folder, name), own);

        await hub.CreateAsync(client, "claude-abo");

        File.ReadAllText(SettingsOfLastStart(hub)).ShouldNotContain("statusLine");
        File.ReadAllText(Path.Combine(folder, name)).ShouldBe(own);
    }

    [Fact]
    public async Task With_a_status_line_of_the_user_the_report_says_why_claude_has_no_state()
    {
        await using var hub = new HubFixture();
        var client = await hub.ConnectAsync();
        var folder = Path.Combine(hub.Options.HomeDir, ".claude");
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, "settings.json"), """{"statusLine":{"type":"command","command":"mein-skript"}}""");
        hub.Time.Advance(UsageManager.SettingsCacheFor);

        var claude = (await client.ListUsageAsync(Cancel)).Single(r => r.HarnessId == "claude");

        claude.State.ShouldBe(UsageState.Unknown);
        claude.Problem.ShouldNotBeNull().ShouldStartWith("In settings.json steht eine eigene Statuszeile");
        claude.Problem.ShouldNotContain(hub.Options.HomeDir);
    }

    [Fact]
    public async Task A_moved_config_folder_of_claude_is_where_the_service_looks_for_a_status_line()
    {
        var host = new FakeHost().Install("claude", "2.1.340 (Claude Code)");
        await using var hub = new HubFixture(host: host);
        var moved = Path.Combine(hub.DataDir, "claude-woanders");
        host.Variables["CLAUDE_CONFIG_DIR"] = moved;
        Directory.CreateDirectory(moved);
        File.WriteAllText(Path.Combine(moved, "settings.json"), """{"statusLine":{"type":"command","command":"mein-skript"}}""");
        var client = await hub.ConnectAsync();

        await hub.CreateAsync(client, "claude-abo");

        File.ReadAllText(SettingsOfLastStart(hub)).ShouldNotContain("statusLine");
    }

    [Fact]
    public async Task Refresh_over_the_pipe_reads_the_files_of_codex_and_announces_the_state()
    {
        await using var hub = new HubFixture(host: AllClis());
        var client = await hub.ConnectAsync();
        var now = hub.Time.GetUtcNow();
        WriteRollout(Path.Combine(hub.Options.HomeDir, ".codex"), "a", Rollout(now, 12, 41, now));

        var reports = await client.RefreshUsageAsync("codex", Cancel);

        var codex = reports.Single(r => r.HarnessId == "codex");
        codex.State.ShouldBe(UsageState.Fresh);
        codex.Windows.Select(w => (w.Id, w.UsedPercent)).ShouldBe([("5h", 12), ("week", 41)]);
        reports.Select(r => r.HarnessId).ShouldBe(["claude", "codex", "opencode", "agy", "signal"]);
        (await WaitForUsageAsync(hub.Notifications, r => r.HarnessId == "codex" && r.State == UsageState.Fresh))
            .Plan.ShouldBe("plus");
    }

    [Fact]
    public async Task Refresh_without_a_cli_reads_everything_that_can_be_read()
    {
        var host = AllClis().Answer("agy", AgyCall, AgyUsage);
        await using var hub = new HubFixture(host: host);
        var client = await hub.ConnectAsync();
        var now = hub.Time.GetUtcNow();
        WriteRollout(Path.Combine(hub.Options.HomeDir, ".codex"), "a", Rollout(now, 12, 41, now));

        var reports = await client.RefreshUsageAsync(null, Cancel);

        reports.Single(r => r.HarnessId == "codex").State.ShouldBe(UsageState.Fresh);
        reports.Single(r => r.HarnessId == "agy").State.ShouldBe(UsageState.Fresh);
        reports.Single(r => r.HarnessId == "claude").State.ShouldBe(UsageState.Unknown);
    }

    [Fact]
    public async Task The_report_on_the_wire_carries_the_names_the_contract_gives()
    {
        var host = AllClis().Answer("agy", AgyCall, AgyUsage);
        await using var hub = new HubFixture(host: host);
        var client = await hub.ConnectAsync();

        var raw = await client.CallAsync(
            Methods.UsageRefresh,
            RpcConnection.ToElement(new UsageRefreshParams("agy"), ProtocolJson.Default.UsageRefreshParams),
            Cancel);

        var agy = raw.EnumerateArray().Single(r => r.GetProperty("harnessId").GetString() == "agy");
        agy.GetProperty("state").GetString().ShouldBe("fresh");
        agy.GetProperty("origin").GetString().ShouldBe("command");
        var window = agy.GetProperty("windows")[0];
        window.GetProperty("id").GetString().ShouldBe("week");
        window.GetProperty("group").GetString().ShouldBe("Gemini Pro");
        window.GetProperty("usedPercent").GetDouble().ShouldBe(25);
        window.GetProperty("resetsAt").GetDateTimeOffset().ShouldBe(new DateTimeOffset(2026, 12, 14, 8, 0, 0, TimeSpan.Zero));
        raw.EnumerateArray().Single(r => r.GetProperty("harnessId").GetString() == "opencode")
            .GetProperty("state").GetString().ShouldBe("unsupported");
    }
}
