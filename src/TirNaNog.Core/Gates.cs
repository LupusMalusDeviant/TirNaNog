using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace TirNaNog.Core;

/// <summary>Wie ein Gate geantwortet hat, als es sperrte (Vertrag 0007).</summary>
[JsonConverter(typeof(JsonStringEnumConverter<GateDecision>))]
public enum GateDecision
{
    /// <summary>Abgewiesen.</summary>
    [JsonStringEnumMemberName("deny")]
    Deny,

    /// <summary>Das Gate fragt den Nutzer.</summary>
    [JsonStringEnumMemberName("ask")]
    Ask,
}

/// <summary>Auf welchem Weg das Gate lief (Vertrag 0007).</summary>
[JsonConverter(typeof(JsonStringEnumConverter<GateWay>))]
public enum GateWay
{
    /// <summary>Als Hook der CLI.</summary>
    [JsonStringEnumMemberName("cli-hook")]
    CliHook,

    /// <summary>Als <c>pre-commit</c> oder <c>pre-push</c> im Repository.</summary>
    [JsonStringEnumMemberName("git-hook")]
    GitHook,
}

/// <summary>Eine offene Sperre an einer Sitzung (Vertrag 0007, Datentyp GateBlock).</summary>
/// <param name="Gate">Name des Gates; die Form prüft <see cref="GateRules.IsName"/>.</param>
/// <param name="Reason">Eine Zeile, höchstens <see cref="GateRules.MaxReason"/> Zeichen; leer, wenn keiner genannt wurde.</param>
/// <param name="Subject">Was aufgehalten wurde, höchstens <see cref="GateRules.MaxSubject"/> Zeichen; sonst null.</param>
public sealed record GateBlock(
    string Gate,
    GateDecision Decision,
    string Reason,
    GateWay Way,
    string? Subject,
    DateTimeOffset At);

/// <summary>
/// Eine Meldung von Brokkr, schon geprüft und bereinigt. <paramref name="Decision"/> ist null, wenn das Gate
/// durchgelassen hat (<c>allow</c>).
/// </summary>
public sealed record GateReport(string Gate, GateDecision? Decision, string Reason, GateWay Way, string? Subject);

/// <summary>
/// Die Regeln 3 und 7 aus Vertrag 0007 als reine Funktionen. Der Hub kennt keine Liste von Gates: jeder Name,
/// der zur Form passt, gilt.
/// </summary>
public static class GateRules
{
    /// <summary>Der Ereignisname, unter dem Brokkr meldet (<c>tirnanog signal --event gate</c>).</summary>
    public const string Event = "gate";

    public const int MaxName = 40;

    public const int MaxReason = 300;

    public const int MaxSubject = 120;

    /// <summary>So viele Sperren führt eine Sitzung höchstens; kommt eine weitere, fällt die älteste.</summary>
    public const int MaxBlocks = 8;

    private const string Ellipsis = "…";

    /// <summary>Kleinbuchstaben, Ziffern und Bindestrich, 1 bis <see cref="MaxName"/> Zeichen.</summary>
    public static bool IsName(string? name)
    {
        if (name is not { Length: >= 1 and <= MaxName })
        {
            return false;
        }

        foreach (var c in name)
        {
            if (c is not ((>= 'a' and <= 'z') or (>= '0' and <= '9') or '-'))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>
    /// Liest eine Meldung. null heißt: verwerfen – kein Objekt, ein Name, der nicht zur Form passt, eine
    /// unbekannte Antwort oder ein unbekannter Weg. Grund und Gegenstand kommen bereinigt zurück (Regel 7).
    /// </summary>
    public static GateReport? Parse(JsonElement? payload)
    {
        if (payload is not { ValueKind: JsonValueKind.Object } body)
        {
            return null;
        }

        var gate = Text(body, "gate");
        if (!IsName(gate))
        {
            return null;
        }

        GateDecision? decision;
        switch (Text(body, "decision"))
        {
            case "deny":
                decision = GateDecision.Deny;
                break;
            case "ask":
                decision = GateDecision.Ask;
                break;
            case "allow":
                decision = null;
                break;
            default:
                return null;
        }

        GateWay way;
        switch (Text(body, "way"))
        {
            case "cli-hook":
                way = GateWay.CliHook;
                break;
            case "git-hook":
                way = GateWay.GitHook;
                break;
            default:
                return null;
        }

        var subject = Clean(Text(body, "subject"), MaxSubject);
        return new GateReport(gate!, decision, Clean(Text(body, "reason"), MaxReason), way, subject.Length == 0 ? null : subject);
    }

    /// <summary>
    /// Regel 3: <c>deny</c> und <c>ask</c> setzen den Eintrag des Gates und ersetzen einen älteren, <c>allow</c>
    /// nimmt ihn weg. Die neueste Sperre steht vorn. Liefert <paramref name="current"/> selbst, wenn sich
    /// nichts ändert.
    /// </summary>
    public static IReadOnlyList<GateBlock> Apply(IReadOnlyList<GateBlock> current, GateReport report, DateTimeOffset now)
    {
        if (report.Decision is not { } decision)
        {
            return Clear(current, report.Gate);
        }

        var next = new List<GateBlock>(current.Count + 1)
        {
            new(report.Gate, decision, report.Reason, report.Way, report.Subject, now),
        };
        next.AddRange(current.Where(block => block.Gate != report.Gate));
        if (next.Count > MaxBlocks)
        {
            next.RemoveRange(MaxBlocks, next.Count - MaxBlocks);
        }

        return next;
    }

    /// <summary>Nimmt die Sperre eines Gates weg. Liefert <paramref name="current"/> selbst, wenn es keine gab.</summary>
    public static IReadOnlyList<GateBlock> Clear(IReadOnlyList<GateBlock> current, string gate) =>
        current.Any(block => block.Gate == gate) ? [.. current.Where(block => block.Gate != gate)] : current;

    /// <summary>
    /// Regel 7: eine Zeile, ohne Steuerzeichen, höchstens <paramref name="max"/> Zeichen. Was länger ist,
    /// endet auf Auslassungspunkte.
    /// </summary>
    public static string Clean(string? text, int max)
    {
        if (string.IsNullOrEmpty(text))
        {
            return string.Empty;
        }

        var cleaned = new StringBuilder(Math.Min(text.Length, max + 1));
        var gap = false;
        foreach (var rune in text.EnumerateRunes())
        {
            // Zeilenwechsel, Tabulatoren und andere Steuerzeichen werden zu einem Abstand; ein Zeichen, das
            // die Zeile umstellt oder unsichtbar ist (Format), fällt ganz weg.
            var category = Rune.GetUnicodeCategory(rune);
            if (category == UnicodeCategory.Format || rune.Value == 0xFFFD)
            {
                continue;
            }

            if (Rune.IsWhiteSpace(rune) || Rune.IsControl(rune)
                || category is UnicodeCategory.LineSeparator or UnicodeCategory.ParagraphSeparator)
            {
                gap = cleaned.Length > 0;
                continue;
            }

            if (gap)
            {
                cleaned.Append(' ');
                gap = false;
            }

            cleaned.Append(rune.ToString());
        }

        if (cleaned.Length <= max)
        {
            return cleaned.ToString();
        }

        // Nicht mitten in einem Zeichen aus zwei Hälften kürzen.
        var cut = max - Ellipsis.Length;
        if (cut > 0 && char.IsHighSurrogate(cleaned[cut - 1]))
        {
            cut--;
        }

        return cleaned.ToString(0, Math.Max(cut, 0)).TrimEnd() + Ellipsis;
    }

    /// <summary>Wie die Antwort des Gates in der Anzeige heißt.</summary>
    public static string Label(GateDecision decision) => decision == GateDecision.Deny ? "abgewiesen" : "fragt nach";

    /// <summary>Wie der Weg in der Anzeige heißt.</summary>
    public static string Label(GateWay way) => way == GateWay.GitHook ? "Git-Hook" : "Hook der CLI";

    /// <summary>Das Alter einer Sperre in einer Einheit: „gerade eben", „5 min", „2 h", „3 d".</summary>
    public static string Age(DateTimeOffset at, DateTimeOffset now)
    {
        var age = now - at;
        if (age < TimeSpan.FromMinutes(1))
        {
            return "gerade eben";
        }

        if (age < TimeSpan.FromHours(1))
        {
            return string.Create(CultureInfo.InvariantCulture, $"{(int)age.TotalMinutes} min");
        }

        return age < TimeSpan.FromDays(1)
            ? string.Create(CultureInfo.InvariantCulture, $"{(int)age.TotalHours} h")
            : string.Create(CultureInfo.InvariantCulture, $"{(int)age.TotalDays} d");
    }

    private static string? Text(JsonElement body, string name) =>
        body.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;
}
