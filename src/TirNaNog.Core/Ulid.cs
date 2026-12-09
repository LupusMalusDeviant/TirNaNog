using System.Security.Cryptography;

namespace TirNaNog.Core;

/// <summary>Sitzungskennungen: 26 Zeichen, nach Zeit sortierbar (48 Bit Millisekunden, 80 Bit Zufall).</summary>
public static class Ulid
{
    private const string Alphabet = "0123456789ABCDEFGHJKMNPQRSTVWXYZ";

    public static string New(DateTimeOffset now)
    {
        Span<byte> random = stackalloc byte[10];
        RandomNumberGenerator.Fill(random);
        return Create(now.ToUnixTimeMilliseconds(), random);
    }

    public static string Create(long milliseconds, ReadOnlySpan<byte> random)
    {
        Span<char> chars = stackalloc char[26];

        // Zeit: 48 Bit in 10 Zeichen, höchstwertiges zuerst.
        for (var i = 9; i >= 0; i--)
        {
            chars[i] = Alphabet[(int)(milliseconds & 31)];
            milliseconds >>= 5;
        }

        // Zufall: 80 Bit in 16 Zeichen.
        var bits = 0;
        var value = 0;
        var at = 10;
        foreach (var b in random)
        {
            value = (value << 8) | b;
            bits += 8;
            while (bits >= 5)
            {
                bits -= 5;
                chars[at++] = Alphabet[(value >> bits) & 31];
            }

            value &= (1 << bits) - 1;
        }

        return new string(chars);
    }

    public static bool IsValid(string? text) =>
        text is { Length: 26 } && text.All(c => Alphabet.Contains(c, StringComparison.Ordinal));
}
