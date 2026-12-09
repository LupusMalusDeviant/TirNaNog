using System.Text;
using TirNaNog.Protocol;

namespace TirNaNog.Tests;

/// <summary>Tests für LineReader: eine Nachricht je Zeile, und eine Grenze für ihre Länge (Vertrag 0002).</summary>
public sealed class LineReaderTests
{
    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    private static LineReader Over(string text, int maxLineBytes = 1024) =>
        new(new MemoryStream(Encoding.UTF8.GetBytes(text)), maxLineBytes);

    private static async Task<string?> NextAsync(LineReader reader) =>
        await reader.ReadLineAsync(Cancel) is { } line ? Encoding.UTF8.GetString(line.Span) : null;

    [Fact]
    public async Task Lines_come_one_by_one_without_their_line_end()
    {
        var reader = Over("eins\nzwei\n");

        (await NextAsync(reader)).ShouldBe("eins");
        (await NextAsync(reader)).ShouldBe("zwei");
        (await NextAsync(reader)).ShouldBeNull();
    }

    [Fact]
    public async Task A_carriage_return_before_the_line_end_is_dropped()
    {
        var reader = Over("eins\r\nzwei\r\n");

        (await NextAsync(reader)).ShouldBe("eins");
        (await NextAsync(reader)).ShouldBe("zwei");
    }

    [Fact]
    public async Task An_empty_line_is_an_empty_line_and_not_the_end()
    {
        var reader = Over("\nnach\n");

        (await NextAsync(reader)).ShouldBe(string.Empty);
        (await NextAsync(reader)).ShouldBe("nach");
    }

    [Fact]
    public async Task A_rest_without_line_end_is_not_a_message()
    {
        var reader = Over("ganz\nhalb");

        (await NextAsync(reader)).ShouldBe("ganz");
        (await NextAsync(reader)).ShouldBeNull();
    }

    [Fact]
    public async Task A_line_longer_than_the_first_buffer_arrives_whole()
    {
        var longLine = new string('x', 50_000);
        var reader = Over(longLine + "\nkurz\n", maxLineBytes: 100_000);

        (await NextAsync(reader)).ShouldBe(longLine);
        (await NextAsync(reader)).ShouldBe("kurz");
    }

    [Fact]
    public async Task Umlauts_split_across_reads_stay_intact()
    {
        // Ein Strom, der Byte für Byte liefert, trennt jedes Mehrbyte-Zeichen.
        var reader = new LineReader(new Trickle(Encoding.UTF8.GetBytes("prüfe Tír na nÓg\n")), 1024);

        (await NextAsync(reader)).ShouldBe("prüfe Tír na nÓg");
    }

    [Fact]
    public async Task A_line_over_the_limit_is_refused()
    {
        var reader = Over(new string('x', 5000) + "\n", maxLineBytes: 100);

        await Should.ThrowAsync<InvalidDataException>(async () => await reader.ReadLineAsync(Cancel));
    }

    [Fact]
    public async Task A_line_exactly_at_the_limit_is_accepted()
    {
        var line = new string('x', 100);
        var reader = Over(line + "\n", maxLineBytes: 100);

        (await NextAsync(reader)).ShouldBe(line);
    }

    private sealed class Trickle(byte[] bytes) : MemoryStream(bytes)
    {
        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default) =>
            base.ReadAsync(buffer[..Math.Min(1, buffer.Length)], cancellationToken);
    }
}
