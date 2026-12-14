using System.Text.Json;

namespace TirNaNog.Dienst;

/// <summary>
/// Was von der Nutzlast eines Signals in die Aufzeichnung einer Sitzung geht (Vertrag 0003, B5 mit dem
/// Nachtrag vom 2026-12-13): der Wert nur von Feldern, die der Adapter auswertet; von allen anderen der Name
/// und die Art. Die Angaben eines Hooks tragen Eingaben und Ausgaben von Werkzeugen – die gehören in keine
/// Datei des Hubs, auch nicht auf einen Schalter hin.
/// </summary>
public static class SignalRecording
{
    /// <summary>So lang darf ein aufgezeichneter Text höchstens sein; der Hub liest von keinem mehr.</summary>
    public const int TextLimit = 512;

    /// <summary>Steht am Ende eines gekürzten Textes.</summary>
    public const string CutMark = "...";

    /// <summary>
    /// Steht an der Stelle eines Wertes, den der Hub nicht auswertet. Ohne spitze Klammern und Umlaute: die
    /// schriebe JSON als Folge von Ziffern, und die Datei soll sich lesen lassen.
    /// </summary>
    public const string TextKind = "(text)";

    public const string NumberKind = "(zahl)";

    public const string FlagKind = "(wahr|falsch)";

    public const string ObjectKind = "(objekt)";

    public const string ListKind = "(liste)";

    /// <summary>
    /// Schreibt <paramref name="payload"/> so, wie es in die Aufzeichnung darf. <paramref name="fields"/> sind
    /// die ausgewerteten Felder als Pfade mit Punkt (<c>data.form.title</c>). Ein Objekt auf dem Weg zu einem
    /// solchen Feld wird mit seinen Feldnamen geschrieben, jedes andere nur als <see cref="ObjectKind"/>.
    /// </summary>
    public static void Write(Utf8JsonWriter writer, JsonElement payload, IReadOnlyList<string> fields)
    {
        ArgumentNullException.ThrowIfNull(writer);
        ArgumentNullException.ThrowIfNull(fields);
        Write(writer, payload, fields, path: string.Empty);
    }

    private static void Write(Utf8JsonWriter writer, JsonElement value, IReadOnlyList<string> fields, string? path)
    {
        if (value.ValueKind == JsonValueKind.Object && LeadsToField(fields, path))
        {
            writer.WriteStartObject();
            foreach (var property in value.EnumerateObject())
            {
                writer.WritePropertyName(property.Name);

                // Ein Name mit Punkt sähe aus wie ein Pfad und träfe ein Feld, das an anderer Stelle steht. Ein
                // leerer Name ergäbe den Pfad der Wurzel: was darunter liegt, hieße wie ein Feld ganz oben.
                var inner = property.Name.Length == 0 || property.Name.Contains('.', StringComparison.Ordinal)
                    ? null
                    : string.IsNullOrEmpty(path) ? property.Name : path + "." + property.Name;
                Write(writer, property.Value, fields, inner);
            }

            writer.WriteEndObject();
            return;
        }

        if (path is { Length: > 0 } && fields.Contains(path))
        {
            WriteEvaluated(writer, value);
            return;
        }

        WriteKind(writer, value);
    }

    /// <summary>true für die Wurzel und für jedes Objekt, unter dem ein ausgewertetes Feld liegt.</summary>
    private static bool LeadsToField(IReadOnlyList<string> fields, string? path)
    {
        if (path is null)
        {
            return false;
        }

        if (path.Length == 0)
        {
            return true;
        }

        foreach (var field in fields)
        {
            if (field.Length > path.Length + 1
                && field[path.Length] == '.'
                && field.StartsWith(path, StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Der Wert eines ausgewerteten Feldes: Texte gekürzt, Zahlen und Wahrheitswerte wie sie sind, von einer
    /// Liste nur ihr erster Text – mehr liest kein Adapter.
    /// </summary>
    private static void WriteEvaluated(Utf8JsonWriter writer, JsonElement value)
    {
        switch (value.ValueKind)
        {
            case JsonValueKind.String:
                WriteText(writer, value);
                break;
            case JsonValueKind.Number or JsonValueKind.True or JsonValueKind.False or JsonValueKind.Null:
                value.WriteTo(writer);
                break;
            case JsonValueKind.Array:
                writer.WriteStartArray();
                foreach (var item in value.EnumerateArray())
                {
                    if (item.ValueKind == JsonValueKind.String)
                    {
                        WriteText(writer, item);
                        break;
                    }
                }

                writer.WriteEndArray();
                break;
            default:
                WriteKind(writer, value);
                break;
        }
    }

    private static void WriteKind(Utf8JsonWriter writer, JsonElement value)
    {
        switch (value.ValueKind)
        {
            case JsonValueKind.String:
                writer.WriteStringValue(TextKind);
                break;
            case JsonValueKind.Number:
                writer.WriteStringValue(NumberKind);
                break;
            case JsonValueKind.True or JsonValueKind.False:
                writer.WriteStringValue(FlagKind);
                break;
            case JsonValueKind.Object:
                writer.WriteStringValue(ObjectKind);
                break;
            case JsonValueKind.Array:
                writer.WriteStringValue(ListKind);
                break;
            default:
                writer.WriteNullValue();
                break;
        }
    }

    private static void WriteText(Utf8JsonWriter writer, JsonElement value)
    {
        var text = value.GetString()!;
        if (text.Length <= TextLimit)
        {
            // Unverändert, wie er kam.
            value.WriteTo(writer);
            return;
        }

        // Nicht mitten in einem Zeichen aus zwei Hälften enden.
        var end = TextLimit - CutMark.Length;
        if (char.IsHighSurrogate(text[end - 1]))
        {
            end--;
        }

        writer.WriteStringValue(string.Concat(text.AsSpan(0, end), CutMark));
    }
}
