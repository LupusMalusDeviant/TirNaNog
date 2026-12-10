using System.Globalization;
using TirNaNog.Core;

namespace TirNaNog.App.Model;

/// <summary>Wie voll ein Zeitfenster ist; ab 80 % und ab 95 % hebt die Oberfläche es hervor (Vertrag 0005, V5 a).</summary>
public enum UsageLevel
{
    Normal,
    Warn,
    Critical,
}

/// <summary>Ein Feld der Leiste oben: eine CLI mit dem, was von ihrem Abo verbraucht ist.</summary>
/// <param name="Text">Die Fenster in einer Zeile, etwa „5 h 10 % · Woche 32 %"; ohne Stand ein Strich.</param>
/// <param name="Note">Das Alter eines alten Stands, etwa „17 min alt"; sonst null.</param>
/// <param name="Old">Der Stand ist älter als 15 Minuten.</param>
/// <param name="Known">false: es gibt keinen Stand; warum, steht im Aufklappfeld.</param>
public sealed record UsageMeter(string HarnessId, string Name, string Text, string? Note, UsageLevel Level, bool Old, bool Known)
{
    /// <summary>Wie ein Vorleseprogramm das Feld nennt.</summary>
    public string Spoken
    {
        get
        {
            var level = Level switch
            {
                UsageLevel.Critical => ", fast aufgebraucht",
                UsageLevel.Warn => ", hoch",
                _ => string.Empty,
            };
            var text = Known ? Text.Replace(" · ", ", ", StringComparison.Ordinal) : "kein Stand";
            return $"Verbrauch {Name}: {text}{level}{(Note is null ? string.Empty : $", {Note}")}";
        }
    }
}

/// <summary>Ein Zeitfenster im Aufklappfeld.</summary>
/// <param name="Share">Der verbrauchte Anteil, 0 bis 1, für die Länge des Balkens.</param>
/// <param name="Reset">Wann es sich zurücksetzt, etwa „zurück 14:33"; leer, wenn die CLI keine Zeit nennt.</param>
public sealed record UsageBar(string Label, string Percent, double Share, UsageLevel Level, string Reset);

/// <summary>Die Fenster einer Modellgruppe; ohne Gruppe ist der Name null.</summary>
public sealed record UsageGroup(string? Name, IReadOnlyList<UsageBar> Bars);

/// <summary>Was das Aufklappfeld zu einer CLI zeigt.</summary>
/// <param name="Stand">Von wann der Stand ist und woher er kommt.</param>
/// <param name="Problem">Warum es keinen oder nur einen alten Stand gibt.</param>
/// <param name="CanRefresh">Der Dienst kann diese Quelle neu lesen.</param>
/// <param name="Hint">Was statt „Neu lesen" gilt, wenn sich die Quelle nicht anstoßen lässt.</param>
/// <param name="Others">Die CLIs, die kein Kontingent nennen, je ein Satz.</param>
public sealed record UsageDetail(
    string HarnessId,
    string Title,
    string? Plan,
    string Stand,
    string? Problem,
    IReadOnlyList<UsageGroup> Groups,
    bool CanRefresh,
    string? Hint,
    IReadOnlyList<string> Others);

/// <summary>
/// Was die Oberfläche über den Verbrauch weiß: der Stand aus usage.list, fortgeschrieben mit usage.changed.
/// Die Zahlen sind die des Dienstes; hier wird nichts gerechnet, nur benannt. Gehört dem Fenster und wird
/// nur von dessen Thread benutzt.
/// </summary>
public sealed class UsageBoard
{
    /// <summary>Ab hier ist ein Fenster hoch.</summary>
    public const double WarnFrom = 80;

    /// <summary>Ab hier ist ein Fenster fast aufgebraucht.</summary>
    public const double CriticalFrom = 95;

    private static readonly string[] Weekdays = ["So", "Mo", "Di", "Mi", "Do", "Fr", "Sa"];

    private readonly List<UsageReport> _reports = [];

    public int Count => _reports.Count;

    public UsageReport? Find(string? harnessId) => _reports.FirstOrDefault(r => r.HarnessId == harnessId);

    /// <summary>Der Stand aus usage.list oder usage.refresh ersetzt alles Bisherige; die Reihenfolge ist die des Dienstes.</summary>
    public void Replace(IEnumerable<UsageReport> reports)
    {
        _reports.Clear();
        _reports.AddRange(reports);
    }

    /// <summary>usage.changed: der Bericht einer CLI, an ihrer Stelle in der Liste.</summary>
    public void Apply(UsageReport report)
    {
        var index = _reports.FindIndex(r => r.HarnessId == report.HarnessId);
        if (index < 0)
        {
            _reports.Add(report);
        }
        else
        {
            _reports[index] = report;
        }
    }

    /// <summary>Ohne Verbindung zum Dienst weiß die Oberfläche nichts.</summary>
    public void Clear() => _reports.Clear();

    public static UsageLevel Level(double usedPercent) =>
        usedPercent >= CriticalFrom ? UsageLevel.Critical : usedPercent >= WarnFrom ? UsageLevel.Warn : UsageLevel.Normal;

    /// <summary>
    /// Die Felder der Leiste: eines je CLI, die ein Kontingent nennen kann. Zwei Fenster stehen beide da; bei
    /// mehr Fenstern, bei Modellgruppen und wenn es eng ist (<paramref name="compact"/>), nur das vollste.
    /// Die Farbe richtet sich immer nach dem vollsten.
    /// </summary>
    /// <param name="name">Wie eine CLI heißt; die Kennung, wenn die Oberfläche es nicht weiß.</param>
    public IReadOnlyList<UsageMeter> Meters(Func<string, string?> name, DateTimeOffset now, bool compact)
    {
        var meters = new List<UsageMeter>();
        foreach (var report in _reports)
        {
            if (report.State == UsageState.Unsupported)
            {
                continue;
            }

            var title = name(report.HarnessId) ?? report.HarnessId;
            if (report.Windows.Count == 0)
            {
                meters.Add(new UsageMeter(report.HarnessId, title, "–", null, UsageLevel.Normal, Old: false, Known: false));
                continue;
            }

            var fullest = report.Windows.MaxBy(w => w.UsedPercent)!;
            var onlyFullest = compact || report.Windows.Count > 2 || report.Windows.Any(w => w.Group is not null);
            IReadOnlyList<UsageWindow> shown = onlyFullest ? [fullest] : report.Windows;
            var old = report.State == UsageState.Stale;
            var note = old && !compact && report.AsOf is { } asOf ? $"{Labels.Elapsed(now - asOf)} alt" : null;
            meters.Add(new UsageMeter(
                report.HarnessId, title, UsageRules.Line(shown), note, Level(fullest.UsedPercent), old, Known: true));
        }

        return meters;
    }

    /// <summary>Das Aufklappfeld zu einer CLI; null, wenn die Liste sie nicht führt.</summary>
    /// <param name="zone">In welcher Zeit die Uhrzeiten stehen: die des Rechners.</param>
    public UsageDetail? Detail(string? harnessId, Func<string, string?> name, DateTimeOffset now, TimeZoneInfo zone)
    {
        if (Find(harnessId) is not { } report)
        {
            return null;
        }

        var groups = new List<UsageGroup>();
        foreach (var window in report.Windows)
        {
            if (groups.Count == 0 || groups[^1].Name != window.Group)
            {
                groups.Add(new UsageGroup(window.Group, new List<UsageBar>()));
            }

            ((List<UsageBar>)groups[^1].Bars).Add(new UsageBar(
                UsageRules.Label(window.Id),
                UsageRules.PercentText(window.UsedPercent),
                Math.Clamp(window.UsedPercent / 100, 0, 1),
                Level(window.UsedPercent),
                Reset(window, now, zone)));
        }

        return new UsageDetail(
            report.HarnessId,
            name(report.HarnessId) ?? report.HarnessId,
            report.Plan,
            Stand(report, now, zone),
            report.Problem,
            groups,
            CanRefresh: report.Origin is UsageOrigin.File or UsageOrigin.Command,
            // Steht schon ein Grund da, sagt er dasselbe; zweimal muss es niemand lesen.
            Hint: report.Origin == UsageOrigin.StatusLine && report.Problem is null
                ? "Lässt sich nicht anstoßen: der Stand kommt mit jeder Antwort einer Abo-Sitzung des Hubs."
                : null,
            Others: [.. _reports.Where(r => r.State == UsageState.Unsupported && r.Problem is not null).Select(r => r.Problem!)]);
    }

    /// <summary>Von wann der Stand ist und woher er kommt, etwa „Stand von 10:31 · aus den Sitzungsdateien".</summary>
    public static string Stand(UsageReport report, DateTimeOffset now, TimeZoneInfo zone)
    {
        var origin = report.Origin switch
        {
            UsageOrigin.StatusLine => "aus der Statuszeile",
            UsageOrigin.File => "aus den Sitzungsdateien",
            UsageOrigin.Command => "aus der Auskunft der CLI",
            _ => null,
        };
        var age = report.State switch
        {
            UsageState.Fresh when report.AsOf is { } asOf => $"Stand von {Time(asOf, now, zone)}",
            UsageState.Stale when report.AsOf is { } asOf => $"alt, von {Time(asOf, now, zone)}",
            UsageState.Unsupported => "kein Kontingent",
            _ => "kein Stand",
        };
        return origin is null ? age : $"{age} · {origin}";
    }

    /// <summary>Wann sich ein Fenster zurücksetzt; ein Fenster ohne Zeit und ohne Verbrauch ist unbenutzt.</summary>
    public static string Reset(UsageWindow window, DateTimeOffset now, TimeZoneInfo zone) => window.ResetsAt switch
    {
        { } reset => $"zurück {Time(reset, now, zone)}",
        null when window.UsedPercent <= 0 => "unbenutzt",
        _ => string.Empty,
    };

    /// <summary>
    /// Ein Zeitpunkt, so kurz es eindeutig geht: heute nur die Uhrzeit, in den nächsten sechs Tagen mit
    /// Wochentag, sonst mit Datum.
    /// </summary>
    public static string Time(DateTimeOffset time, DateTimeOffset now, TimeZoneInfo zone)
    {
        var local = TimeZoneInfo.ConvertTime(time, zone);
        var today = TimeZoneInfo.ConvertTime(now, zone).Date;
        var clock = local.ToString("HH:mm", CultureInfo.InvariantCulture);
        var days = (local.Date - today).Days;
        return days switch
        {
            0 => clock,
            > 0 and < 7 => $"{Weekdays[(int)local.DayOfWeek]} {clock}",
            _ => $"{local.ToString("dd.MM.", CultureInfo.InvariantCulture)} {clock}",
        };
    }
}
