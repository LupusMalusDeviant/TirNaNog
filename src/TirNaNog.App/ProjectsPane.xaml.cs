using System.Collections.ObjectModel;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Microsoft.Win32;
using TirNaNog.App.Model;
using TirNaNog.Core;
using TirNaNog.Protocol;

namespace TirNaNog.App;

/// <summary>Der Wunsch nach einer Sitzung in einem Projekt: im Hauptordner, in einem vorhandenen oder in einem neuen Worktree.</summary>
public sealed record SessionTarget(string ProjectId, string? WorktreePath, bool NewWorktree);

/// <summary>
/// Die Ansicht „Projekte" (gewählte Variante B): links die gemerkten Ordner, rechts die Seite des gewählten
/// Projekts mit Worktrees und Sitzungen. Alles läuft über das Protokoll des Dienstes (Vertrag 0004); die
/// Ansicht selbst ruft weder git auf noch fasst sie einen Ordner an.
/// </summary>
public partial class ProjectsPane : UserControl
{
    private readonly ObservableCollection<ProjectRow> _rows = [];
    private ProjectBoard _projects = new();
    private IReadOnlyList<Session> _sessions = [];
    private IReadOnlyList<Profile> _profiles = [];
    private IReadOnlyList<Worktree> _worktrees = [];
    private HubClient? _client;
    private string? _selected;
    private string? _loadedStamp;
    private bool _loadFailed;
    private int _loadRound;
    private bool _syncing;

    public ProjectsPane()
    {
        InitializeComponent();
        ProjectList.ItemsSource = _rows;
        IsVisibleChanged += (_, _) => Render();
    }

    /// <summary>Eine Sitzung im Projekt ist gewünscht; das Fenster fragt nach Profil und Titel und startet sie.</summary>
    public event EventHandler<SessionTarget>? SessionRequested;

    /// <summary>Eine Sitzung des Projekts wurde angeklickt; das Fenster zeigt sie in der Ansicht „Sitzungen".</summary>
    public event EventHandler<string>? SessionChosen;

    /// <summary>Ein Aufruf an den Dienst ist gescheitert; das Fenster zeigt den Grund.</summary>
    public event EventHandler<string>? Failed;

    private Project? Selected => _projects.Find(_selected);

    /// <summary>Die Verbindung zum Dienst; null, solange keine steht.</summary>
    public void Bind(HubClient? client)
    {
        _client = client;
        _loadedStamp = null;
        AddButton.IsEnabled = client is not null;
        Render();
    }

    /// <summary>Bringt die Ansicht auf den Stand von Projekten, Sitzungen und Profilen.</summary>
    public void Show(ProjectBoard projects, IReadOnlyList<Session> sessions, IReadOnlyList<Profile> profiles)
    {
        _projects = projects;
        _sessions = sessions;
        _profiles = profiles;
        Render();
    }

    /// <summary>Wählt ein Projekt, etwa nach dem Hinzufügen.</summary>
    public void Select(string projectId)
    {
        _selected = projectId;
        Render();
    }

    private void Render()
    {
        var ordered = _projects.Ordered();
        _selected = _projects.Selection(_selected);
        _syncing = true;
        try
        {
            _rows.Clear();
            foreach (var project in ordered)
            {
                _rows.Add(ProjectRow.Of(project));
            }

            ProjectList.SelectedItem = _rows.FirstOrDefault(r => r.Id == _selected);
            EmptyText.Visibility = ordered.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        }
        finally
        {
            _syncing = false;
        }

        if (Selected is not { } selected)
        {
            Detail.Visibility = Visibility.Hidden;
            return;
        }

        Detail.Visibility = Visibility.Visible;
        NameText.Text = selected.Name;
        PathText.Text = selected.Path;
        ShowChips(selected);

        var connected = _client is not null;
        NewHereButton.IsEnabled = connected && selected.Exists;
        NewWorktreeButton.IsEnabled = connected && selected.Exists && selected.Git is not null;
        RenameButton.IsEnabled = connected;
        ForgetButton.IsEnabled = connected;

        if (ProjectText.NoWorktrees(selected) is { } reason)
        {
            WorktreeNote.Text = reason;
            WorktreeNote.Visibility = Visibility.Visible;
            WorktreeTable.Visibility = Visibility.Collapsed;
            _worktrees = [];
            _loadedStamp = null;
        }
        else
        {
            WorktreeNote.Visibility = Visibility.Collapsed;
            WorktreeTable.Visibility = Visibility.Visible;
            ReloadWorktreesIfChanged(selected);
        }

        ShowWorktrees(selected);
        ShowSessions(selected);
    }

    private void ShowChips(Project project)
    {
        Chips.Children.Clear();
        if (!project.Exists)
        {
            AddChip("Ordner fehlt", "Dirty");
        }
        else if (project.Git is not { } git)
        {
            AddChip(project.GitUnanswered ? ProjectText.UnknownGit : ProjectText.NoRepository, null);
        }
        else
        {
            AddChip(git.Branch ?? "ohne Zweig", null);
            if (git.Head is { } head)
            {
                AddChip(head, null);
            }

            if (git.Dirty)
            {
                AddChip("ungesicherte Änderungen", "Dirty");
            }
        }

        if (project.Brokkr is { } brokkr)
        {
            AddChip(brokkr.Vorlage is { } vorlage ? $"Brokkr {brokkr.Version} · {vorlage}" : $"Brokkr {brokkr.Version}", "Brokkr");
        }

        // Die Zeile unter den Marken: sie gilt für alle Marken zum Git-Stand darüber (N53 g, Variante B).
        var note = ProjectText.GitNote(project);
        GitNoteText.Text = note ?? string.Empty;
        GitNote.Visibility = note is null ? Visibility.Collapsed : Visibility.Visible;
    }

    private void AddChip(string text, string? tone)
    {
        var label = new TextBlock { Text = text, Style = (Style)FindResource("ChipText") };
        var chip = new Border { Style = (Style)FindResource("Chip"), Child = label };
        if (tone is not null)
        {
            label.Foreground = (Brush)FindResource($"Chip.{tone}.Text");
            chip.BorderBrush = (Brush)FindResource($"Chip.{tone}.Border");
        }

        Chips.Children.Add(chip);
    }

    private void ShowWorktrees(Project project) =>
        WorktreeList.ItemsSource = ProjectText.Lines(
            project, _worktrees, id => _sessions.FirstOrDefault(s => s.Id == id)?.Title);

    private void ShowSessions(Project project)
    {
        var rows = Inbox.Order(_sessions.Where(s => s.ProjectId == project.Id))
            .Select(session =>
            {
                var tone = Labels.ToneOf(session.State);
                var profile = _profiles.FirstOrDefault(p => p.Id == session.ProfileId);
                var runsOn = ProjectText.RunsOn(session, profile) is { Length: > 0 } text ? $" · {text}" : string.Empty;
                return new SessionRow(
                    session.Id,
                    session.Title,
                    $"{profile?.Name ?? session.ProfileId}{runsOn} · {ProjectText.Where(session, project, _worktrees)}",
                    string.Empty,
                    Labels.State(session.State),
                    (Brush)FindResource($"Pill.{tone}.Text"),
                    (Brush)FindResource($"Pill.{tone}.Back"));
            })
            .ToList();
        _syncing = true;
        try
        {
            SessionList.ItemsSource = rows;
        }
        finally
        {
            _syncing = false;
        }

        NoSessionsText.Visibility = rows.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        SessionList.Visibility = rows.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
    }

    /// <summary>
    /// Die Worktrees liest der Dienst mit git; gefragt wird nur, wenn die Ansicht zu sehen ist und sich am
    /// Projekt oder an seinen laufenden Sitzungen etwas geändert hat.
    /// </summary>
    private void ReloadWorktreesIfChanged(Project project)
    {
        if (!IsVisible || _client is not { } client)
        {
            return;
        }

        var running = string.Join(',', _sessions
            .Where(s => s.ProjectId == project.Id && !StateMachine.IsFinal(s.State))
            .Select(s => s.Id)
            .Order(StringComparer.Ordinal));
        // Ob git zuletzt geantwortet hat, gehört nicht dazu: schweigt es, bleibt die zuletzt geladene Tabelle
        // stehen, statt dass ein neues Laden an demselben git scheitert (Vertrag 0004, N53).
        var stamp = $"{project.Id}|{project.Git}|{project.WorktreeRoot}|{project.Sessions}|{running}";
        // Ist das letzte Laden gescheitert, wird mit der nächsten Mitteilung noch einmal geladen, auch bei
        // gleichem Stand: sonst bliebe die Tabelle leer, wenn git danach wieder antwortet.
        if (stamp == _loadedStamp && !_loadFailed)
        {
            return;
        }

        if (_loadedStamp is null || !_loadedStamp.StartsWith(project.Id + "|", StringComparison.Ordinal))
        {
            // Ein anderes Projekt: dessen Tabelle beginnt leer und nicht mit den Zeilen des vorigen.
            _worktrees = [];
        }

        _loadedStamp = stamp;
        _ = LoadWorktreesAsync(client, project.Id);
    }

    private async Task LoadWorktreesAsync(HubClient client, string projectId)
    {
        var round = ++_loadRound;
        _loadFailed = false;
        try
        {
            var worktrees = await client.ListWorktreesAsync(projectId, CancellationToken.None);
            if (round != _loadRound || _selected != projectId)
            {
                return;
            }

            _worktrees = worktrees;
            if (Selected is { } project)
            {
                ShowWorktrees(project);
                ShowSessions(project);
            }
        }
        catch (RpcException e)
        {
            if (round == _loadRound)
            {
                _loadFailed = true;
                WorktreeNote.Text = e.Message;
                WorktreeNote.Visibility = Visibility.Visible;
            }
        }
        catch (IOException)
        {
            // Die Verbindung ist weg; das Fenster meldet es.
        }
    }

    private void Reload()
    {
        _loadedStamp = null;
        Render();
    }

    // ---- Handgriffe -------------------------------------------------------------------------------

    private void OnProjectSelection(object sender, SelectionChangedEventArgs e)
    {
        if (_syncing || ProjectList.SelectedItem is not ProjectRow row || row.Id == _selected)
        {
            return;
        }

        _selected = row.Id;
        Render();
    }

    private void OnSessionSelection(object sender, SelectionChangedEventArgs e)
    {
        if (_syncing || SessionList.SelectedItem is not SessionRow row)
        {
            return;
        }

        SessionList.SelectedItem = null;
        SessionChosen?.Invoke(this, row.Id);
    }

    private async void OnAdd(object sender, RoutedEventArgs e)
    {
        if (_client is not { } client)
        {
            return;
        }

        var dialog = new OpenFolderDialog { Title = "Ordner als Projekt merken" };
        if (dialog.ShowDialog(Window.GetWindow(this)) != true)
        {
            return;
        }

        await Guarded(async () =>
        {
            var project = await client.AddProjectAsync(dialog.FolderName, null, CancellationToken.None);
            _projects.Apply(project);
            Select(project.Id);
        });
    }

    private async void OnRename(object sender, RoutedEventArgs e)
    {
        if (_client is not { } client || Selected is not { } project)
        {
            return;
        }

        var dialog = new TextPromptWindow("Projekt umbenennen", "Name", project.Name) { Owner = Window.GetWindow(this) };
        if (dialog.ShowDialog() != true || dialog.Value == project.Name)
        {
            return;
        }

        await Guarded(async () =>
        {
            _projects.Apply(await client.UpdateProjectAsync(new ProjectUpdateParams(project.Id, Name: dialog.Value), CancellationToken.None));
            Render();
        });
    }

    private async void OnForget(object sender, RoutedEventArgs e)
    {
        if (_client is not { } client || Selected is not { } project)
        {
            return;
        }

        var answer = MessageBox.Show(
            Window.GetWindow(this)!,
            $"Das Projekt {project.Name} aus der Liste nehmen?\n\nEs geht nur der Eintrag. Ordner, Worktrees und Sitzungen bleiben; die Sitzungen verlieren ihre Zuordnung.",
            "Projekt aus der Liste nehmen",
            MessageBoxButton.OKCancel,
            MessageBoxImage.Question,
            MessageBoxResult.Cancel);
        if (answer != MessageBoxResult.OK)
        {
            return;
        }

        await Guarded(async () =>
        {
            await client.RemoveProjectAsync(project.Id, CancellationToken.None);
            _projects.Remove(project.Id);
            Render();
        });
    }

    private void OnNewHere(object sender, RoutedEventArgs e)
    {
        if (Selected is { } project)
        {
            SessionRequested?.Invoke(this, new SessionTarget(project.Id, null, NewWorktree: false));
        }
    }

    private void OnNewInWorktree(object sender, RoutedEventArgs e)
    {
        if (Selected is { } project)
        {
            SessionRequested?.Invoke(this, new SessionTarget(project.Id, null, NewWorktree: true));
        }
    }

    private void OnStartInWorktree(object sender, RoutedEventArgs e)
    {
        if (Selected is { } project && sender is Button { Tag: string path })
        {
            SessionRequested?.Invoke(this, new SessionTarget(project.Id, path, NewWorktree: false));
        }
    }

    private async void OnRemoveWorktree(object sender, RoutedEventArgs e)
    {
        if (_client is not { } client || Selected is not { } project || sender is not Button { Tag: string path })
        {
            return;
        }

        var owner = Window.GetWindow(this)!;
        var line = ProjectText.Lines(project, _worktrees, _ => null).FirstOrDefault(l => l.Path == path);
        var answer = MessageBox.Show(
            owner,
            $"Den Worktree entfernen?\n\n{path}\n\nDer Ordner wird gelöscht. Der Zweig {line?.Branch} bleibt stehen.",
            "Worktree entfernen",
            MessageBoxButton.OKCancel,
            MessageBoxImage.Question,
            MessageBoxResult.Cancel);
        if (answer != MessageBoxResult.OK)
        {
            return;
        }

        try
        {
            await client.RemoveWorktreeAsync(new WorktreeRemoveParams(project.Id, path), CancellationToken.None);
        }
        catch (RpcException refused) when (Files(refused) is { Count: > 0 } files)
        {
            // Regel 9: force geht erst nach einer Rückfrage mit der Liste der betroffenen Dateien hinaus.
            var force = MessageBox.Show(
                owner,
                ProjectText.ForceQuestion(line?.Folder ?? path, files),
                "Ungesicherte Änderungen",
                MessageBoxButton.OKCancel,
                MessageBoxImage.Warning,
                MessageBoxResult.Cancel);
            if (force == MessageBoxResult.OK)
            {
                await Guarded(() => client.RemoveWorktreeAsync(
                    new WorktreeRemoveParams(project.Id, path, Force: true), CancellationToken.None));
            }
        }
        catch (RpcException failed)
        {
            Failed?.Invoke(this, Describe(failed));
        }
        catch (IOException)
        {
            // Die Verbindung ist weg; das Fenster meldet es.
        }

        Reload();
    }

    private static IReadOnlyList<string>? Files(RpcException e) =>
        e.Code == ErrorCodes.WorktreeFailed && e.Data is { ValueKind: JsonValueKind.Object } data
            ? data.Deserialize(ProtocolJson.Default.WorktreeErrorData)?.Files
            : null;

    private static string Describe(RpcException e)
    {
        var detail = e.Data is { ValueKind: JsonValueKind.Object } data
            && data.TryGetProperty("detail", out var value) && value.ValueKind == JsonValueKind.String
            ? $" ({value.GetString()})"
            : string.Empty;
        return e.Message + detail;
    }

    /// <summary>Führt einen Aufruf an den Dienst aus und meldet dessen Fehler, statt ihn zu verschlucken.</summary>
    private async Task Guarded(Func<Task> call)
    {
        try
        {
            await call();
        }
        catch (RpcException e)
        {
            Failed?.Invoke(this, Describe(e));
        }
        catch (IOException)
        {
            // Die Verbindung ist weg; das Fenster meldet es.
        }
    }
}
