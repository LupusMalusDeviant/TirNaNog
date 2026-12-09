using TirNaNog.Core;

namespace TirNaNog.Tests;

/// <summary>Tests für Ulid: Sitzungskennungen sind 26 Zeichen lang und nach Zeit sortierbar.</summary>
public sealed class UlidTests
{
    private static readonly DateTimeOffset T0 = new(2026, 12, 9, 10, 0, 0, TimeSpan.Zero);

    [Fact]
    public void New_id_is_valid()
    {
        Ulid.IsValid(Ulid.New(T0)).ShouldBeTrue();
    }

    [Fact]
    public void Later_ids_sort_after_earlier_ones()
    {
        var earlier = Ulid.New(T0);
        var later = Ulid.New(T0.AddMilliseconds(1));

        string.CompareOrdinal(earlier, later).ShouldBeLessThan(0);
    }

    [Fact]
    public void Same_time_and_random_give_the_same_id()
    {
        byte[] random = [1, 2, 3, 4, 5, 6, 7, 8, 9, 10];

        Ulid.Create(1234567890123, random).ShouldBe(Ulid.Create(1234567890123, random));
    }

    [Fact]
    public void Known_value_is_encoded_in_crockford_base32()
    {
        // Zeit 0 und zehn Nullbytes: nur Nullen. Zeit 1: die letzte der zehn Zeitstellen ist 1.
        Ulid.Create(0, new byte[10]).ShouldBe(new string('0', 26));
        Ulid.Create(1, new byte[10]).ShouldBe("0000000001" + new string('0', 16));
        Ulid.Create(0, [0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF])
            .ShouldBe(new string('0', 10) + new string('Z', 16));
    }

    [Fact]
    public void Two_ids_in_the_same_millisecond_differ()
    {
        Ulid.New(T0).ShouldNotBe(Ulid.New(T0));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("zu-kurz")]
    [InlineData("01JEXAMPLE000000000000000U")]
    public void Other_text_is_not_a_valid_id(string? text)
    {
        Ulid.IsValid(text).ShouldBeFalse();
    }
}
