using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using TirNaNog.Core;

namespace TirNaNog.Adapters;

/// <summary>
/// Woher eine CLI den Stand ihres Abos nennt (Vertrag 0005, Regel 2). Der Adapter liest und startet nichts:
/// er sagt dem Dienst, wo die Quelle liegt, und deutet, was der Dienst ihm daraus reicht.
/// </summary>
public abstract partial class UsageSource
{
    /// <summary>So lang darf der Grund höchstens sein, den eine fremde Ausgabe liefert.</summary>
    public const int ProblemLimit = 200;

    public abstract UsageOrigin Origin { get; }

    /// <summary>
    /// Die erste Zeile einer fremden Ausgabe als Grund: gekürzt und ohne Adressen, denn im Bericht steht
    /// nichts Persönliches (Regel 8). null, wenn die Ausgabe leer ist.
    /// </summary>
    public static string? Trouble(string? output)
    {
        var line = output?.Split('\n').Select(l => l.Trim()).FirstOrDefault(l => l.Length > 0);
        if (line is null)
        {
            return null;
        }

        line = Address().Replace(string.Concat(line.Where(c => !char.IsControl(c))), "<Adresse>");
        return line.Length <= ProblemLimit ? line : line[..ProblemLimit] + "…";
    }

    /// <summary>Ein Zeitpunkt in ISO-Schreibweise; null, wenn der Text keiner ist.</summary>
    protected static DateTimeOffset? Time(string? text) =>
        DateTimeOffset.TryParse(
            text, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var time)
            ? time
            : null;

    [GeneratedRegex(@"[^\s@<>]+@[^\s@<>]+")]
    private static partial Regex Address();
}

/// <summary>Die CLI reicht den Stand bei jedem Zug an einen Befehl ihrer Statuszeile.</summary>
public abstract class StatusLineUsage : UsageSource
{
    public sealed override UsageOrigin Origin => UsageOrigin.StatusLine;

    /// <summary>
    /// Die Dateien, in denen der Nutzer eine eigene Statuszeile gesetzt haben kann (V1 a): die seines
    /// Benutzerordners und die des Ordners, in dem die Sitzung startet. Der Dienst liest sie nur.
    /// </summary>
    public abstract IReadOnlyList<string> SettingsFiles(string home, string cwd, Func<string, string?> variable);

    /// <summary>true, wenn der Inhalt einer Einstellungsdatei eine Statuszeile setzt.</summary>
    public abstract bool HasStatusLine(string settings);

    /// <summary>Deutet, was die CLI der Statuszeile reicht; null, wenn kein Kontingent dabei ist.</summary>
    public abstract UsageReading? Read(JsonElement? statusLine);
}

/// <summary>Die CLI schreibt den Stand in ihre eigenen Sitzungsdateien; der Dienst liest deren Ende.</summary>
public abstract class FileUsage : UsageSource
{
    public sealed override UsageOrigin Origin => UsageOrigin.File;

    /// <summary>So viel vom Ende einer Datei liest der Dienst höchstens (Regel 4).</summary>
    public virtual int TailBytes => 512 * 1024;

    /// <summary>Der Ordner, unter dem die Dateien liegen, auch in Unterordnern.</summary>
    public abstract string Folder(string home, Func<string, string?> variable);

    /// <summary>Das Muster der Dateinamen.</summary>
    public abstract string Pattern { get; }

    /// <summary>Deutet das Ende einer Datei; null, wenn dort kein Stand steht.</summary>
    public abstract UsageReading? Read(string tail);
}

/// <summary>Die CLI nennt den Stand auf einen Auskunftsbefehl hin, ohne Modell.</summary>
public abstract class CommandUsage : UsageSource
{
    public sealed override UsageOrigin Origin => UsageOrigin.Command;

    /// <summary>Die Argumente des Auskunftsbefehls.</summary>
    public abstract IReadOnlyList<string> Arguments { get; }

    /// <summary>So lange darf der Befehl laufen (Regel 5).</summary>
    public virtual TimeSpan Timeout => TimeSpan.FromSeconds(15);

    /// <summary>Deutet die Ausgabe des Befehls; null mit einem Grund, wenn sie keinen Stand nennt.</summary>
    public abstract UsageReading? Read(string output, out string? problem);
}
