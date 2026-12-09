using System.Text;
using TirNaNog.Pty;

namespace TirNaNog.Tests;

/// <summary>Tests für OutputBuffer: der Puffer, aus dem ein später angehängtes Terminal befüllt wird.</summary>
public sealed class OutputBufferTests
{
    private static byte[] Bytes(string text) => Encoding.ASCII.GetBytes(text);

    private static string Text(byte[] bytes) => Encoding.ASCII.GetString(bytes);

    [Fact]
    public void Everything_is_returned_while_it_fits()
    {
        var buffer = new OutputBuffer(16);
        buffer.Append(Bytes("abc"));
        buffer.Append(Bytes("def"));

        Text(buffer.Snapshot()).ShouldBe("abcdef");
    }

    [Fact]
    public void Default_capacity_is_four_mebibytes()
    {
        new OutputBuffer().Capacity.ShouldBe(4 * 1024 * 1024);
    }

    [Fact]
    public void After_overflow_the_snapshot_starts_behind_a_line_end()
    {
        var buffer = new OutputBuffer(10);
        buffer.Append(Bytes("12345\n678"));
        buffer.Append(Bytes("9\nAB"));

        // Im Puffer stehen die letzten zehn Bytes "45\n6789\nAB"; hinter dem ersten Zeilenende beginnt die Kopie.
        Text(buffer.Snapshot()).ShouldBe("6789\nAB");
    }

    [Fact]
    public void After_overflow_without_line_end_the_snapshot_is_empty()
    {
        var buffer = new OutputBuffer(4);
        buffer.Append(Bytes("abcdefgh"));

        buffer.Snapshot().ShouldBeEmpty();
    }

    [Fact]
    public void A_single_write_larger_than_the_buffer_keeps_its_end()
    {
        var buffer = new OutputBuffer(6);
        buffer.Append(Bytes("xxxx\nyz\n12"));

        // Es bleiben die letzten sechs Bytes "\nyz\n12"; hinter dem ersten Zeilenende beginnt die Kopie.
        Text(buffer.Snapshot()).ShouldBe("yz\n12");
    }

    [Fact]
    public void Wrapping_many_small_writes_keeps_the_order()
    {
        var buffer = new OutputBuffer(8);
        for (var i = 0; i < 10; i++)
        {
            buffer.Append(Bytes($"{i}\n"));
        }

        // Zwanzig Bytes geschrieben, acht bleiben: "6\n7\n8\n9\n"; hinter dem ersten Zeilenende beginnt die Kopie.
        Text(buffer.Snapshot()).ShouldBe("7\n8\n9\n");
    }

    [Fact]
    public void Snapshot_never_exceeds_the_capacity()
    {
        var buffer = new OutputBuffer(32);
        for (var i = 0; i < 100; i++)
        {
            buffer.Append(Bytes("zeile\n"));
        }

        buffer.Snapshot().Length.ShouldBeLessThanOrEqualTo(32);
    }
}
