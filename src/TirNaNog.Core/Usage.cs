using System.Globalization;
using System.Text.Json.Serialization;

namespace TirNaNog.Core;

/// <summary>Auf welchem Weg ein Stand zum Hub kam (Vertrag 0005, Regel 1).</summary>
[JsonConverter(typeof(JsonStringEnumConverter<UsageOrigin>))]
public enum UsageOrigin
{
    /// <summary>Eine laufende Sitzung hat ihn über ihre Statuszeile übergeben.</summary>
    [JsonStringEnumMemberName("statusline")]
    StatusLine,

    /// <summary>Aus einer Datei, die die CLI ohnehin schreibt.</summary>
    [JsonStringEnumMemberName("file")]
    File,

    /// <summary>Aus einem Auskunftsbefehl der CLI, ohne Modell.</summary>
    [JsonStringEnumMemberName("command")]
    Command,
}

[JsonConverter(typeof(JsonStringEnumConverter<UsageState>))]
public enum UsageState
{
    /// <summary>Jünger als <see cref="UsageRules.StaleAfter"/>.</summary>
    [JsonStringEnumMemberName("fresh")]
    Fresh,

    /// <summary>Älter; die Zahlen bleiben stehen, mit ihrem Alter.</summary>
    [JsonStringEnumMemberName("stale")]
    Stale,

    /// <summary>Die CLI könnte einen Stand nennen, es liegt aber keiner vor.</summary>
    [JsonStringEnumMemberName("unknown")]
    Unknown,

    /// <summary>Die CLI nennt kein Kontingent.</summary>
    [JsonStringEnumMemberName("unsupported")]
    Unsupported,
}

/// <summary>Ein Zeitfenster des Kontingents (Vertrag 0005, Datentyp UsageWindow).</summary>
/// <param name="Id">"5h", "week", sonst "&lt;minuten&gt;m" oder der Name, den die CLI nennt.</param>
/// <param name="UsedPercent">0 bis 100, eine Nachkommastelle.</param>
/// <param name="ResetsAt">null, wenn die CLI keine Zeit nennt.</param>
/// <param name="Group">Die Modellgruppe, für die das Fenster gilt (AGY); sonst null.</param>
public sealed record UsageWindow(string Id, double UsedPercent, DateTimeOffset? ResetsAt = null, string? Group = null);

/// <summary>Der Stand eines Abos, wie er über das Protokoll geht (Vertrag 0005, Datentyp UsageReport).</summary>
/// <param name="AsOf">Von wann der Stand ist; null ohne Stand.</param>
/// <param name="Origin">Der Weg, auf dem diese CLI ihren Stand nennt; null, wenn sie keinen nennt.</param>
/// <param name="Plan">Was die CLI zum Tarif sagt.</param>
/// <param name="Problem">Ein Satz, warum es keinen oder nur einen alten Stand gibt.</param>
public sealed record UsageReport(
    string HarnessId,
    UsageState State,
    IReadOnlyList<UsageWindow> Windows,
    DateTimeOffset? AsOf = null,
    UsageOrigin? Origin = null,
    string? Plan = null,
    string? Problem = null);

/// <summary>Was ein Adapter aus seiner Quelle gelesen hat.</summary>
/// <param name="AsOf">Der Zeitpunkt, den die Quelle selbst nennt; null: der Augenblick des Lesens.</param>
public sealed record UsageReading(IReadOnlyList<UsageWindow> Windows, string? Plan = null, DateTimeOffset? AsOf = null);

/// <summary>Regeln für den Verbrauch ohne Ein- und Ausgabe (Vertrag 0005, Regeln 2, 6 und 9).</summary>
public static class UsageRules
{
    /// <summary>Ab diesem Alter gilt ein Stand als alt.</summary>
    public static readonly TimeSpan StaleAfter = TimeSpan.FromMinutes(15);

    public const string FiveHours = "5h";

    public const string Week = "week";

    /// <summary>Längster Name eines Tarifs, einer Gruppe oder eines Fensters.</summary>
    public const int MaxNameLength = 60;

    /// <summary>Der Grund, wenn alle Fenster eines Stands abgelaufen sind (Regel 6).</summary>
    public const string Expired = "Zeitfenster abgelaufen; der neue Stand kommt mit der nächsten Antwort der CLI.";

    /// <summary>Die Kennung eines Fensters aus seiner Dauer.</summary>
    public static string WindowId(int minutes) => minutes switch
    {
        300 => FiveHours,
        10080 => Week,
        _ => minutes.ToString(CultureInfo.InvariantCulture) + "m",
    };

    /// <summary>
    /// Ein Fenster aus dem, was eine Quelle nennt; null, wenn Kennung oder Zahl fehlen oder nicht taugen.
    /// Prozente außerhalb 0 bis 100 werden auf die Grenze gesetzt (Regel 9).
    /// </summary>
    public static UsageWindow? Window(string? id, double? usedPercent, DateTimeOffset? resetsAt = null, string? group = null)
    {
        if (Name(id) is not { } name || usedPercent is not { } percent || !double.IsFinite(percent))
        {
            return null;
        }

        return new UsageWindow(name, Math.Round(Math.Clamp(percent, 0, 100), 1, MidpointRounding.AwayFromZero), resetsAt, Name(group));
    }

    /// <summary>Ein Name aus einer fremden Quelle: ohne Steuerzeichen, gekürzt; null, wenn nichts bleibt.</summary>
    public static string? Name(string? text)
    {
        if (text is null)
        {
            return null;
        }

        var clean = string.Concat(text.Where(c => !char.IsControl(c))).Trim();
        return clean.Length == 0 ? null : clean.Length <= MaxNameLength ? clean : clean[..MaxNameLength];
    }

    /// <summary>Ein Zeitpunkt aus Unix-Sekunden; null, wenn die Zahl keiner ist.</summary>
    public static DateTimeOffset? FromUnixSeconds(double? seconds) =>
        seconds is { } value && double.IsFinite(value) && value is > 0 and < 32_503_680_000
            ? DateTimeOffset.FromUnixTimeSeconds((long)value)
            : null;

    /// <summary>
    /// Der Bericht zu einem gelesenen Stand, wie er jetzt gilt: abgelaufene Fenster fallen weg, das Alter
    /// bestimmt <see cref="UsageState.Fresh"/> oder <see cref="UsageState.Stale"/>. Gerechnet wird nichts.
    /// </summary>
    /// <param name="reading">null: es wurde noch nichts gelesen.</param>
    /// <param name="readAt">Wann gelesen wurde; gilt, wenn die Quelle selbst keine Zeit nennt.</param>
    /// <param name="problem">Warum das letzte Lesen nichts ergab; steht neben einem älteren Stand.</param>
    public static UsageReport Current(
        string harnessId, UsageOrigin origin, UsageReading? reading, DateTimeOffset readAt, string? problem, DateTimeOffset now)
    {
        if (reading is null)
        {
            return new UsageReport(harnessId, UsageState.Unknown, [], Origin: origin, Problem: problem);
        }

        IReadOnlyList<UsageWindow> live = [.. reading.Windows.Where(w => w.ResetsAt is not { } reset || reset > now)];
        if (live.Count == 0)
        {
            return new UsageReport(
                harnessId, UsageState.Unknown, [], Origin: origin, Plan: reading.Plan, Problem: problem ?? Expired);
        }

        var asOf = reading.AsOf ?? readAt;
        var state = now - asOf < StaleAfter ? UsageState.Fresh : UsageState.Stale;
        return new UsageReport(harnessId, state, live, asOf, origin, reading.Plan, problem);
    }

    /// <summary>Der Bericht einer CLI, die kein Kontingent nennt.</summary>
    public static UsageReport Unsupported(string harnessId, string name) =>
        new(harnessId, UsageState.Unsupported, [], Problem: $"{name} nennt kein Kontingent.");

    /// <summary>Wie ein Fenster für Menschen heißt.</summary>
    public static string Label(string id) => id switch
    {
        FiveHours => "5 h",
        Week => "Woche",
        _ => id,
    };

    /// <summary>Die Fenster in einer Zeile, etwa „5 h 10 % · Woche 32 %"; leer ohne Fenster.</summary>
    public static string Line(IReadOnlyList<UsageWindow> windows) =>
        string.Join(" · ", windows.Select(w => $"{Label(w.Id)} {PercentText(w.UsedPercent)}"));

    /// <summary>Eine Prozentzahl ohne Nachkommastelle, etwa „32 %".</summary>
    public static string PercentText(double percent) =>
        Math.Round(percent, MidpointRounding.AwayFromZero).ToString("0", CultureInfo.InvariantCulture) + " %";
}
