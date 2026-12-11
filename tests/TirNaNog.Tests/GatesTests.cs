using System.Text.Json;
using TirNaNog.Core;
using TirNaNog.Protocol;
using TirNaNog.Tests.Support;

namespace TirNaNog.Tests;

/// <summary>
/// Tests für die Gates gegen Vertrag 0007: erst die Regeln als reine Funktionen, dann der Dienst über die
/// echte Pipe. Ein Test prüft genau ein Verhalten, und sein Name sagt, welches.
/// </summary>
public sealed class GatesTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 11, 10, 0, 0, TimeSpan.Zero);

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    private static JsonElement Json(string text)
    {
        using var document = JsonDocument.Parse(text);
        return document.RootElement.Clone();
    }

    private static GateReport Report(string gate, GateDecision? decision = GateDecision.Deny, string reason = "kein Review") =>
        new(gate, decision, reason, GateWay.GitHook, null);

    /// <summary>Meldet so, wie es tirnanog signal --event gate aus der Sitzung heraus täte.</summary>
    private static Task GateAsync(HubClient client, HubFixture hub, Session session, string? payload)
    {
        var token = hub.Ptys.Started.Single(p => p.Start.Environment["TIRNANOG_SESSION"] == session.Id)
            .Start.Environment["TIRNANOG_TOKEN"]!;
        return client.ReportSignalAsync(
            new SignalReportParams(session.Id, token, GateRules.Event, payload is null ? null : Json(payload)), Cancel);
    }

    private static string Deny(string gate = "codex-gate", string reason = "Für abc123 liegt kein Codex-Review vor.") =>
        $$"""{"gate":"{{gate}}","decision":"deny","reason":"{{reason}}","way":"git-hook","subject":"git push origin main"}""";

    private static string Allow(string gate = "codex-gate") =>
        $$"""{"gate":"{{gate}}","decision":"allow","way":"cli-hook"}""";

    [Theory]
    [InlineData("codex-gate", true)]
    [InlineData("a", true)]
    [InlineData("gate-2", true)]
    [InlineData("", false)]
    [InlineData("Codex-Gate", false)]
    [InlineData("codex gate", false)]
    [InlineData("codex_gate", false)]
    [InlineData("türsteher", false)]
    public void A_name_is_lower_case_letters_digits_and_hyphens(string name, bool valid)
    {
        GateRules.IsName(name).ShouldBe(valid);
    }

    [Fact]
    public void A_name_has_at_most_forty_characters()
    {
        GateRules.IsName(new string('a', 40)).ShouldBeTrue();
        GateRules.IsName(new string('a', 41)).ShouldBeFalse();
    }

    [Fact]
    public void A_report_reads_gate_decision_reason_way_and_subject()
    {
        var report = GateRules.Parse(Json(Deny()));

        report.ShouldBe(new GateReport(
            "codex-gate", GateDecision.Deny, "Für abc123 liegt kein Codex-Review vor.", GateWay.GitHook, "git push origin main"));
    }

    [Fact]
    public void An_allow_has_no_decision_to_show()
    {
        var report = GateRules.Parse(Json(Allow()));

        report.ShouldNotBeNull();
        report.Decision.ShouldBeNull();
        report.Way.ShouldBe(GateWay.CliHook);
    }

    [Theory]
    [InlineData("""["codex-gate"]""")]
    [InlineData("""{"decision":"deny","way":"git-hook"}""")]
    [InlineData("""{"gate":"Codex Gate","decision":"deny","way":"git-hook"}""")]
    [InlineData("""{"gate":"codex-gate","decision":"vielleicht","way":"git-hook"}""")]
    [InlineData("""{"gate":"codex-gate","way":"git-hook"}""")]
    [InlineData("""{"gate":"codex-gate","decision":"deny","way":"brieftaube"}""")]
    [InlineData("""{"gate":"codex-gate","decision":"deny"}""")]
    [InlineData("""{"gate":7,"decision":"deny","way":"git-hook"}""")]
    public void A_report_that_does_not_fit_the_form_is_dropped(string payload)
    {
        GateRules.Parse(Json(payload)).ShouldBeNull();
    }

    [Fact]
    public void A_report_without_a_body_is_dropped()
    {
        GateRules.Parse(null).ShouldBeNull();
    }

    [Fact]
    public void A_block_without_reason_and_subject_still_counts()
    {
        var report = GateRules.Parse(Json("""{"gate":"policy-guard","decision":"ask","way":"cli-hook"}"""));

        report.ShouldBe(new GateReport("policy-guard", GateDecision.Ask, string.Empty, GateWay.CliHook, null));
    }

    [Fact]
    public void Text_becomes_one_line_without_control_characters()
    {
        GateRules.Clean("  kein\r\nReview\tfür \u001b[31mabc\u0007  ", 300).ShouldBe("kein Review für [31mabc");
    }

    [Fact]
    public void Text_loses_characters_that_turn_the_line_around()
    {
        GateRules.Clean("git push\u202E niam", 300).ShouldBe("git push niam");
    }

    [Fact]
    public void Text_that_is_too_long_ends_in_an_ellipsis_at_the_limit()
    {
        var cleaned = GateRules.Clean(new string('x', 500), GateRules.MaxReason);

        cleaned.Length.ShouldBe(GateRules.MaxReason);
        cleaned.ShouldEndWith("x…");
    }

    [Fact]
    public void Text_is_not_cut_in_the_middle_of_a_character()
    {
        // Das Zeichen aus zwei Hälften stünde genau an der Schnittstelle.
        var cleaned = GateRules.Clean(new string('x', 8) + "😀" + new string('x', 20), 10);

        cleaned.ShouldBe(new string('x', 8) + "…");
    }

    [Fact]
    public void Reason_and_subject_of_a_report_are_cut_to_their_limits()
    {
        var long1 = new string('g', 400);
        var long2 = new string('s', 200);

        var report = GateRules.Parse(Json(
            $$"""{"gate":"codex-gate","decision":"deny","reason":"{{long1}}","way":"git-hook","subject":"{{long2}}"}"""));

        report.ShouldNotBeNull();
        report.Reason.Length.ShouldBe(GateRules.MaxReason);
        report.Subject!.Length.ShouldBe(GateRules.MaxSubject);
    }

    [Fact]
    public void A_deny_puts_the_block_first()
    {
        var first = GateRules.Apply([], Report("verify-gate"), Now);

        var both = GateRules.Apply(first, Report("codex-gate"), Now.AddMinutes(1));

        both.Select(block => block.Gate).ShouldBe(["codex-gate", "verify-gate"]);
        both[0].At.ShouldBe(Now.AddMinutes(1));
    }

    [Fact]
    public void A_second_block_of_the_same_gate_replaces_the_first()
    {
        var first = GateRules.Apply([], Report("codex-gate", reason: "alt"), Now);

        var second = GateRules.Apply(first, Report("codex-gate", GateDecision.Ask, "neu"), Now.AddMinutes(5));

        second.ShouldHaveSingleItem().ShouldBe(
            new GateBlock("codex-gate", GateDecision.Ask, "neu", GateWay.GitHook, null, Now.AddMinutes(5)));
    }

    [Fact]
    public void An_allow_takes_the_block_of_its_gate_away_and_leaves_the_others()
    {
        var blocks = GateRules.Apply(GateRules.Apply([], Report("verify-gate"), Now), Report("codex-gate"), Now);

        var left = GateRules.Apply(blocks, Report("codex-gate", decision: null), Now.AddMinutes(1));

        left.ShouldHaveSingleItem().Gate.ShouldBe("verify-gate");
    }

    [Fact]
    public void An_allow_for_a_gate_that_does_not_block_changes_nothing()
    {
        var blocks = GateRules.Apply([], Report("verify-gate"), Now);

        GateRules.Apply(blocks, Report("codex-gate", decision: null), Now).ShouldBeSameAs(blocks);
    }

    [Fact]
    public void The_ninth_gate_pushes_the_oldest_out()
    {
        IReadOnlyList<GateBlock> blocks = [];
        for (var i = 1; i <= 9; i++)
        {
            blocks = GateRules.Apply(blocks, Report($"gate-{i}"), Now.AddMinutes(i));
        }

        blocks.Count.ShouldBe(GateRules.MaxBlocks);
        blocks[0].Gate.ShouldBe("gate-9");
        blocks.ShouldNotContain(block => block.Gate == "gate-1");
    }

    [Theory]
    [InlineData(0, "gerade eben")]
    [InlineData(59, "gerade eben")]
    [InlineData(60, "1 min")]
    [InlineData(3599, "59 min")]
    [InlineData(3600, "1 h")]
    [InlineData(86399, "23 h")]
    [InlineData(86400, "1 d")]
    [InlineData(400000, "4 d")]
    public void The_age_is_given_in_one_unit(int seconds, string text)
    {
        GateRules.Age(Now, Now.AddSeconds(seconds)).ShouldBe(text);
    }

    [Fact]
    public async Task A_session_starts_without_blocks()
    {
        await using var hub = new HubFixture();
        var client = await hub.ConnectAsync();

        var session = await hub.CreateAsync(client);

        session.Gates.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_deny_shows_at_the_session_with_gate_reason_way_subject_and_time()
    {
        await using var hub = new HubFixture();
        var client = await hub.ConnectAsync();
        var session = await hub.CreateAsync(client);

        await GateAsync(client, hub, session, Deny());

        var changed = await client.GetSessionAsync(session.Id, Cancel);
        changed.Gates.ShouldHaveSingleItem().ShouldBe(new GateBlock(
            "codex-gate", GateDecision.Deny, "Für abc123 liegt kein Codex-Review vor.", GateWay.GitHook, "git push origin main",
            hub.Time.GetUtcNow()));
    }

    [Fact]
    public async Task A_block_goes_over_the_wire_under_the_names_of_the_contract()
    {
        await using var hub = new HubFixture();
        var client = await hub.ConnectAsync();
        var session = await hub.CreateAsync(client);
        await GateAsync(client, hub, session, Deny());

        var raw = await client.CallAsync(
            Methods.SessionGet, RpcConnection.ToElement(new SessionIdParams(session.Id), ProtocolJson.Default.SessionIdParams), Cancel);

        var block = raw.GetProperty("gates")[0];
        block.GetProperty("gate").GetString().ShouldBe("codex-gate");
        block.GetProperty("decision").GetString().ShouldBe("deny");
        block.GetProperty("way").GetString().ShouldBe("git-hook");
        block.GetProperty("subject").GetString().ShouldBe("git push origin main");
        block.GetProperty("reason").GetString().ShouldNotBeNullOrEmpty();
        block.GetProperty("at").GetDateTimeOffset().ShouldBe(hub.Time.GetUtcNow());
    }

    [Fact]
    public async Task A_block_leaves_the_state_of_the_session_alone()
    {
        await using var hub = new HubFixture();
        var client = await hub.ConnectAsync();
        var session = await hub.CreateAsync(client);
        await client.ReportSignalAsync(
            new SignalReportParams(session.Id, hub.Ptys.Last.Start.Environment["TIRNANOG_TOKEN"]!, "working"), Cancel);
        var before = await client.GetSessionAsync(session.Id, Cancel);

        await GateAsync(client, hub, session, Deny());

        var after = await client.GetSessionAsync(session.Id, Cancel);
        after.State.ShouldBe(SessionState.Working);
        after.StateSince.ShouldBe(before.StateSince);
        after.StateSource.ShouldBe(before.StateSource);
        after.StateDetail.ShouldBe(before.StateDetail);
    }

    [Fact]
    public async Task A_deny_calls_the_user_and_an_ask_does_not()
    {
        await using var hub = new HubFixture();
        var client = await hub.ConnectAsync();
        var asked = await hub.CreateAsync(client);
        var denied = await hub.CreateAsync(client);

        await GateAsync(client, hub, asked, """{"gate":"policy-guard","decision":"ask","reason":"Python-Datei","way":"cli-hook"}""");
        await GateAsync(client, hub, denied, Deny());

        (await client.GetSessionAsync(asked.Id, Cancel)).Attention.ShouldBeFalse();
        (await client.GetSessionAsync(denied.Id, Cancel)).Attention.ShouldBeTrue();
    }

    [Fact]
    public async Task Looking_at_the_session_ends_the_call_and_keeps_the_block()
    {
        await using var hub = new HubFixture();
        var client = await hub.ConnectAsync();
        var session = await hub.CreateAsync(client);
        await GateAsync(client, hub, session, Deny());

        var seen = await client.MarkSeenAsync(session.Id, Cancel);

        seen.Attention.ShouldBeFalse();
        seen.Gates.ShouldHaveSingleItem().Gate.ShouldBe("codex-gate");
    }

    [Fact]
    public async Task An_allow_of_the_same_gate_takes_the_block_away()
    {
        await using var hub = new HubFixture();
        var client = await hub.ConnectAsync();
        var session = await hub.CreateAsync(client);
        await GateAsync(client, hub, session, Deny());
        await GateAsync(client, hub, session, Deny("verify-gate", "Der Prüfbefehl lief nicht."));

        await GateAsync(client, hub, session, Allow());

        (await client.GetSessionAsync(session.Id, Cancel)).Gates.ShouldHaveSingleItem().Gate.ShouldBe("verify-gate");
    }

    [Fact]
    public async Task Every_change_of_the_blocks_is_announced()
    {
        await using var hub = new HubFixture();
        var client = await hub.ConnectAsync();
        var session = await hub.CreateAsync(client);

        await GateAsync(client, hub, session, Deny());
        await hub.Notifications.WaitForSessionAsync(s => s.Id == session.Id && s.Gates.Count == 1);
        await GateAsync(client, hub, session, Allow());

        await hub.Notifications.WaitForSessionAsync(s => s.Id == session.Id && s.Gates.Count == 0 && s.Attention);
    }

    [Fact]
    public async Task A_report_with_a_wrong_token_is_dropped()
    {
        await using var hub = new HubFixture();
        var client = await hub.ConnectAsync();
        var session = await hub.CreateAsync(client);

        await client.ReportSignalAsync(new SignalReportParams(session.Id, "falsch", GateRules.Event, Json(Deny())), Cancel);

        (await client.GetSessionAsync(session.Id, Cancel)).Gates.ShouldBeEmpty();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("""{"gate":"Codex Gate","decision":"deny","way":"git-hook","reason":"geheimer Befehl"}""")]
    [InlineData("""{"gate":"codex-gate","decision":"vielleicht","way":"git-hook","reason":"geheimer Befehl"}""")]
    public async Task A_report_that_does_not_fit_is_dropped_and_logged_without_its_content(string? payload)
    {
        await using var hub = new HubFixture();
        var client = await hub.ConnectAsync();
        var session = await hub.CreateAsync(client);

        await GateAsync(client, hub, session, payload);

        var after = await client.GetSessionAsync(session.Id, Cancel);
        after.Gates.ShouldBeEmpty();
        after.Attention.ShouldBeFalse();
        var log = await File.ReadAllTextAsync(Path.Combine(hub.DataDir, "logs", "dienst.log"), Cancel);
        log.ShouldContain($"Sitzung {session.Id}: Meldung eines Gates verworfen");
        log.ShouldNotContain("geheimer Befehl");
    }

    [Fact]
    public async Task Reason_and_subject_never_reach_the_log_of_the_service()
    {
        await using var hub = new HubFixture(recordSignals: true);
        var client = await hub.ConnectAsync();
        var session = await hub.CreateAsync(client);

        await GateAsync(client, hub, session, Deny(reason: "geheimer Grund"));
        await GateAsync(client, hub, session, Allow());

        var log = Path.Combine(hub.DataDir, "logs", "dienst.log");
        if (File.Exists(log))
        {
            var text = await File.ReadAllTextAsync(log, Cancel);
            text.ShouldNotContain("geheimer Grund");
            text.ShouldNotContain("git push origin main");
        }
    }

    [Fact]
    public async Task The_user_can_take_a_block_away()
    {
        await using var hub = new HubFixture();
        var client = await hub.ConnectAsync();
        var session = await hub.CreateAsync(client);
        await GateAsync(client, hub, session, Deny());
        await GateAsync(client, hub, session, Deny("verify-gate", "Der Prüfbefehl lief nicht."));

        var cleared = await client.ClearGateAsync(session.Id, "codex-gate", Cancel);

        cleared.Gates.ShouldHaveSingleItem().Gate.ShouldBe("verify-gate");
        (await client.GetSessionAsync(session.Id, Cancel)).Gates.ShouldHaveSingleItem().Gate.ShouldBe("verify-gate");
    }

    [Fact]
    public async Task Clearing_a_gate_that_does_not_block_returns_the_session_as_it_is()
    {
        await using var hub = new HubFixture();
        var client = await hub.ConnectAsync();
        var session = await hub.CreateAsync(client);
        await GateAsync(client, hub, session, Deny());

        var same = await client.ClearGateAsync(session.Id, "verify-gate", Cancel);

        same.Gates.ShouldHaveSingleItem().Gate.ShouldBe("codex-gate");
    }

    [Fact]
    public async Task Clearing_a_gate_of_an_unknown_session_fails_with_the_code_for_that()
    {
        await using var hub = new HubFixture();
        var client = await hub.ConnectAsync();

        var error = await Should.ThrowAsync<RpcException>(() => client.ClearGateAsync("gibt-es-nicht", "codex-gate", Cancel));

        error.Code.ShouldBe(ErrorCodes.UnknownSession);
    }

    [Fact]
    public async Task A_cleared_gate_blocks_again_at_the_next_report()
    {
        await using var hub = new HubFixture();
        var client = await hub.ConnectAsync();
        var session = await hub.CreateAsync(client);
        await GateAsync(client, hub, session, Deny());
        await client.ClearGateAsync(session.Id, "codex-gate", Cancel);

        await GateAsync(client, hub, session, Deny());

        (await client.GetSessionAsync(session.Id, Cancel)).Gates.ShouldHaveSingleItem().Gate.ShouldBe("codex-gate");
    }

    [Fact]
    public async Task An_ended_session_keeps_its_blocks_and_the_user_can_still_take_them_away()
    {
        await using var hub = new HubFixture();
        var client = await hub.ConnectAsync();
        var session = await hub.CreateAsync(client);
        await GateAsync(client, hub, session, Deny());
        hub.Ptys.Last.Exit(0);
        var ended = await hub.Notifications.WaitForSessionAsync(s => s.Id == session.Id && s.EndedAt is not null);

        ended.Gates.ShouldHaveSingleItem().Gate.ShouldBe("codex-gate");
        var cleared = await client.ClearGateAsync(session.Id, "codex-gate", Cancel);

        cleared.Gates.ShouldBeEmpty();
        (await client.GetSessionAsync(session.Id, Cancel)).Gates.ShouldBeEmpty();
    }

    [Fact]
    public async Task The_blocks_of_an_ended_session_survive_a_restart_of_the_service()
    {
        var dataDir = Directory.CreateTempSubdirectory("tirnanog-test-").FullName;
        try
        {
            string id;
            await using (var first = new HubFixture(dataDir))
            {
                var client = await first.ConnectAsync();
                var session = await first.CreateAsync(client);
                id = session.Id;
                await GateAsync(client, first, session, Deny());
                first.Ptys.Last.Exit(0);
                await first.Notifications.WaitForSessionAsync(s => s.Id == id && s.EndedAt is not null);
            }

            await using var second = new HubFixture(dataDir);
            var again = await second.ConnectAsync();

            var block = (await again.GetSessionAsync(id, Cancel)).Gates.ShouldHaveSingleItem();
            block.Gate.ShouldBe("codex-gate");
            block.Subject.ShouldBe("git push origin main");
        }
        finally
        {
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            Directory.Delete(dataDir, recursive: true);
        }
    }

    [Fact]
    public void A_session_stored_before_this_contract_reads_back_without_blocks()
    {
        const string Stored = """
            {"id":"01JEXAMPLE0000000000000000","title":"alt","profileId":"claude-abo","harnessId":"claude","projectId":null,
             "cwd":"X:\\\\alt","state":"exited","stateSince":"2026-12-09T10:31:00Z","stateDetail":null,"stateSource":"process",
             "attention":false,"pid":null,"harnessSessionId":null,"createdAt":"2026-12-09T10:30:00Z",
             "lastActivityAt":"2026-12-09T10:31:05Z","endedAt":"2026-12-09T10:31:05Z","exitCode":0}
            """;

        var session = JsonSerializer.Deserialize(Stored, ProtocolJson.Default.Session);

        session.ShouldNotBeNull();
        session.Gates.ShouldBeEmpty();
    }
}
