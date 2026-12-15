using System.Globalization;
using TirNaNog.Core;

namespace TirNaNog.App.Model;

/// <summary>
/// Was die Oberfläche über die Projekte weiß: der Stand aus project.list, fortgeschrieben mit jeder
/// Mitteilung des Dienstes. Gehört dem Fenster und wird nur von dessen Thread benutzt.
/// </summary>
public sealed class ProjectBoard
{
    private readonly Dictionary<string, Project> _projects = new(StringComparer.Ordinal);

    public int Count => _projects.Count;

    /// <summary>Die Projekte nach Namen; die Liste springt nicht, wenn sich ein Stand ändert.</summary>
    public IReadOnlyList<Project> Ordered() =>
    [
        .. _projects.Values
            .OrderBy(p => p.Name, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(p => p.Id, StringComparer.Ordinal),
    ];

    public Project? Find(string? projectId) =>
        projectId is not null && _projects.TryGetValue(projectId, out var project) ? project : null;

    /// <summary>Der Stand aus project.list ersetzt alles Bisherige.</summary>
    public void Replace(IEnumerable<Project> projects)
    {
        _projects.Clear();
        foreach (var project in projects)
        {
            _projects[project.Id] = project;
        }
    }

    /// <summary>project.changed: neu oder geändert.</summary>
    public void Apply(Project project) => _projects[project.Id] = project;

    /// <summary>project.removed.</summary>
    public void Remove(string projectId) => _projects.Remove(projectId);

    /// <summary>Welches Projekt nach einer Änderung gezeigt wird: das bisherige, solange es es gibt; sonst das erste.</summary>
    public string? Selection(string? current)
    {
        if (Find(current) is not null)
        {
            return current;
        }

        var ordered = Ordered();
        return ordered.Count > 0 ? ordered[0].Id : null;
    }
}

/// <summary>Eine Zeile der Worktree-Tabelle eines Projekts, mit dem, was sich an ihr tun lässt.</summary>
/// <param name="Folder">„Hauptordner", der kurze Name eines Worktrees am üblichen Ort, sonst der ganze Pfad.</param>
/// <param name="State">„sauber" oder „ungesichert".</param>
/// <param name="Sessions">Titel der laufenden Sitzungen darin, oder ein Strich.</param>
/// <param name="CanStart">Eine neue Sitzung darin anbieten: kein Hauptordner, und es läuft noch keine darin.</param>
/// <param name="CanRemove">Entfernen anbieten (Vertrag 0004, Regel 9): vom Hub angelegt und ohne laufende Sitzung.</param>
/// <param name="Note">Warum sich die Zeile nicht entfernen lässt; leer beim Hauptordner und wenn es geht.</param>
public sealed record WorktreeLine(
    string Path,
    string Folder,
    string Branch,
    string Head,
    bool Dirty,
    string State,
    string Sessions,
    bool CanStart,
    bool CanRemove,
    string? Note)
{
    /// <summary>Wie ein Vorleseprogramm die Zeile nennt.</summary>
    public string Spoken => $"{Folder}, Zweig {Branch}, {State}";
}

/// <summary>
/// Eine Zeile in der Liste der Projekte. <see cref="Unanswered"/>: git hat zuletzt nicht geantwortet, und
/// die Zeile trägt ein Warnzeichen (Vertrag 0004, N53 g).
/// </summary>
public sealed record ProjectRow(string Id, string Name, string Path, string Git, string Count, bool Unanswered)
{
    /// <summary>Wie ein Vorleseprogramm die Zeile nennt; den Hinweis nennt es mit, das Warnzeichen liest es nicht.</summary>
    public string Spoken => Unanswered ? $"{Name}, {Git}, git antwortet nicht, {Count}" : $"{Name}, {Git}, {Count}";

    public static ProjectRow Of(Project project) => new(
        project.Id,
        project.Name,
        project.Path,
        ProjectText.GitLine(project),
        ProjectText.SessionCount(project.Sessions),
        ProjectText.GitNote(project) is not null);
}

/// <summary>Wie die Oberfläche Projekte und Worktrees nennt. An einer Stelle, damit es überall gleich heißt.</summary>
public static class ProjectText
{
    public const string MainFolder = "Hauptordner";

    public const string NoRepository = "kein Git-Repo";

    /// <summary>Statt <see cref="NoRepository"/>, wenn git noch nie geantwortet hat.</summary>
    public const string UnknownGit = "Git-Stand unbekannt";

    /// <summary>Unter „Worktrees", wenn git dem Laden der Tabelle nicht geantwortet hat (Vertrag 0004, N54 f).</summary>
    public const string WorktreesUnread = "git antwortet gerade nicht. Die Worktrees lassen sich im Augenblick nicht lesen.";

    /// <summary>Ab dieser Länge wird ein Pfad außerhalb des üblichen Orts auf seine letzten zwei Teile gekürzt.</summary>
    private const int LongPath = 36;

    /// <summary>Die Zeile unter dem Namen eines Projekts: Zweig und ob etwas ungesichert ist.</summary>
    public static string GitLine(Project project)
    {
        if (!project.Exists)
        {
            return "Ordner fehlt";
        }

        if (project.Git is not { } git)
        {
            // Ohne Antwort weiß der Hub nicht, ob der Ordner ein Repo ist (N53 h).
            return project.GitUnanswered ? UnknownGit : NoRepository;
        }

        var where = git.Branch is { } branch ? $"Zweig {branch}" : git.Head is { } head ? $"Stand {head}, ohne Zweig" : "noch ohne Commit";
        var state = git.Dirty ? $"{where} · ungesichert" : where;
        return project.GitUnanswered ? $"{state} · zuletzt gelesen" : state;
    }

    /// <summary>
    /// Der Hinweis, solange git nicht antwortet; sonst null. Er sagt, was der Hub weiß – nicht „veraltet",
    /// denn ob sich etwas geändert hat, weiß er nicht (Vertrag 0004, N53 g).
    /// </summary>
    public static string? GitNote(Project project) =>
        !project.Exists || !project.GitUnanswered ? null
        : project.Git is null ? "git antwortet gerade nicht. Der Git-Stand ist noch nicht gelesen."
        : "git antwortet gerade nicht. Gezeigt wird der zuletzt gelesene Stand.";

    /// <summary>„–", „1 Sitzung", „3 Sitzungen".</summary>
    public static string SessionCount(int count) => count switch
    {
        <= 0 => "–",
        1 => "1 Sitzung",
        _ => string.Create(CultureInfo.InvariantCulture, $"{count} Sitzungen"),
    };

    /// <summary>Worüber ein Profil oder eine Sitzung läuft, in den Worten des Vertrags 0004.</summary>
    public static string Billing(Billing billing) => billing switch
    {
        Core.Billing.Subscription => "dein Abo",
        Core.Billing.Remote => "über die Quelle ins Netz",
        Core.Billing.Unknown => "eigene Anmeldung der CLI",
        _ => "lokal",
    };

    /// <summary>
    /// Worüber eine Sitzung läuft: was der Dienst beim Start festgehalten hat, sonst (Sitzungen aus einer
    /// älteren Fassung) was ihr Profil heute sagt; leer, wenn es beides nicht gibt.
    /// </summary>
    public static string RunsOn(Session session, Profile? profile) =>
        (session.Billing ?? profile?.Billing) is { } billing ? Billing(billing) : string.Empty;

    /// <summary>Warum ein Projekt keine Worktrees anbietet; leer, wenn es geht.</summary>
    public static string? NoWorktrees(Project project) =>
        !project.Exists ? "Der Ordner fehlt. Liegt er auf einem Laufwerk, das gerade nicht da ist?"
        : project.Git is not null ? null
        : project.GitUnanswered ? "git antwortet gerade nicht: Worktrees sind hier erst wählbar, wenn der Git-Stand gelesen ist."
        : "Kein Git-Repo, oder git ist nicht installiert: Worktrees sind hier nicht wählbar.";

    /// <summary>Wo eine Sitzung des Projekts arbeitet: im Hauptordner, in einem Worktree (genannt beim Zweig) oder in einem Unterordner.</summary>
    public static string Where(Session session, Project project, IReadOnlyList<Worktree> worktrees)
    {
        if (session.Worktree is { } path)
        {
            return worktrees.FirstOrDefault(w => ProjectRules.SamePath(w.Path, path))?.Branch ?? LastPart(path);
        }

        return ProjectRules.SamePath(session.Cwd, project.Path) ? MainFolder : LastPart(session.Cwd);
    }

    /// <summary>Der Ordner eines Worktrees, so kurz wie eindeutig: am üblichen Ort nur sein Name.</summary>
    public static string Folder(Worktree worktree, Project project)
    {
        if (worktree.Main)
        {
            return MainFolder;
        }

        var separator = worktree.Path.Contains('\\') ? '\\' : '/';
        var root = project.WorktreeRoot ?? project.Path.TrimEnd('\\', '/') + ".worktrees";
        if (ProjectRules.Contains(root, worktree.Path) && !ProjectRules.SamePath(root, worktree.Path))
        {
            return $"…{separator}{LastPart(worktree.Path)}";
        }

        // Ein Worktree an anderem Ort: bei einem langen Pfad sagen die letzten zwei Teile mehr als der Anfang.
        var trimmed = worktree.Path.TrimEnd('\\', '/');
        if (trimmed.Length <= LongPath)
        {
            return worktree.Path;
        }

        var name = LastPart(trimmed);
        var parent = LastPart(trimmed[..^name.Length]);
        return parent.Length > 0 && parent != name ? $"…{separator}{parent}{separator}{name}" : $"…{separator}{name}";
    }

    /// <summary>Die Tabelle der Worktrees eines Projekts, wie git sie nennt: der Hauptordner zuerst.</summary>
    /// <param name="titleOf">Titel einer Sitzung zu ihrer Kennung; null, wenn die Oberfläche sie nicht kennt.</param>
    public static IReadOnlyList<WorktreeLine> Lines(
        Project project, IReadOnlyList<Worktree> worktrees, Func<string, string?> titleOf) =>
    [
        .. worktrees.Select(w =>
        {
            var busy = w.SessionIds.Count > 0;
            var titles = w.SessionIds.Select(id => titleOf(id) ?? id).ToList();
            return new WorktreeLine(
                w.Path,
                Folder(w, project),
                w.Branch ?? "ohne Zweig",
                w.Head ?? "–",
                w.Dirty,
                w.Dirty ? "ungesichert" : "sauber",
                busy ? string.Join(", ", titles) : "–",
                CanStart: !w.Main && !busy,
                CanRemove: !w.Main && w.Managed && !busy,
                Note: w.Main ? null : !w.Managed ? "nicht vom Hub angelegt" : busy ? "Sitzung läuft darin" : null);
        }),
    ];

    /// <summary>Die Rückfrage vor dem Entfernen eines Worktrees mit ungesicherten Änderungen (Regel 9).</summary>
    public static string ForceQuestion(string folder, IReadOnlyList<string> files, int shown = 12)
    {
        var list = string.Join(Environment.NewLine, files.Take(shown).Select(f => "  " + f));
        var more = files.Count > shown
            ? Environment.NewLine + string.Create(CultureInfo.InvariantCulture, $"  … und {files.Count - shown} weitere")
            : string.Empty;
        var count = files.Count == 1 ? "1 Datei ist" : string.Create(CultureInfo.InvariantCulture, $"{files.Count} Dateien sind");
        return $"Im Worktree {folder} {count} nicht gesichert:{Environment.NewLine}{Environment.NewLine}{list}{more}"
            + $"{Environment.NewLine}{Environment.NewLine}Trotzdem entfernen? Die Änderungen gehen verloren; der Zweig bleibt stehen.";
    }

    /// <summary>Der letzte Teil eines Pfades, gleich mit welchem Trenner er geschrieben ist.</summary>
    private static string LastPart(string path)
    {
        var trimmed = path.TrimEnd('\\', '/');
        var cut = trimmed.LastIndexOfAny(['\\', '/']);
        return cut >= 0 && cut < trimmed.Length - 1 ? trimmed[(cut + 1)..] : trimmed;
    }
}
