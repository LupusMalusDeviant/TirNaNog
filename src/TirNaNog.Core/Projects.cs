using System.Globalization;
using System.Text;

namespace TirNaNog.Core;

/// <summary>Git-Stand eines Projektordners (Vertrag 0004, Datentyp Project).</summary>
/// <param name="Branch">null bei losgelöstem HEAD.</param>
/// <param name="Head">Kurzform des Standes; null, solange das Repo keinen Commit hat.</param>
public sealed record ProjectGit(string? Branch, string? Head, bool Dirty);

/// <summary>Was <c>.brokkr/lock.json</c> über ein Projekt sagt.</summary>
public sealed record ProjectBrokkr(string Version, string? Vorlage);

/// <summary>Ein gemerkter Ordner, in dem Sitzungen laufen (Vertrag 0004).</summary>
/// <param name="Exists">false: der Ordner fehlt gerade; das Projekt bleibt stehen.</param>
/// <param name="WorktreeRoot">Ordner für Worktrees; null: neben dem Projekt (Entscheidung E1 a).</param>
/// <param name="Sessions">Laufende Sitzungen in diesem Projekt.</param>
public sealed record Project(
    string Id,
    string Name,
    string Path,
    bool Exists,
    ProjectGit? Git,
    ProjectBrokkr? Brokkr,
    string? WorktreeRoot,
    int Sessions,
    DateTimeOffset LastUsedAt)
{
    /// <summary>
    /// true: das letzte Lesen des Git-Stands blieb ohne Antwort; <see cref="Git"/> ist dann der zuletzt
    /// gelesene Stand oder null, wenn es noch keinen gab. false nach jeder Antwort – auch „kein Repo" –,
    /// solange noch nie gelesen wurde und wenn der Ordner fehlt (Vertrag 0004, N53).
    /// </summary>
    public bool GitUnanswered { get; init; }
}

/// <summary>Ein Arbeitsbaum eines Git-Repos (Vertrag 0004).</summary>
/// <param name="Main">true: der Hauptordner des Repos.</param>
/// <param name="Managed">true: vom Hub angelegt; nur solche entfernt er.</param>
/// <param name="SessionIds">Laufende Sitzungen darin.</param>
public sealed record Worktree(
    string Path,
    string? Branch,
    string? Head,
    bool Main,
    bool Managed,
    bool Dirty,
    IReadOnlyList<string> SessionIds);

/// <summary>Regeln für Projekte ohne Ein- und Ausgabe: Kennungen und die Zuordnung von Ordnern.</summary>
public static class ProjectRules
{
    /// <summary>Die Kennung eines Projekts aus seinem Namen: Kleinbuchstaben, Ziffern, Bindestrich.</summary>
    public static string Slug(string name)
    {
        var slug = Squeeze(name, 40);
        return slug.Length == 0 ? "projekt" : slug;
    }

    /// <summary>Macht eine Kennung eindeutig: <c>name</c>, <c>name-2</c>, <c>name-3</c>, …</summary>
    public static string Unique(string slug, IReadOnlyCollection<string> taken)
    {
        if (!taken.Contains(slug))
        {
            return slug;
        }

        for (var n = 2; ; n++)
        {
            var candidate = $"{slug}-{n.ToString(CultureInfo.InvariantCulture)}";
            if (!taken.Contains(candidate))
            {
                return candidate;
            }
        }
    }

    /// <summary>
    /// Liegt <paramref name="path"/> in <paramref name="folder"/> oder ist es derselbe Ordner? Beide Pfade
    /// müssen vollständig sein; verglichen wird ohne Rücksicht auf Groß- und Kleinschreibung und auf die
    /// Richtung der Trennstriche, weil Git unter Windows Schrägstriche liefert.
    /// </summary>
    public static bool Contains(string folder, string path)
    {
        var outer = Normalize(folder);
        var inner = Normalize(path);
        return inner.Equals(outer, StringComparison.OrdinalIgnoreCase)
            || inner.StartsWith(outer + "/", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Derselbe Ordner, gleich wie er geschrieben ist?</summary>
    public static bool SamePath(string a, string b) =>
        Normalize(a).Equals(Normalize(b), StringComparison.OrdinalIgnoreCase);

    /// <summary>Kleinbuchstaben, Ziffern und einzelne Bindestriche, ohne Bindestrich an den Enden.</summary>
    internal static string Squeeze(string text, int limit)
    {
        var builder = new StringBuilder(text.Length);
        foreach (var raw in text.Normalize(NormalizationForm.FormD))
        {
            var c = char.ToLowerInvariant(raw);
            if (c is (>= 'a' and <= 'z') or (>= '0' and <= '9'))
            {
                builder.Append(c);
            }
            else if (CharUnicodeInfo.GetUnicodeCategory(raw) == UnicodeCategory.NonSpacingMark)
            {
                // Das Zeichen über einem Umlaut fällt weg; der Grundbuchstabe steht schon da.
            }
            else if (builder.Length > 0 && builder[^1] != '-')
            {
                builder.Append('-');
            }
        }

        var slug = builder.ToString().Trim('-');
        return slug.Length <= limit ? slug : slug[..limit].Trim('-');
    }

    private static string Normalize(string path) => path.Replace('\\', '/').TrimEnd('/');
}

/// <summary>Namen für Worktrees und ihre Zweige (Vertrag 0004, Regel 7).</summary>
public static class WorktreeNames
{
    /// <summary>Jeder Zweig, den der Hub anlegt, beginnt so.</summary>
    public const string BranchPrefix = "tnn/";

    public const int MaxLength = 40;

    /// <summary>
    /// Der Name für einen neuen Worktree: was der Nutzer nennt, sonst der Titel der Sitzung, sonst Datum
    /// und vier Zeichen der Sitzungskennung. Immer Kleinbuchstaben, Ziffern und Bindestriche.
    /// </summary>
    public static string Choose(string? name, string? title, DateTimeOffset now, string sessionId)
    {
        foreach (var candidate in (string?[])[name, title])
        {
            if (candidate is not null && ProjectRules.Squeeze(candidate, MaxLength) is { Length: > 0 } slug)
            {
                return slug;
            }
        }

        var tail = sessionId.Length >= 4 ? sessionId[^4..].ToLowerInvariant() : "0000";
        return $"{now.UtcDateTime.ToString("yyyyMMdd", CultureInfo.InvariantCulture)}-{tail}";
    }

    public static string Branch(string name) => BranchPrefix + name;

    /// <summary>
    /// Taugt der Text als Basis für <c>git worktree add</c>? Abgewiesen wird, was Git als Schalter läse,
    /// und alles mit Leer- oder Steuerzeichen.
    /// </summary>
    public static bool IsSafeBase(string value) =>
        value.Length is > 0 and <= 200
        && value[0] != '-'
        && !value.Contains("..", StringComparison.Ordinal)
        && value.All(c => c > ' ' && c != 127 && c is not ('~' or '^' or ':' or '?' or '*' or '[' or '\\'));
}
