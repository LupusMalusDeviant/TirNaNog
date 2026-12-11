using TirNaNog.Core;

namespace TirNaNog.App.Model;

/// <summary>Die Farbe einer Sperre; zu jedem Ton gibt es in Theme.xaml Schrift, Grund und Rand.</summary>
public enum GateTone
{
    /// <summary>Das Gate hat abgewiesen.</summary>
    Deny,

    /// <summary>Das Gate fragt den Nutzer.</summary>
    Ask,
}

/// <summary>Eine Sperre, wie die Oberfläche sie zeigt (Vertrag 0007, Abschnitt Oberfläche).</summary>
/// <param name="Headline">Ein Satz für eine Überschrift: „codex-gate hat abgewiesen".</param>
/// <param name="Answer">Nur die Antwort: „abgewiesen" oder „fragt nach".</param>
/// <param name="Reason">Der Grund; ohne einen steht hier, dass keiner genannt wurde.</param>
/// <param name="Subject">Was aufgehalten wurde; sonst null.</param>
/// <param name="Meta">Weg und Alter: „Git-Hook · vor 5 min".</param>
public sealed record GateView(
    string Gate,
    GateTone Tone,
    string Headline,
    string Answer,
    string Reason,
    string? Subject,
    string Meta);

/// <summary>
/// Bereitet die Sperren einer Sitzung für Liste und Kontext auf. Ohne Fenster und ohne Farben, damit es sich
/// prüfen lässt; der Hub zeigt nur, er entscheidet nichts.
/// </summary>
public static class GateBoard
{
    public const string NoReason = "Kein Grund genannt.";

    public static GateTone ToneOf(GateDecision decision) => decision == GateDecision.Deny ? GateTone.Deny : GateTone.Ask;

    /// <summary>
    /// Die Sperre, für die in der Zeile der Liste Platz ist: eine Abweisung vor einer Nachfrage, unter
    /// gleichen die neueste. null, wenn nichts sperrt.
    /// </summary>
    public static GateBlock? Leading(Session session) =>
        session.Gates.FirstOrDefault(block => block.Decision == GateDecision.Deny)
        ?? (session.Gates.Count > 0 ? session.Gates[0] : null);

    /// <summary>
    /// Der Text für die Zeile der Liste: „codex-gate · abgewiesen"; sperren mehrere, steht dahinter, wie
    /// viele noch („+1"). null, wenn nichts sperrt.
    /// </summary>
    public static string? RowText(Session session)
    {
        if (Leading(session) is not { } block)
        {
            return null;
        }

        var text = $"{block.Gate} · {GateRules.Label(block.Decision)}";
        return session.Gates.Count > 1 ? $"{text} +{session.Gates.Count - 1}" : text;
    }

    /// <summary>
    /// Was ein Vorleseprogramm zur Zeile sagt: „gesperrt von codex-gate, abgewiesen"; bei mehreren alle
    /// Namen. null, wenn nichts sperrt.
    /// </summary>
    public static string? Spoken(Session session) =>
        session.Gates.Count == 0
            ? null
            : "gesperrt von " + string.Join(" und ", session.Gates.Select(block => $"{block.Gate}, {GateRules.Label(block.Decision)}"));

    /// <summary>Alle Sperren für den Kontext, in der Reihenfolge des Dienstes: die neueste zuerst.</summary>
    public static IReadOnlyList<GateView> Views(Session session, DateTimeOffset now) =>
        [.. session.Gates.Select(block => View(block, now))];

    public static GateView View(GateBlock block, DateTimeOffset now)
    {
        var headline = block.Decision == GateDecision.Deny ? $"{block.Gate} hat abgewiesen" : $"{block.Gate} fragt nach";
        return new GateView(
            block.Gate,
            ToneOf(block.Decision),
            headline,
            GateRules.Label(block.Decision),
            block.Reason.Length == 0 ? NoReason : block.Reason,
            block.Subject,
            $"{GateRules.Label(block.Way)} · {Since(block.At, now)}");
    }

    /// <summary>Das Alter, wie die Oberfläche Dauern nennt: „gerade eben" oder „vor 12 min".</summary>
    private static string Since(DateTimeOffset at, DateTimeOffset now)
    {
        // Die Uhr des Dienstes kann der des Fensters ein Stück voraus sein; ein Alter unter null gibt es nicht.
        var age = now - at;
        var text = Labels.Elapsed(age < TimeSpan.Zero ? TimeSpan.Zero : age);
        if (age < TimeSpan.FromMinutes(1))
        {
            return text;
        }

        // „vor 2 Tagen": hinter „vor" steht die Mehrzahl mit n.
        return text.EndsWith("Tage", StringComparison.Ordinal) ? $"vor {text}n" : $"vor {text}";
    }
}
