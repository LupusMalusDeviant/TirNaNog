using System.Buffers;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace TirNaNog.Adapters;

/// <summary>
/// Liest einzelne Angaben aus der Nutzlast eines Signals und baut Nutzlasten für Signale aus dem
/// Terminal-Strom. Was hier herauskommt, darf in <c>Detail</c> stehen; die Nutzlast selbst nie.
/// </summary>
internal static partial class Payload
{
    /// <summary>So lang darf ein Detail höchstens sein (Vertrag 0003, B3).</summary>
    public const int DetailLimit = 120;

    /// <summary>Ein Textfeld der obersten Ebene; null, wenn es fehlt oder kein Text ist.</summary>
    public static string? Text(JsonElement? payload, string name) =>
        payload is { ValueKind: JsonValueKind.Object } o
        && o.TryGetProperty(name, out var value)
        && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;

    /// <summary>Ein Objekt der obersten Ebene; null, wenn es fehlt.</summary>
    public static JsonElement? Object(JsonElement? payload, string name) =>
        payload is { ValueKind: JsonValueKind.Object } o
        && o.TryGetProperty(name, out var value)
        && value.ValueKind == JsonValueKind.Object
            ? value
            : null;

    /// <summary>Eine Zahl der obersten Ebene; null, wenn sie fehlt oder keine Zahl ist.</summary>
    public static double? Number(JsonElement? payload, string name) =>
        payload is { ValueKind: JsonValueKind.Object } o
        && o.TryGetProperty(name, out var value)
        && value.ValueKind == JsonValueKind.Number
        && value.TryGetDouble(out var number)
            ? number
            : null;

    /// <summary>Eine Liste der obersten Ebene; leer, wenn sie fehlt.</summary>
    public static IEnumerable<JsonElement> Items(JsonElement? payload, string name) =>
        payload is { ValueKind: JsonValueKind.Object } o
        && o.TryGetProperty(name, out var value)
        && value.ValueKind == JsonValueKind.Array
            ? value.EnumerateArray()
            : [];

    /// <summary>true nur, wenn das Feld da ist und wahr.</summary>
    public static bool Flag(JsonElement? payload, string name) =>
        payload is { ValueKind: JsonValueKind.Object } o
        && o.TryGetProperty(name, out var value)
        && value.ValueKind == JsonValueKind.True;

    /// <summary>Der erste Text einer Liste der obersten Ebene; null, wenn es keinen gibt.</summary>
    public static string? FirstOf(JsonElement? payload, string name)
    {
        if (payload is { ValueKind: JsonValueKind.Object } o
            && o.TryGetProperty(name, out var list)
            && list.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in list.EnumerateArray())
            {
                if (item.ValueKind == JsonValueKind.String)
                {
                    return item.GetString();
                }
            }
        }

        return null;
    }

    /// <summary>
    /// Eine Kennung, die später als Argument an die CLI geht. Nur was wie eine Kennung aussieht, kommt
    /// durch: ein Signal darf dem Start beim Fortsetzen keinen Schalter unterschieben.
    /// </summary>
    public static string? Id(JsonElement? payload, string name)
    {
        var text = Text(payload, name);
        return IsId(text) ? text : null;
    }

    public static bool IsId(string? text) => text is not null && IdPattern().IsMatch(text);

    /// <summary>Eine Kennung in der Form einer UUID, sonst null.</summary>
    public static string? Uuid(JsonElement? payload, string name)
    {
        var text = Text(payload, name);
        return IsUuid(text) ? text : null;
    }

    public static bool IsUuid(string? text) => Guid.TryParseExact(text, "D", out _);

    /// <summary>Eine Zeile, ohne Steuerzeichen, höchstens <see cref="DetailLimit"/> Zeichen; null, wenn leer.</summary>
    public static string? Clip(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        var line = new StringBuilder(Math.Min(text.Length, DetailLimit));
        var gap = false;
        foreach (var c in text.AsSpan().Trim())
        {
            if (char.IsControl(c) || char.IsWhiteSpace(c))
            {
                gap = line.Length > 0;
                continue;
            }

            if (gap)
            {
                line.Append(' ');
                gap = false;
            }

            line.Append(c);
            if (line.Length > DetailLimit)
            {
                break;
            }
        }

        if (line.Length > DetailLimit)
        {
            line.Length = DetailLimit - 1;
            line.Append('…');
        }

        return line.Length == 0 ? null : line.ToString();
    }

    /// <summary>Fügt zwei Teile eines Details zusammen; fehlt einer, bleibt der andere.</summary>
    public static string? Join(string? head, string? tail) =>
        (string.IsNullOrWhiteSpace(head), string.IsNullOrWhiteSpace(tail)) switch
        {
            (true, true) => null,
            (true, false) => Clip(tail),
            (false, true) => Clip(head),
            _ => Clip($"{head}: {tail}"),
        };

    /// <summary>Baut die Nutzlast eines Signals aus dem Terminal-Strom: ein Objekt aus Texten.</summary>
    public static JsonElement From(IEnumerable<KeyValuePair<string, string>> fields)
    {
        var buffer = new ArrayBufferWriter<byte>();
        using (var writer = new Utf8JsonWriter(buffer))
        {
            writer.WriteStartObject();
            foreach (var (name, value) in fields)
            {
                writer.WriteString(name, value);
            }

            writer.WriteEndObject();
        }

        using var document = JsonDocument.Parse(buffer.WrittenMemory);
        return document.RootElement.Clone();
    }

    /// <summary>Liest eine Nutzlast aus Text; null, wenn der Text kein JSON-Objekt ist.</summary>
    public static JsonElement? Parse(string json)
    {
        try
        {
            using var document = JsonDocument.Parse(json);
            return document.RootElement.ValueKind == JsonValueKind.Object ? document.RootElement.Clone() : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    [GeneratedRegex(@"^[A-Za-z0-9][A-Za-z0-9_.\-]{0,127}$")]
    private static partial Regex IdPattern();
}
