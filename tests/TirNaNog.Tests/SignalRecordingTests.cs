using System.Text.Json;
using TirNaNog.Adapters;
using TirNaNog.Core;
using TirNaNog.Dienst;
using TirNaNog.Protocol;
using TirNaNog.Tests.Support;

namespace TirNaNog.Tests;

/// <summary>
/// Tests dafür, dass die Aufzeichnung der Signale nur die Werte hält, die der Hub auswertet (Vertrag 0003, B5
/// mit dem Nachtrag vom 2026-12-13; Befund 12 des ersten Reviews). Werte, die nicht in der Aufzeichnung stehen
/// dürfen, sind erfunden und entstehen zur Laufzeit. Ein Test prüft genau ein Verhalten, und sein Name sagt,
/// welches.
/// </summary>
public sealed class SignalRecordingTests
{
    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    /// <summary>Ein erfundener Wert, der in keiner Aufzeichnung stehen darf.</summary>
    private static string Hidden() => "wert-" + Guid.NewGuid().ToString("N");

    private static string RecordFile(HubFixture hub, Session session) =>
        Path.Combine(hub.DataDir, "sessions", session.Id, SessionManager.RecordFile);

    private static Task SignalAsync(HubClient client, HubFixture hub, Session session, string name, string payload)
    {
        var token = hub.Ptys.Started.Single(p => p.Start.Environment["TIRNANOG_SESSION"] == session.Id)
            .Start.Environment["TIRNANOG_TOKEN"]!;
        using var document = JsonDocument.Parse(payload);
        return client.ReportSignalAsync(new SignalReportParams(session.Id, token, name, document.RootElement.Clone()), Cancel);
    }

    [Fact]
    public async Task A_recording_holds_no_value_the_hub_does_not_evaluate()
    {
        // Die Angaben eines Hooks tragen Eingaben und Ausgaben der Werkzeuge. Was der Hub davon nicht liest,
        // steht nur mit seinem Namen in der Aufzeichnung.
        var hidden = Hidden();
        await using var hub = new HubFixture(recordSignals: true);
        var client = await hub.ConnectAsync();
        var session = await hub.CreateAsync(client);

        await SignalAsync(
            client,
            hub,
            session,
            "working",
            $$"""
            {"detail":"Bash","prompt":"{{hidden}}","tool_input":{"command":"curl -H {{hidden}}"},
             "tool_response":{"stdout":"{{hidden}}"},"teile":["{{hidden}}"],"zahl":4711,"an":true,"leer":null}
            """);

        var line = File.ReadAllLines(RecordFile(hub, session)).ShouldHaveSingleItem();
        line.ShouldNotContain(hidden);
        using var recorded = JsonDocument.Parse(line);
        var payload = recorded.RootElement.GetProperty("payload");
        payload.GetProperty("detail").GetString().ShouldBe("Bash");
        payload.GetProperty("prompt").GetString().ShouldBe("(text)");
        payload.GetProperty("tool_input").GetString().ShouldBe("(objekt)");
        payload.GetProperty("tool_response").GetString().ShouldBe("(objekt)");
        payload.GetProperty("teile").GetString().ShouldBe("(liste)");
        payload.GetProperty("zahl").GetString().ShouldBe("(zahl)");
        payload.GetProperty("an").GetString().ShouldBe("(wahr|falsch)");
        payload.GetProperty("leer").ValueKind.ShouldBe(JsonValueKind.Null);
    }

    [Fact]
    public void A_field_below_an_object_keeps_its_value_and_its_neighbours_only_their_names()
    {
        var hidden = Hidden();
        var written = Reduce(
            $$"""
            {"type":"form.created","location":{"directory":"{{hidden}}"},
             "data":{"sessionID":"ses_1","form":{"title":"Frage","fields":[{"label":"{{hidden}}"}]},"text":"{{hidden}}"} }
            """,
            "type", "data.sessionID", "data.form.title");

        written.ShouldBe(
            """{"type":"form.created","location":"(objekt)","data":{"sessionID":"ses_1","form":{"title":"Frage","fields":"(liste)"},"text":"(text)"}}""");
    }

    [Fact]
    public void A_name_with_a_dot_does_not_pass_for_a_field_below_an_object()
    {
        // Sonst stünde der Wert eines Feldes da, das nur so heißt wie der Pfad zu einem ausgewerteten.
        var hidden = Hidden();

        Reduce($$"""{"data.action":"{{hidden}}","data":{"action":"shell"} }""", "data.action")
            .ShouldBe("""{"data.action":"(text)","data":{"action":"shell"}}""");
    }

    [Fact]
    public void A_field_below_an_empty_name_does_not_pass_for_a_field_at_the_root()
    {
        // Ein leerer Name ergäbe denselben Pfad wie die Wurzel: was darunter liegt, hieße wie ein Feld oben.
        var hidden = Hidden();

        Reduce($$"""{"":{"action":"{{hidden}}"},"action":"shell"}""", "action")
            .ShouldBe("""{"":"(objekt)","action":"shell"}""");
    }

    [Fact]
    public void Of_a_list_only_its_first_text_is_written()
    {
        var hidden = Hidden();

        Reduce($$"""{"resources":[7,"git push","{{hidden}}"]}""", "resources").ShouldBe("""{"resources":["git push"]}""");
    }

    [Fact]
    public void A_long_text_is_cut()
    {
        var hidden = Hidden();
        var text = new string('a', SignalRecording.TextLimit - 1) + hidden;

        using var written = JsonDocument.Parse(Reduce($$"""{"message":"{{text}}"}""", "message"));

        var message = written.RootElement.GetProperty("message").GetString()!;
        message.Length.ShouldBe(SignalRecording.TextLimit);
        message.ShouldEndWith("a" + SignalRecording.CutMark);
        message.ShouldNotContain(hidden);
    }

    [Fact]
    public void An_object_where_a_value_is_evaluated_is_not_written()
    {
        var hidden = Hidden();

        Reduce($$"""{"message":{"text":"{{hidden}}"} }""", "message").ShouldBe("""{"message":"(objekt)"}""");
    }

    [Theory]
    [InlineData("""["a","b"]""", "\"(liste)\"")]
    [InlineData("\"nur Text\"", "\"(text)\"")]
    [InlineData("12", "\"(zahl)\"")]
    public void A_payload_that_is_no_object_is_written_as_its_kind(string payload, string expected)
    {
        Reduce(payload, "detail").ShouldBe(expected);
    }

    public static TheoryData<string, string> Recordings() => new()
    {
        { "claude", "zug-mit-freigabe" },
        { "claude", "abbruch-und-fehler" },
        { "codex", "zug-mit-freigabe" },
        { "codex", "rueckfrage-und-abbruch" },
        { "agy", "zug-mit-freigabe" },
        { "agy", "rueckfrage-und-fehler" },
        { "opencode", "zug-mit-freigabe" },
        { "opencode", "fehler-und-abbruch" },
    };

    [Theory]
    [MemberData(nameof(Recordings))]
    public void What_is_left_of_a_payload_means_the_same_to_the_adapter(string cli, string name)
    {
        // Nennt ein Adapter ein Feld nicht, das er liest, fehlte es in jeder Aufzeichnung – und damit in den
        // Testdaten, die aus Aufzeichnungen entstehen.
        var adapter = Adapter(cli);
        var checkedSignals = 0;
        foreach (var recorded in Recording.Load(cli, name))
        {
            if (recorded.Signal.Payload is not { } payload)
            {
                continue;
            }

            var reduced = new Signal(recorded.Signal.Event, Element(Reduce(payload.GetRawText(), [.. adapter.SignalFields])));

            adapter.Interpret(reduced).ShouldBe(adapter.Interpret(recorded.Signal), recorded.Signal.Event);
            if (adapter.Feed is { } feed)
            {
                Routing(feed.Read(reduced.Payload!.Value.GetRawText()))
                    .ShouldBe(Routing(feed.Read(payload.GetRawText())), recorded.Signal.Event);
            }

            checkedSignals++;
        }

        checkedSignals.ShouldBeGreaterThan(0);
    }

    [Fact]
    public void What_is_left_of_a_status_line_still_names_the_usage()
    {
        var hidden = Hidden();
        var adapter = new ClaudeAdapter(new FakeHost());
        var usage = (StatusLineUsage)adapter.Usage!;
        var full = Element(
            $$"""
            {"session_id":"3f6c2a9e-5b1d-4c7a-9e2f-0a1b2c3d4e5f","cwd":"{{hidden}}","workspace":{"current_dir":"{{hidden}}"},
             "rate_limits":{"five_hour":{"used_percentage":41.5,"resets_at":1765290000},
                            "seven_day":{"used_percentage":12,"resets_at":1765800000,"note":"{{hidden}}"} } }
            """);

        var written = Reduce(full.GetRawText(), [.. adapter.SignalFields]);

        written.ShouldNotContain(hidden);
        var reading = usage.Read(Element(written)).ShouldNotBeNull();
        reading.Windows.ShouldBe(usage.Read(full)!.Windows);
        reading.Windows.Count.ShouldBe(2);
    }

    private static IHarnessAdapter Adapter(string cli) => cli switch
    {
        "claude" => new ClaudeAdapter(new FakeHost()),
        "codex" => new CodexAdapter(new FakeHost()),
        "agy" => new AgyAdapter(new FakeHost()),
        _ => new OpenCodeAdapter(new FakeHost()),
    };

    /// <summary>Wohin der Ereignisstrom eine Meldung leitet, ohne die Meldung selbst.</summary>
    private static (string? Session, string? Parent, bool OwnOnly, bool Signal) Routing(FeedEvent? found) =>
        (found?.HarnessSessionId, found?.ParentSessionId, found?.OwnOnly ?? false, found?.Signal is not null);

    private static JsonElement Element(string json)
    {
        using var document = JsonDocument.Parse(json);
        return document.RootElement.Clone();
    }

    private static string Reduce(string payload, params string[] fields)
    {
        var buffer = new System.Buffers.ArrayBufferWriter<byte>();
        using (var writer = new Utf8JsonWriter(buffer))
        {
            SignalRecording.Write(writer, Element(payload), fields);
        }

        return System.Text.Encoding.UTF8.GetString(buffer.WrittenSpan);
    }
}
