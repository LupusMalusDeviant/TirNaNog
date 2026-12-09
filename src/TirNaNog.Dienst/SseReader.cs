using System.Runtime.CompilerServices;
using System.Text;

namespace TirNaNog.Dienst;

/// <summary>
/// Liest einen Ereignisstrom im Format "Server-Sent Events": Zeilen mit <c>data:</c>, eine Leerzeile beendet
/// die Meldung. Alles andere (Kommentare, <c>event:</c>, <c>id:</c>) wird übergangen.
/// </summary>
internal static class SseReader
{
    /// <summary>Größere Meldungen sind keine Zustandsmeldungen; sie werden verworfen.</summary>
    public const int MessageLimit = 1024 * 1024;

    public static async IAsyncEnumerable<string> ReadAsync(
        Stream stream, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        using var reader = new StreamReader(stream, Encoding.UTF8, detectEncodingFromByteOrderMarks: false, leaveOpen: true);
        var data = new StringBuilder();
        var tooLong = false;
        while (await reader.ReadLineAsync(cancellationToken).ConfigureAwait(false) is { } line)
        {
            if (line.Length == 0)
            {
                if (data.Length > 0 && !tooLong)
                {
                    yield return data.ToString();
                }

                data.Clear();
                tooLong = false;
                continue;
            }

            if (!line.StartsWith("data:", StringComparison.Ordinal) || tooLong)
            {
                continue;
            }

            var value = line.AsSpan(5);
            if (value.Length > 0 && value[0] == ' ')
            {
                value = value[1..];
            }

            if (data.Length + value.Length > MessageLimit)
            {
                tooLong = true;
                continue;
            }

            if (data.Length > 0)
            {
                data.Append('\n');
            }

            data.Append(value);
        }
    }
}
