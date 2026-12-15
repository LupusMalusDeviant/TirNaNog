using System.Text.Json;
using TirNaNog.Core;
using TirNaNog.Protocol;

namespace TirNaNog.Dienst;

/// <summary>
/// Führt die Projekte und ihre Worktrees (Vertrag 0004). Ein Projekt ist ein gemerkter Ordner: der Dienst
/// legt nichts hinein. Worktrees entstehen nur auf ausdrücklichen Wunsch und verschwinden nie von selbst.
/// </summary>
public sealed class ProjectManager
{
    /// <summary>So alt darf der Git-Stand eines Projekts werden, solange ein Client verbunden ist.</summary>
    public static readonly TimeSpan GitRefresh = TimeSpan.FromSeconds(30);

    /// <summary>Längere Pfade lehnt worktree.create ab, bevor git läuft.</summary>
    public const int MaxPathLength = 240;

    /// <summary>Hängt an den Projektordner an, wenn kein eigener Ort für Worktrees gesetzt ist (E1 a).</summary>
    public const string WorktreeSuffix = ".worktrees";

    private readonly SqliteProjectStore _store;
    private readonly Git _git;
    private readonly TimeProvider _time;
    private readonly HubLog _log;
    private readonly Func<IReadOnlyList<Session>> _running;
    private readonly Lock _lock = new();
    private readonly Dictionary<string, Entry> _projects = new(StringComparer.Ordinal);
    private readonly List<ManagedWorktree> _managed;
    private int _refreshing;

    /// <param name="running">Die laufenden Sitzungen, für Zähler und Sperren.</param>
    public ProjectManager(
        SqliteProjectStore store, Git git, TimeProvider time, HubLog log, Func<IReadOnlyList<Session>> running)
    {
        _store = store;
        _git = git;
        _time = time;
        _log = log;
        _running = running;
        foreach (var project in _store.LoadProjects())
        {
            _projects[project.Id] = new Entry(project);
        }

        _managed = [.. _store.LoadWorktrees()];
    }

    public Action<Project>? OnProjectChanged { get; set; }

    public Action<string>? OnProjectRemoved { get; set; }

    public IReadOnlyList<Project> List()
    {
        List<Entry> entries;
        lock (_lock)
        {
            entries = [.. _projects.Values];
        }

        var running = _running();
        var projects = new List<Project>();
        foreach (var entry in entries)
        {
            if (!entry.Inspected)
            {
                Inspect(entry, NeverRead);
            }

            projects.Add(Snapshot(entry, running));
        }

        projects.Sort((a, b) => string.CompareOrdinal(a.Id, b.Id));
        return projects;
    }

    public Project Add(ProjectAddParams parameters)
    {
        var path = FullPath(parameters.Path, "path");
        if (!Directory.Exists(path))
        {
            throw new RpcException(ErrorCodes.FolderMissing, $"Ordner fehlt oder ist nicht lesbar: {path}");
        }

        var name = string.IsNullOrWhiteSpace(parameters.Name) ? FolderName(path) : parameters.Name.Trim();
        Entry entry;
        lock (_lock)
        {
            if (_projects.Values.FirstOrDefault(p => ProjectRules.SamePath(p.Stored.Path, path)) is { } existing)
            {
                throw new RpcException(
                    ErrorCodes.UnknownProject, $"Der Ordner ist schon ein Projekt: {existing.Stored.Id}");
            }

            var id = ProjectRules.Unique(ProjectRules.Slug(name), _projects.Keys);
            entry = new Entry(new Project(id, name, path, true, null, null, null, 0, _time.GetUtcNow()));
            _projects[id] = entry;
        }

        _store.SaveProject(entry.Stored);
        Inspect(entry, NeverRead);
        return Publish(entry);
    }

    public Project Update(ProjectUpdateParams parameters)
    {
        var entry = Require(parameters.ProjectId);
        lock (_lock)
        {
            var stored = entry.Stored;
            if (parameters.Name is { } name)
            {
                if (string.IsNullOrWhiteSpace(name))
                {
                    throw new RpcException(ErrorCodes.InvalidParams, "name darf nicht leer sein.");
                }

                stored = stored with { Name = name.Trim() };
            }

            if (parameters.WorktreeRoot is { } root)
            {
                stored = stored with { WorktreeRoot = root.Trim().Length == 0 ? null : FullPath(root, "worktreeRoot") };
            }

            entry.Stored = stored;
        }

        _store.SaveProject(entry.Stored);
        return Publish(entry);
    }

    /// <summary>Nimmt nur den Eintrag weg; Ordner, Worktrees und Sitzungen bleiben (Regel 5).</summary>
    public void Remove(string projectId)
    {
        lock (_lock)
        {
            if (!_projects.Remove(projectId))
            {
                throw Unknown(projectId);
            }
        }

        _store.DeleteProject(projectId);
        OnProjectRemoved?.Invoke(projectId);
    }

    /// <summary>Der Ordner des Projekts, für Sitzungen, die keinen eigenen nennen.</summary>
    public string PathOf(string projectId) => Require(projectId).Stored.Path;

    /// <summary>
    /// Das Projekt, in dessen Ordner <paramref name="cwd"/> liegt; bei mehreren das mit dem längsten Pfad,
    /// ohne Treffer null (Regel 2).
    /// </summary>
    public string? Assign(string cwd)
    {
        if (string.IsNullOrWhiteSpace(cwd) || !Path.IsPathFullyQualified(cwd))
        {
            return null;
        }

        lock (_lock)
        {
            return _projects.Values
                .Where(p => ProjectRules.Contains(p.Stored.Path, cwd))
                .OrderByDescending(p => p.Stored.Path.Length)
                .FirstOrDefault()?.Stored.Id;
        }
    }

    /// <summary>Eine Sitzung ist in diesem Projekt gestartet worden.</summary>
    public void Touch(string projectId)
    {
        lock (_lock)
        {
            if (!_projects.TryGetValue(projectId, out var entry))
            {
                return;
            }

            entry.Stored = entry.Stored with { LastUsedAt = _time.GetUtcNow() };
            entry.Stale = true;
            _store.SaveProject(entry.Stored);
        }
    }

    /// <summary>Eine Sitzung hat sich geändert: Zähler und Git-Stand ihres Projekts werden neu gelesen.</summary>
    public void Observe(Session session)
    {
        if (session.ProjectId is not { } projectId)
        {
            return;
        }

        lock (_lock)
        {
            if (!_projects.TryGetValue(projectId, out var entry))
            {
                return;
            }

            var known = entry.SessionStates.TryGetValue(session.Id, out var state) ? state : (SessionState?)null;
            if (StateMachine.IsFinal(session.State))
            {
                // Eine beendete Sitzung zählt nicht mehr und wird nicht weiter verfolgt.
                entry.Stale |= entry.SessionStates.Remove(session.Id);
            }
            else if (known != session.State)
            {
                entry.SessionStates[session.Id] = session.State;
                entry.Stale = true;
            }
        }
    }

    /// <summary>
    /// Einmal je Sekunde vom Dienst gerufen. Liest im Hintergrund neu, was sich geändert haben kann, und
    /// teilt mit, was sich geändert hat. Die Aufgabe kommt zurück, damit Tests auf sie warten können.
    /// </summary>
    public Task Tick(bool clientConnected)
    {
        var now = _time.GetUtcNow();
        List<Entry> due;
        lock (_lock)
        {
            due = [.. _projects.Values.Where(p => Due(p, clientConnected, now))];
        }

        if (due.Count == 0 || Interlocked.CompareExchange(ref _refreshing, 1, 0) != 0)
        {
            return Task.CompletedTask;
        }

        return Task.Run(() =>
        {
            try
            {
                foreach (var entry in due)
                {
                    // Fällig war das Projekt, als der Takt kam. Bis dieser Faden an der Reihe ist, kann es
                    // ein anderer gelesen haben: dann wird nur noch mitgeteilt, nicht noch einmal gelesen.
                    Inspect(entry, p => Due(p, clientConnected, now));
                    Publish(entry);
                }
            }
            finally
            {
                Interlocked.Exchange(ref _refreshing, 0);
            }
        });
    }

    public IReadOnlyList<Worktree> Worktrees(string projectId)
    {
        var entry = Require(projectId);
        var listed = ListedWorktrees(entry);
        var running = _running();
        return [.. listed.Select((worktree, index) => Describe(worktree, index == 0, running))];
    }

    /// <summary>Legt einen Worktree auf einem neuen Zweig <c>tnn/…</c> an (Regel 7).</summary>
    /// <param name="title">Titel der Sitzung, aus dem der Name wird, wenn keiner genannt ist.</param>
    /// <param name="sessionId">Kennung der Sitzung für den Namen aus Datum und Kennung.</param>
    public Worktree CreateWorktree(WorktreeCreateParams parameters, string? title = null, string? sessionId = null)
    {
        var entry = Require(parameters.ProjectId);
        var repo = entry.Stored.Path;
        if (!Directory.Exists(repo))
        {
            throw new RpcException(ErrorCodes.FolderMissing, $"Ordner fehlt oder ist nicht lesbar: {repo}");
        }

        RequireRepo(entry);
        if (parameters.Base is { } start && !WorktreeNames.IsSafeBase(start))
        {
            throw new RpcException(ErrorCodes.InvalidParams, "base ist kein Zweig, Tag oder Commit.");
        }

        var now = _time.GetUtcNow();
        var name = WorktreeNames.Choose(parameters.Name, title, now, sessionId ?? Ulid.New(now));
        var root = entry.Stored.WorktreeRoot ?? repo + WorktreeSuffix;
        var path = Path.Combine(root, name);
        if (path.Length > MaxPathLength)
        {
            throw Failed($"Der Pfad des Worktrees ist länger als {MaxPathLength} Zeichen: {path}");
        }

        if (Directory.Exists(path) || File.Exists(path))
        {
            throw Failed($"Den Ordner gibt es schon: {path}");
        }

        var branch = WorktreeNames.Branch(name);
        var added = _git.AddWorktree(repo, path, branch, parameters.Base);
        if (!added.Ok)
        {
            throw Failed($"Worktree {name} ließ sich nicht anlegen.", added.Message);
        }

        var managed = new ManagedWorktree(path, branch);
        lock (_lock)
        {
            _managed.RemoveAll(m => ProjectRules.SamePath(m.Path, path));
            _managed.Add(managed);
            entry.Stale = true;
        }

        _store.SaveWorktree(managed);
        _log.Write($"Projekt {entry.Stored.Id}: Worktree {path} auf {branch} angelegt.");
        var listed = _git.Worktrees(repo, out _)?.FirstOrDefault(w => ProjectRules.SamePath(w.Path, path));
        return Describe(listed ?? new GitWorktree(path, null, branch), main: false, _running());
    }

    /// <summary>
    /// Entfernt einen vom Hub angelegten Worktree (Regel 9). Der Zweig bleibt immer stehen.
    /// </summary>
    public void RemoveWorktree(WorktreeRemoveParams parameters)
    {
        var entry = Require(parameters.ProjectId);
        var repo = entry.Stored.Path;
        var wanted = FullPath(parameters.Path, "path");
        var listed = ListedWorktrees(entry);
        var index = listed.ToList().FindIndex(w => ProjectRules.SamePath(w.Path, wanted));
        if (index < 0)
        {
            throw Failed($"Kein Worktree dieses Projekts: {wanted}");
        }

        var worktree = Describe(listed[index], index == 0, _running());
        if (worktree.Main)
        {
            throw Failed("Der Hauptordner des Projekts ist kein Worktree, den der Hub entfernt.");
        }

        if (!worktree.Managed)
        {
            throw Failed($"Nicht vom Hub angelegt: {wanted}");
        }

        if (worktree.SessionIds.Count > 0)
        {
            throw Failed($"Im Worktree läuft noch eine Sitzung: {string.Join(", ", worktree.SessionIds)}");
        }

        var force = parameters.Force == true;
        var changes = _git.Changes(worktree.Path, out var failure);
        if (changes is null && !force)
        {
            // Regel 9 verlangt „keine ungesicherten Änderungen". Wer es nicht weiß, hat es nicht gezeigt
            // (Vertrag 0004, N50 b); git wird nach dem Entfernen gar nicht erst gefragt.
            throw Failed("Ob der Worktree ungesicherte Änderungen hat, ließ sich nicht feststellen.", failure);
        }

        if (changes is { Count: > 0 } && !force)
        {
            throw new RpcException(
                ErrorCodes.WorktreeFailed,
                $"Der Worktree hat {changes.Count} ungesicherte Änderung(en).",
                RpcConnection.ToElement(new WorktreeErrorData(Files: changes), ProtocolJson.Default.WorktreeErrorData));
        }

        var removed = _git.RemoveWorktree(repo, worktree.Path, force);
        if (!removed.Ok)
        {
            throw Failed("Der Worktree ließ sich nicht entfernen.", removed.Message);
        }

        lock (_lock)
        {
            _managed.RemoveAll(m => ProjectRules.SamePath(m.Path, worktree.Path));
            entry.Stale = true;
        }

        _store.DeleteWorktree(worktree.Path);
        _log.Write($"Projekt {entry.Stored.Id}: Worktree {worktree.Path} entfernt, Zweig {worktree.Branch} bleibt.");
    }

    /// <summary>Ein vorhandener Worktree des Projekts, für eine Sitzung darin; liefert seinen Pfad.</summary>
    public string RequireWorktree(string projectId, string path)
    {
        var wanted = FullPath(path, "worktree.path");
        return Worktrees(projectId).FirstOrDefault(w => ProjectRules.SamePath(w.Path, wanted))?.Path
            ?? throw Failed($"Kein Worktree dieses Projekts: {wanted}");
    }

    private static RpcException Unknown(string projectId) =>
        new(ErrorCodes.UnknownProject, $"Projekt unbekannt: {projectId}");

    private static RpcException Failed(string message, string? detail = null) => new(
        ErrorCodes.WorktreeFailed,
        message,
        detail is null
            ? null
            : RpcConnection.ToElement(new WorktreeErrorData(detail), ProtocolJson.Default.WorktreeErrorData));

    private static string FolderName(string path) =>
        Path.GetFileName(Path.TrimEndingDirectorySeparator(path)) is { Length: > 0 } name ? name : path;

    /// <summary>Ein vollständiger Pfad ohne Strich am Ende; der Dienst hat einen anderen Arbeitsordner als der Aufrufer.</summary>
    private static string FullPath(string? path, string parameter)
    {
        if (string.IsNullOrWhiteSpace(path) || !Path.IsPathFullyQualified(path))
        {
            throw new RpcException(ErrorCodes.InvalidParams, $"{parameter} muss ein vollständiger Pfad sein.");
        }

        return Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
    }

    private static ProjectBrokkr? ReadBrokkr(string path)
    {
        try
        {
            var file = Path.Combine(path, ".brokkr", "lock.json");
            if (!File.Exists(file))
            {
                return null;
            }

            using var document = JsonDocument.Parse(File.ReadAllText(file));
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object
                || !root.TryGetProperty("brokkr", out var version)
                || version.ValueKind != JsonValueKind.String)
            {
                return null;
            }

            var vorlage = root.TryGetProperty("vorlage", out var template)
                && template.ValueKind == JsonValueKind.Object
                && template.TryGetProperty("id", out var id)
                && id.ValueKind == JsonValueKind.String
                    ? id.GetString()
                    : null;
            return new ProjectBrokkr(version.GetString()!, vorlage);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException)
        {
            return null;
        }
    }

    private Entry Require(string projectId)
    {
        lock (_lock)
        {
            return _projects.TryGetValue(projectId, out var entry) ? entry : throw Unknown(projectId);
        }
    }

    /// <summary>
    /// Die erste Frage vor jedem Worktree-Befehl: ist der Ordner des Projekts ein Arbeitsbaum? Ein Nein ist
    /// eine Antwort; eine abgelaufene Frist ist keine (Vertrag 0004, N54 a und b).
    /// </summary>
    private void RequireRepo(Entry entry)
    {
        var path = entry.Stored.Path;
        var inside = _git.IsWorkTree(path, out var answered);
        if (!answered)
        {
            throw Unanswered(entry);
        }

        if (!inside)
        {
            throw new RpcException(ErrorCodes.NoGit, $"Kein Git-Repo, oder git fehlt: {path}");
        }
    }

    /// <summary>Die Worktrees des Projekts, wie git sie nennt: die beiden Fragen vor einem Worktree-Befehl.</summary>
    private IReadOnlyList<GitWorktree> ListedWorktrees(Entry entry)
    {
        RequireRepo(entry);
        var path = entry.Stored.Path;
        var listed = _git.Worktrees(path, out var answered);
        if (!answered)
        {
            throw Unanswered(entry);
        }

        return listed ?? throw new RpcException(ErrorCodes.NoGit, $"git liefert für {path} keine Worktrees.");
    }

    /// <summary>
    /// git hat einem Worktree-Befehl nicht geantwortet. Das zählt wie ein Lesen ohne Antwort: das Projekt sagt
    /// es mit einer Mitteilung, und der nächste Takt liest neu – so folgt auf jeden solchen Fehler eine
    /// Mitteilung, sobald git wieder antwortet (Vertrag 0004, N54 c). Der Git-Stand bleibt der letzte bekannte.
    /// </summary>
    private RpcException Unanswered(Entry entry)
    {
        bool fellSilent;
        lock (_lock)
        {
            fellSilent = !entry.GitSilent;
            entry.GitSilent = true;
            entry.Stale = true;
        }

        if (fellSilent)
        {
            LogSilence(entry);
        }

        Publish(entry);
        return new RpcException(ErrorCodes.GitUnanswered, $"git antwortet nicht: {entry.Stored.Path}");
    }

    /// <summary>Einmal je Schweigen, nicht bei jedem Versuch: sonst füllte ein hängendes git das Protokoll.</summary>
    private void LogSilence(Entry entry) =>
        _log.Write($"Projekt {entry.Stored.Id}: der Git-Stand ließ sich nicht lesen; der letzte bekannte gilt weiter.");

    /// <summary>
    /// Liest vom Ordner, was sich von selbst ändert. Läuft ohne Riegel: git kann dauern. Ein Projekt wird
    /// dabei nie zweimal zugleich gelesen: wer dazukommt – der Takt neben dem Anlegen, die Liste neben dem
    /// Takt –, wartet auf das laufende Lesen und nimmt dessen Stand (Vertrag 0004, N51).
    /// <para>
    /// Ob noch gelesen werden muss, entscheidet <paramref name="needed"/> in dem Augenblick, in dem das Lesen
    /// begänne, und unter dem Riegel: wer sich vorher entschieden hat und erst später an die Reihe kommt,
    /// liest nicht noch einmal, was inzwischen ein anderer gelesen hat (N51 e).
    /// </para>
    /// </summary>
    private void Inspect(Entry entry, Func<Entry, bool> needed)
    {
        Task? running;
        var mine = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        lock (_lock)
        {
            running = entry.Reading;
            if (running is null)
            {
                if (!needed(entry))
                {
                    return;
                }

                entry.Reading = mine.Task;

                // Die Marke gilt als eingelöst, sobald das Lesen beginnt. Was danach markiert wird, ist nach
                // diesem Lesen noch markiert und wird im nächsten Takt gelesen.
                entry.Stale = false;
            }
        }

        if (running is not null)
        {
            running.Wait();
            return;
        }

        try
        {
            Read(entry);
        }
        finally
        {
            lock (_lock)
            {
                entry.Reading = null;
            }

            mine.SetResult();
        }
    }

    /// <summary>Noch nie gelesen: der Grund, aus dem die Liste und das Anlegen lesen.</summary>
    private static bool NeverRead(Entry entry) => !entry.Inspected;

    /// <summary>Der Grund, aus dem der Takt liest: markiert, noch nie gelesen, oder die Zeit ist um.</summary>
    private static bool Due(Entry entry, bool clientConnected, DateTimeOffset now) =>
        entry.Stale || !entry.Inspected || (clientConnected && now - entry.CheckedAt >= GitRefresh);

    private void Read(Entry entry)
    {
        var path = entry.Stored.Path;
        var exists = Directory.Exists(path);
        var answered = true;
        var git = exists ? _git.Info(path, out answered) : null;
        var brokkr = exists ? ReadBrokkr(path) : null;
        bool fellSilent;
        lock (_lock)
        {
            entry.Exists = exists;

            // Hat git nicht geantwortet, sagt das nichts über den Ordner: der letzte bekannte Stand gilt
            // weiter (Vertrag 0004, Fehler und Grenzen; N49).
            if (answered)
            {
                entry.Git = git;
            }

            fellSilent = !answered && !entry.GitSilent;
            entry.GitSilent = !answered;
            entry.Brokkr = brokkr;
            entry.CheckedAt = _time.GetUtcNow();
            entry.Inspected = true;
        }

        if (fellSilent)
        {
            LogSilence(entry);
        }
    }

    private Project Snapshot(Entry entry, IReadOnlyList<Session> running)
    {
        lock (_lock)
        {
            var stored = entry.Stored;
            return stored with
            {
                Exists = entry.Exists,
                Git = entry.Git,

                // Der Stand darüber ist dann der zuletzt gelesene, und der Client soll es wissen (N53).
                GitUnanswered = entry.GitSilent,
                Brokkr = entry.Brokkr,
                Sessions = running.Count(s => s.ProjectId == stored.Id),
            };
        }
    }

    /// <summary>Teilt das Projekt mit, wenn es sich seit der letzten Mitteilung geändert hat.</summary>
    private Project Publish(Entry entry)
    {
        var snapshot = Snapshot(entry, _running());
        bool changed;
        lock (_lock)
        {
            // Entfernt, während im Hintergrund gelesen wurde oder ein Befehl auf git wartete: dann gibt es
            // nichts mehr mitzuteilen – auch dann nicht, wenn die Kennung inzwischen ein anderes Projekt trägt.
            changed = _projects.TryGetValue(snapshot.Id, out var current)
                && ReferenceEquals(current, entry)
                && entry.Published != snapshot;
            entry.Published = snapshot;
        }

        if (changed)
        {
            OnProjectChanged?.Invoke(snapshot);
        }

        return snapshot;
    }

    private Worktree Describe(GitWorktree worktree, bool main, IReadOnlyList<Session> running)
    {
        var path = Path.TrimEndingDirectorySeparator(Path.GetFullPath(worktree.Path));
        bool managed;
        lock (_lock)
        {
            managed = _managed.Exists(m => ProjectRules.SamePath(m.Path, path));
        }

        // Im Hauptordner zählen die Sitzungen, die in keinem Worktree laufen.
        var sessions = running
            .Where(s => main
                ? s.Worktree is null && ProjectRules.Contains(path, s.Cwd)
                : (s.Worktree is { } own && ProjectRules.SamePath(own, path)) || ProjectRules.Contains(path, s.Cwd))
            .Select(s => s.Id)
            .ToList();
        return new Worktree(
            path,
            worktree.Branch,
            worktree.Head,
            main,
            managed,
            Dirty(path),
            sessions);
    }

    /// <summary>
    /// Hat der Worktree ungesicherte Änderungen? Im Zweifel ja: lassen sie sich nicht feststellen, sagt der
    /// Dienst nicht „sauber" (Vertrag 0004, N50 a). Ein Ordner, den es nicht gibt, hat keine.
    /// </summary>
    private bool Dirty(string path) => Directory.Exists(path) && _git.Changes(path, out _) is not { Count: 0 };

    /// <summary>Ein Projekt mit dem, was der Dienst zuletzt darüber gelesen hat.</summary>
    private sealed class Entry(Project stored)
    {
        public Project Stored { get; set; } = stored;

        public bool Exists { get; set; } = true;

        public ProjectGit? Git { get; set; }

        /// <summary>Beim letzten Lesen hat git nicht geantwortet; <see cref="Git"/> ist dann der Stand von davor.</summary>
        public bool GitSilent { get; set; }

        public ProjectBrokkr? Brokkr { get; set; }

        public bool Inspected { get; set; }

        public bool Stale { get; set; }

        /// <summary>Das Lesen, das gerade läuft; endet mit ihm. Ohne Lesen leer.</summary>
        public Task? Reading { get; set; }

        public DateTimeOffset CheckedAt { get; set; }

        public Project? Published { get; set; }

        public Dictionary<string, SessionState> SessionStates { get; } = new(StringComparer.Ordinal);
    }
}
