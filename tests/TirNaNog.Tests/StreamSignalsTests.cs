using System.Text;
using TirNaNog.Adapters;
using TirNaNog.Tests.Support;

namespace TirNaNog.Tests;

/// <summary>
/// Tests für das Lesen von Steuerfolgen aus dem Terminal-Strom (Vertrag 0003, B1), an den beiden Lesern, die
/// es gibt: OSC 9 von Codex und OSC 7501 von AGY. Ein Test prüft genau ein Verhalten.
/// </summary>
public sealed class StreamSignalsTests
{
    private static IStreamSignals Codex() => new CodexAdapter(new FakeHost()).CreateStreamSignals();

    private static IStreamSignals Agy() => new AgyAdapter(new FakeHost()).CreateStreamSignals();

    private static string Text(TirNaNog.Core.Signal signal) => signal.Payload!.Value.GetProperty("text").GetString()!;

    [Fact]
    public void Ordinary_output_carries_no_signal()
    {
        Codex().Read("Zeile 1\r\n\u001b[32mgrün\u001b[0m\r\n"u8).ShouldBeEmpty();
        Codex().Read([]).ShouldBeEmpty();
    }

    [Theory]
    [InlineData("\u0007")]
    [InlineData("\u001b\\")]
    public void A_sequence_ends_with_bel_or_with_the_string_terminator(string terminator)
    {
        var signals = Codex().Read(Encoding.UTF8.GetBytes("\u001b]9;Question: ja?" + terminator));

        signals.Select(Text).ShouldBe(["Question: ja?"]);
    }

    [Fact]
    public void A_sequence_may_arrive_one_byte_at_a_time()
    {
        var reader = Codex();
        var found = new List<string>();

        foreach (var b in Encoding.UTF8.GetBytes("vorher\u001b]9;Approval requested: süß\u001b\\nachher"))
        {
            found.AddRange(reader.Read([b]).Select(Text));
        }

        found.ShouldBe(["Approval requested: süß"]);
    }

    [Fact]
    public void Several_sequences_in_one_piece_come_out_in_order()
    {
        var signals = Codex().Read("\u001b]9;eins\u0007 dazwischen \u001b]9;zwei\u0007\u001b]9;drei\u001b\\"u8);

        signals.Select(Text).ShouldBe(["eins", "zwei", "drei"]);
    }

    [Fact]
    public void Sequences_with_other_numbers_are_none_of_its_business()
    {
        Codex().Read("\u001b]0;Titel\u0007\u001b]7501;state=working\u0007\u001b]99;x\u0007\u001b]8;;http://x\u0007"u8)
            .ShouldBeEmpty();
        Agy().Read("\u001b]9;Question: ja?\u0007\u001b]75010;state=working\u0007"u8).ShouldBeEmpty();
    }

    [Fact]
    public void A_sequence_cut_off_by_another_escape_is_dropped_and_the_next_one_still_read()
    {
        var signals = Codex().Read("\u001b]9;halb\u001b[0m Text \u001b]9;ganz\u0007"u8);

        signals.Select(Text).ShouldBe(["ganz"]);
    }

    [Fact]
    public void A_new_sequence_starting_inside_an_unfinished_one_wins()
    {
        var signals = Codex().Read("\u001b]9;halb\u001b]9;ganz\u0007"u8);

        signals.Select(Text).ShouldBe(["ganz"]);
    }

    [Fact]
    public void An_overlong_sequence_is_skipped_without_losing_the_next_one()
    {
        var reader = Codex();
        var huge = "\u001b]9;" + new string('x', 20_000) + "\u0007";

        reader.Read(Encoding.UTF8.GetBytes(huge)).ShouldBeEmpty();
        reader.Read("\u001b]9;danach\u0007"u8).Select(Text).ShouldBe(["danach"]);
    }

    [Fact]
    public void A_sequence_without_number_or_separator_is_ignored()
    {
        Codex().Read("\u001b]\u0007\u001b];x\u0007\u001b]9\u0007\u001b]neun;x\u0007"u8).ShouldBeEmpty();
    }

    [Fact]
    public void A_status_report_split_in_the_middle_of_a_key_is_still_one_report()
    {
        var reader = Agy();

        reader.Read("\u001b]7501;state=blo"u8).ShouldBeEmpty();
        var signals = reader.Read("cked:kind=question\u001b\\"u8);

        signals.Count.ShouldBe(1);
        signals[0].Payload!.Value.GetProperty("state").GetString().ShouldBe("blocked");
        signals[0].Payload!.Value.GetProperty("kind").GetString().ShouldBe("question");
    }

    [Fact]
    public void A_status_report_keeps_the_first_value_of_a_repeated_key_and_drops_parts_without_a_key()
    {
        var signals = Agy().Read("\u001b]7501;state=working:state=done:=leer:ohne\u0007"u8);

        signals.Count.ShouldBe(1);
        signals[0].Payload!.Value.EnumerateObject().Select(p => $"{p.Name}={p.Value.GetString()}")
            .ShouldBe(["state=working"]);
    }
}
