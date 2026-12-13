using System.Collections.Concurrent;
using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Threading;
using TirNaNog.App.Model;
using TirNaNog.Core;
using TirNaNog.Protocol;

namespace TirNaNog.App;

/// <summary>Eine Zeile im Posteingang.</summary>
public sealed record SessionRow(string Id, string Title, string Subtitle, string Group, string Pill, Brush PillText, Brush PillBack)
{
    /// <summary>Welche Hausregel in der Sitzung sperrt, etwa „codex-gate · abgewiesen"; sonst null (Vertrag 0007).</summary>
    public string? Gate { get; init; }

    /// <summary>Die Farbe dazu: abgewiesen oder „fragt nach".</summary>
    public Brush? GateText { get; init; }

    /// <summary>Was ein Vorleseprogramm zu den Sperren sagt; sonst null.</summary>
    public string? GateSpoken { get; init; }

    public Visibility GateShown => Gate is null ? Visibility.Collapsed : Visibility.Visible;

    /// <summary>Wie ein Vorleseprogramm die Zeile nennt.</summary>
    public string Spoken => GateSpoken is null ? $"{Title}, {Pill}, {Subtitle}" : $"{Title}, {Pill}, {GateSpoken}, {Subtitle}";
}

/// <summary>Eine Sperre im Kontext der gewählten Sitzung (Vertrag 0007).</summary>
/// <param name="Line">Antwort, Weg und Alter in einer Zeile.</param>
public sealed record GateRow(string Gate, Brush Text, string Line, string Reason, string? Subject)
{
    /// <summary>Die Antwort allein: „abgewiesen" oder „fragt nach"; sie steht rechts neben dem Namen.</summary>
    public string Answer { get; init; } = string.Empty;

    /// <summary>Weg und Alter: „Git-Hook · vor 5 min".</summary>
    public string Meta { get; init; } = string.Empty;

    /// <summary>Grund und Rand der getönten Fläche, passend zur Antwort.</summary>
    public Brush? Back { get; init; }

    public Brush? Edge { get; init; }

    public Visibility SubjectShown => Subject is null ? Visibility.Collapsed : Visibility.Visible;

    /// <summary>Wie ein Vorleseprogramm den Knopf nennt; „Erledigt" allein sagt nicht, was.</summary>
    public string ClearSpoken => $"{Gate} erledigt";

    /// <summary>Wie ein Vorleseprogramm die Sperre nennt.</summary>
    public string Spoken => $"{Gate}, {Line}, {Reason}";

    /// <summary>Wo eine Liste den Eintrag nur beim Namen kennt, steht derselbe Text statt der Felder des Typs.</summary>
    public override string ToString() => Spoken;
}

/// <summary>
/// Das Hauptfenster im gewählten Layout „Leitstand": links der Posteingang nach Dringlichkeit, in der Mitte
/// ein Terminal (teilbar in zwei), rechts der Kontext der Sitzung. Alles, was das Fenster weiß und tut, läuft
/// über das Protokoll des Dienstes (Vertrag 0002).
/// </summary>
public partial class MainWindow : Window
{
    private readonly SessionBoard _board = new();
    private readonly ProjectBoard _projects = new();
    private readonly SourceBoard _sources = new();
    private readonly AttentionWatch _attention = new();
    private readonly ObservableCollection<SessionRow> _rows = [];
    private readonly ConcurrentQueue<(string Method, JsonElement? Params)> _incoming = new();
    private readonly List<TerminalPane> _panes = [];
    private readonly DispatcherTimer _clock = new() { Interval = TimeSpan.FromSeconds(15) };
    private readonly ProfileBoard _profiles = new();
    private readonly UsageBoard _usage = new();
    private IReadOnlyList<Harness> _harnesses = [];
    private HubClient? _client;
    private TerminalPane _active;
    private string? _lastFolder;
    private bool _loading;
    private bool _syncingSelection;
    private bool _closed;
    private int _sinceUsage;

    /// <summary>So oft holt das Fenster den Verbrauch neu: ein Stand wird alt, ein Fenster läuft ab, ohne dass der Dienst es meldet.</summary>
    private const int UsageEveryTicks = 4;

    /// <summary>Unter dieser Fensterbreite steht „Mitte teilen" nur noch als Symbol im Kopf.</summary>
    private const double NarrowWindow = 1100;

    /// <summary>Ab dieser Breite der Kontextkarte stehen „Beenden" und „Sofort beenden" nebeneinander.</summary>
    private const double WideContext = 270;

    public MainWindow()
    {
        InitializeComponent();
        WindowTone.Attach(this);
        var view = CollectionViewSource.GetDefaultView(_rows);
        view.GroupDescriptions.Add(new PropertyGroupDescription(nameof(SessionRow.Group)));
        InboxList.ItemsSource = view;
        _active = AddPane();
        _clock.Tick += (_, _) => UpdateContext();
        _clock.Tick += async (_, _) => await OnUsageClockAsync();
        UsageView.Failed += (_, text) => ShowNotice(text, canReconnect: false);
        ProjectsView.SessionRequested += async (_, target) => await NewSessionInProjectAsync(target);
        ProjectsView.SessionChosen += (_, sessionId) => ShowSession(sessionId);
        ProjectsView.Failed += (_, text) => ShowNotice(text, canReconnect: false);
        SourcesView.Failed += (_, text) => ShowNotice(text, canReconnect: false);
        SyncView.Failed += (_, text) => ShowNotice(text, canReconnect: false);
        SourcesView.Show(_sources);
        ClisView.Failed += (_, text) => ShowNotice(text, canReconnect: false);
        ClisView.TerminalSize = () => (_active.Cols, _active.Rows);
        ClisView.SessionStarted += (_, session) =>
        {
            // Der freigegebene Befehl läuft als Sitzung wie jede andere (Vertrag 0008, Regel 9): sie wird gezeigt.
            _board.Apply(session);
            Refresh();
            ShowSession(session.Id);
        };
        ProfilesView.SessionRequested += async (_, profileId) => await NewSessionAsync(profileId);
        ProfilesView.SessionChosen += (_, sessionId) => ShowSession(sessionId);
        ProfilesView.Failed += (_, text) => ShowNotice(text, canReconnect: false);
        ProfilesView.Changed += (_, _) => Refresh();
    }

    private Session? Selected => _board.Find(_active.SessionId);

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        _clock.Start();
        await ConnectAsync();
    }

    private void OnClosed(object? sender, EventArgs e)
    {
        _closed = true;
        _clock.Stop();
        foreach (var pane in _panes)
        {
            pane.Dispose();
        }

        // Die Sitzungen laufen im Dienst weiter; die Oberfläche lässt nur ihre Verbindung los.
        _ = _client?.DisposeAsync().AsTask();
    }

    private void OnActivated(object? sender, EventArgs e) => MarkShownAsSeen();

    /// <summary>Im schmalen Fenster gibt der Kopf den Text von „Mitte teilen" her, damit der Verbrauch Platz behält.</summary>
    private void OnWindowSized(object sender, SizeChangedEventArgs e) =>
        SplitLabel.Visibility = e.NewSize.Width < NarrowWindow ? Visibility.Collapsed : Visibility.Visible;

    /// <summary>Die zwei Handgriffe der laufenden Sitzung stehen nebeneinander, solange beide Beschriftungen passen.</summary>
    private void OnContextSized(object sender, SizeChangedEventArgs e)
    {
        var wide = e.NewSize.Width >= WideContext;
        RunActions.Columns = wide ? 2 : 1;
        ContextGates.Tag = wide ? null : "schmal";
        StopButton.Margin = new Thickness(4, 0, 4, wide ? 0 : 8);
    }

    // ---- Verbindung -------------------------------------------------------------------------------

    private async Task ConnectAsync()
    {
        ReconnectButton.Visibility = Visibility.Collapsed;
        NewButton.IsEnabled = false;
        ServiceText.Text = "verbinde mit dem Dienst …";
        ServiceDot.Fill = (Brush)FindResource("MutedBrush");
        var starter = ServiceStarter();
        try
        {
            _client = await HubLauncher.ConnectAsync(
                PipeNames.Control(), "app", starter, OnNotification, CancellationToken.None);
        }
        catch (RpcException e) when (e.Code == ErrorCodes.ProtocolMismatch)
        {
            Disconnected(MismatchText(e));
            return;
        }
        catch (HubNotAnsweringException)
        {
            Disconnected("Die Pipe des Dienstes ist belegt, aber dort antwortet kein Dienst. "
                + "Hängt ein Dienst, muss sein Prozess (tirnanog.exe) beendet werden.");
            return;
        }
        catch (TimeoutException)
        {
            Disconnected(starter is null
                ? "Der Dienst läuft nicht, und tirnanog.exe liegt nicht neben der Oberfläche. Starten mit: tirnanog serve"
                : $"Der Dienst wurde gestartet, antwortet aber nicht. Der Grund steht in {Path.Combine(DataPaths.Root(), "logs", "dienst.log")}.");
            return;
        }
        catch (Exception e) when (e is IOException or InvalidOperationException or RpcException)
        {
            Disconnected($"Keine Verbindung zum Dienst: {e.Message}");
            return;
        }

        var client = _client;
        // Die Fassung trägt hinter dem „+" den Stand des Quelltexts; der steht im Hinweis, nicht im Kopf.
        ServiceText.Text = $"Dienst {client.Hub.Version.Split('+')[0]} · Prozess {client.Hub.Pid}";
        ServiceText.ToolTip = $"Dienst {client.Hub.Version}";
        ServiceDot.Fill = (Brush)FindResource("Pill.Done.Text");
        client.Closed.Register(() => Dispatcher.InvokeAsync(() => OnConnectionLost(client)));
        NewButton.IsEnabled = true;
        ProjectsView.Bind(client);
        SourcesView.Bind(client);
        ClisView.Bind(client);
        SyncView.Bind(client);
        ProfilesView.Bind(client);
        UsageView.Bind(client);
        HideNotice();
        try
        {
            await LoadSessionsAsync(client);

            // Die CLIs nach ihrer Fassung zu fragen dauert; die Liste steht schon vorher.
            _profiles.Replace(await client.ListProfilesAsync(CancellationToken.None));
            _harnesses = await client.ListHarnessesAsync(CancellationToken.None);
            SyncView.Names(_harnesses.ToDictionary(harness => harness.Id, harness => harness.Name));

            // Die Zeilen nennen das Profil beim Namen; der ist erst jetzt bekannt.
            Refresh();
        }
        catch (Exception e) when (e is IOException or RpcException)
        {
            // Die Verbindung ist während des Ladens abgerissen; OnConnectionLost meldet es.
        }
    }

    private static Action? ServiceStarter()
    {
        string?[] candidates =
        [
            Path.Combine(AppContext.BaseDirectory, "tirnanog.exe"),
            Environment.GetEnvironmentVariable("TIRNANOG_EXE"),
        ];
        var executable = candidates.FirstOrDefault(File.Exists);
        return executable is null ? null : () => HubLauncher.StartDetached(executable);
    }

    private static string MismatchText(RpcException e)
    {
        if (e.Data is { } data && data.Deserialize(ProtocolJson.Default.MismatchData) is { } versions)
        {
            var older = versions.Client < versions.Server ? "die Oberfläche" : "der Dienst";
            return $"Protokollfassung passt nicht: Oberfläche {versions.Client}, Dienst {versions.Server}. "
                + $"Älter ist {older}; beide müssen aus derselben Fassung stammen.";
        }

        return e.Message;
    }

    private void OnConnectionLost(HubClient client)
    {
        if (_closed || !ReferenceEquals(client, _client))
        {
            return;
        }

        Disconnected("Die Verbindung zum Dienst ist abgebrochen. Liefen dort Sitzungen, sind sie mit ihm beendet.");
    }

    private void Disconnected(string text)
    {
        _client = null;
        ServiceText.Text = "nicht verbunden";
        ServiceText.ToolTip = null;
        ServiceDot.Fill = (Brush)FindResource("Pill.Failed.Text");
        NewButton.IsEnabled = false;
        ProjectsView.Bind(null);
        SourcesView.Bind(null);
        ClisView.Bind(null);
        SyncView.Bind(null);
        ProfilesView.Bind(null);
        UsageView.Bind(null);
        _usage.Clear();
        ShowUsage();
        ShowNotice(text, canReconnect: true);
    }

    private async void OnReconnect(object sender, RoutedEventArgs e) => await ConnectAsync();

    // ---- Stand der Sitzungen ----------------------------------------------------------------------

    /// <summary>Läuft auf dem Lese-Thread der Verbindung: nur einreihen, die Arbeit macht der Fenster-Thread.</summary>
    private void OnNotification(string method, JsonElement? parameters)
    {
        _incoming.Enqueue((method, parameters));
        Dispatcher.InvokeAsync(Drain);
    }

    /// <summary>
    /// Holt die Liste und spielt ein, was währenddessen gemeldet wurde. Kam etwas dazwischen, lässt sich nicht
    /// sagen, ob es älter oder neuer ist als die Liste; dann wird sie noch einmal geholt.
    /// </summary>
    private async Task LoadSessionsAsync(HubClient client)
    {
        _loading = true;
        try
        {
            for (var round = 0; round < 5; round++)
            {
                _board.Replace(await client.ListSessionsAsync(includeEnded: true, CancellationToken.None));
                _projects.Replace(await client.ListProjectsAsync(CancellationToken.None));
                _usage.Replace(await client.ListUsageAsync(CancellationToken.None));
                if (_incoming.IsEmpty)
                {
                    break;
                }

                ApplyIncoming();
            }
        }
        finally
        {
            _loading = false;
        }

        Drain();
    }

    private void Drain()
    {
        if (_loading || _closed)
        {
            return;
        }

        ApplyIncoming();
        Refresh();
    }

    private void ApplyIncoming()
    {
        while (_incoming.TryDequeue(out var message))
        {
            if (message.Params is not { } parameters)
            {
                continue;
            }

            switch (message.Method)
            {
                case Methods.SessionChanged when parameters.Deserialize(ProtocolJson.Default.Session) is { } session:
                    _board.Apply(session);
                    break;
                case Methods.SessionRemoved when parameters.Deserialize(ProtocolJson.Default.SessionRemovedNotice) is { } removed:
                    _board.Remove(removed.SessionId);
                    break;
                case Methods.ProjectChanged when parameters.Deserialize(ProtocolJson.Default.Project) is { } project:
                    _projects.Apply(project);
                    break;
                case Methods.ProjectRemoved when parameters.Deserialize(ProtocolJson.Default.ProjectRemovedNotice) is { } gone:
                    _projects.Remove(gone.ProjectId);
                    break;
                case Methods.SourceChanged when parameters.Deserialize(ProtocolJson.Default.ModelSource) is { } source:
                    _sources.Apply(source);
                    break;
                case Methods.SourceRemoved when parameters.Deserialize(ProtocolJson.Default.SourceRemovedNotice) is { } dropped:
                    _sources.Remove(dropped.SourceId);
                    break;
                case Methods.SecretsChanged when parameters.Deserialize(ProtocolJson.Default.SecretStoreStatus) is { } secrets:
                    // Nur der Stand des Schlüsselspeichers (Vertrag 0009); Quellen und Profile melden sich selbst.
                    SourcesView.ShowSecrets(secrets);
                    break;
                case Methods.ProfileChanged when parameters.Deserialize(ProtocolJson.Default.Profile) is { } profile:
                    _profiles.Apply(profile);
                    break;
                case Methods.ProfileRemoved when parameters.Deserialize(ProtocolJson.Default.ProfileRemovedNotice) is { } deleted:
                    _profiles.Remove(deleted.ProfileId);
                    break;
                case Methods.SkillsChanged when parameters.Deserialize(ProtocolJson.Default.SkillReport) is { } skills:
                    SyncView.Apply(skills);
                    break;
                case Methods.McpChanged when parameters.Deserialize(ProtocolJson.Default.McpReport) is { } mcp:
                    SyncView.ApplyMcp(mcp);
                    break;
                case Methods.UsageChanged when parameters.Deserialize(ProtocolJson.Default.UsageReport) is { } usage:
                    _usage.Apply(usage);
                    break;
                case Methods.HarnessChanged or Methods.HarnessRemoved:
                    // Eine CLI kam, ging oder wurde ab- oder angeschaltet: ihre Profile und ihr Feld im Kopf
                    // ändern sich mit, und dafür gibt es keine eigene Mitteilung (Vertrag 0008, N29).
                    _ = ReloadClisAsync();
                    break;
                case Methods.HubNotice when parameters.Deserialize(ProtocolJson.Default.HubNotice) is { } notice:
                    ShowNotice(notice.Text, canReconnect: false);
                    break;
            }
        }
    }

    /// <summary>Bringt Posteingang, Terminals und Kontext auf den Stand der Sitzungen.</summary>
    private void Refresh()
    {
        var sessions = _board.Ordered();
        _syncingSelection = true;
        try
        {
            _rows.Clear();
            foreach (var session in sessions)
            {
                _rows.Add(Row(session));
            }

            EmptyText.Visibility = sessions.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            InboxCount.Text = sessions.Count == 0 ? string.Empty : sessions.Count.ToString(CultureInfo.CurrentCulture);
        }
        finally
        {
            _syncingSelection = false;
        }

        foreach (var pane in _panes)
        {
            if (pane.SessionId is null)
            {
                continue;
            }

            if (_board.Find(pane.SessionId) is { } shown)
            {
                pane.Update(shown);
            }
            else
            {
                _ = pane.ShowAsync(_client, null);
            }
        }

        // Ein leeres Terminal bekommt die dringendste Sitzung, die noch nirgends zu sehen ist.
        if (_active.SessionId is null
            && sessions.FirstOrDefault(s => _panes.TrueForAll(p => p.SessionId != s.Id)) is { } next)
        {
            _ = _active.ShowAsync(_client, next);
        }

        SyncSelection();
        UpdateContext();
        MarkShownAsSeen();
        ShowWaiting(sessions);
        ProjectsView.Show(_projects, sessions, _profiles.All());
        SourcesView.Show(_sources);
        ClisView.Show(_harnesses, sessions);
        ProfilesView.Show(_profiles, _sources, _harnesses, sessions, _projects);
        ShowUsage();
    }

    // ---- Verbrauch --------------------------------------------------------------------------------

    /// <summary>Bringt die Verbrauchsleiste im Kopf auf den Stand. Wie viel sie zeigt, richtet sie selbst nach ihrem Platz.</summary>
    private void ShowUsage() => UsageView.Show(_usage, id => _harnesses.FirstOrDefault(h => h.Id == id)?.Name);

    /// <summary>
    /// Der Dienst meldet nur, wenn er neu gelesen hat. Dass ein Stand alt wird oder ein Zeitfenster abläuft,
    /// geschieht mit der Zeit; deshalb holt das Fenster die Liste einmal in der Minute. Gelesen wird dabei nichts.
    /// </summary>
    private async Task OnUsageClockAsync()
    {
        if (_client is not { } client || _loading || ++_sinceUsage < UsageEveryTicks)
        {
            ShowUsage();
            return;
        }

        _sinceUsage = 0;
        try
        {
            var reports = await client.ListUsageAsync(CancellationToken.None);
            if (ReferenceEquals(client, _client))
            {
                _usage.Replace(reports);
            }
        }
        catch (Exception e) when (e is IOException or RpcException)
        {
            // Die Verbindung ist weg oder der Dienst sagt nein; der Stand bleibt, wie er war.
        }

        ShowUsage();
    }

    /// <summary>Holt CLIs, Profile und Verbrauch neu, nachdem der Dienst eine Änderung an einer CLI gemeldet hat.</summary>
    private async Task ReloadClisAsync()
    {
        if (_client is not { } client)
        {
            return;
        }

        try
        {
            var harnesses = await client.ListHarnessesAsync(CancellationToken.None);
            var profiles = await client.ListProfilesAsync(CancellationToken.None);
            var reports = await client.ListUsageAsync(CancellationToken.None);
            if (!ReferenceEquals(client, _client) || _closed)
            {
                return;
            }

            _harnesses = harnesses;
            SyncView.Names(_harnesses.ToDictionary(harness => harness.Id, harness => harness.Name));
            _profiles.Replace(profiles);
            _usage.Replace(reports);
            Drain();
        }
        catch (Exception e) when (e is IOException or RpcException)
        {
            // Die Verbindung ist weg oder der Dienst sagt nein; der Stand bleibt, wie er war.
        }
    }

    // ---- Ansichten --------------------------------------------------------------------------------

    /// <summary>Die Leiste links wechselt die Ansicht. Die Terminals bleiben dabei angehängt.</summary>
    private void OnViewChanged(object sender, RoutedEventArgs e)
    {
        // Das erste „Checked" kommt, während das Fenster noch aufgebaut wird.
        if (ProjectsView is null || SourcesView is null || ProfilesView is null || SyncView is null || SessionsView is null
            || ClisView is null || SplitButton is null)
        {
            return;
        }

        var projects = ProjectsTab.IsChecked == true;
        var sources = SourcesTab.IsChecked == true;
        var profiles = ProfilesTab.IsChecked == true;
        var clis = ClisTab.IsChecked == true;
        var sync = SyncTab.IsChecked == true;
        var sessions = !projects && !sources && !profiles && !clis && !sync;

        // Sichtbar holt die Ansicht den Stand der CLIs selbst; nach Updates sieht sie nur auf Wunsch (Vertrag 0008, Regel 17).
        ClisView.Visibility = clis ? Visibility.Visible : Visibility.Collapsed;
        ProjectsView.Visibility = projects ? Visibility.Visible : Visibility.Collapsed;

        // Sichtbar holt auch diese Ansicht ihren Stand selbst (Vertrag 0004, N35).
        ProfilesView.Visibility = profiles ? Visibility.Visible : Visibility.Collapsed;

        // Sichtbar holt die Ansicht den Stand der Quellen selbst (Vertrag 0004, N11).
        SourcesView.Visibility = sources ? Visibility.Visible : Visibility.Collapsed;

        // Sichtbar liest der Dienst Quelle und Ziel der Skills einmal; danach nur auf „Neu lesen" (Vertrag 0006, Regel 6).
        SyncView.Visibility = sync ? Visibility.Visible : Visibility.Collapsed;
        SessionsView.Visibility = sessions ? Visibility.Visible : Visibility.Collapsed;
        SplitButton.Visibility = sessions ? Visibility.Visible : Visibility.Collapsed;
        if (sessions)
        {
            MarkShownAsSeen();
        }
    }

    /// <summary>Zeigt eine Sitzung in der Ansicht „Sitzungen", im Terminal, in dem der Nutzer zuletzt war.</summary>
    private void ShowSession(string sessionId)
    {
        SessionsTab.IsChecked = true;
        if (_panes.FirstOrDefault(p => p.SessionId == sessionId) is { } already)
        {
            Activate(already);
        }
        else if (_board.Find(sessionId) is { } session)
        {
            _ = _active.ShowAsync(_client, session);
            SyncSelection();
            UpdateContext();
        }

        _active.FocusTerminal();
    }

    private async Task NewSessionInProjectAsync(SessionTarget target)
    {
        if (_client is not { } client || _projects.Find(target.ProjectId) is not { } project)
        {
            return;
        }

        if (_profiles.Count == 0)
        {
            await Guarded(async () => _profiles.Replace(await client.ListProfilesAsync(CancellationToken.None)));
        }

        var label = target.WorktreePath is null ? null : Path.GetFileName(Path.TrimEndingDirectorySeparator(target.WorktreePath));
        var dialog = new NewSessionWindow(
            _profiles.All(), project.Path, new ProjectPlace(project, target.WorktreePath, label, target.NewWorktree))
        { Owner = this };
        if (dialog.ShowDialog() != true || dialog.ProfileId is not { } profileId || !UnlockFor(client, profileId))
        {
            return;
        }

        var pane = _active;
        await Guarded(async () =>
        {
            var session = await client.CreateSessionAsync(
                new SessionCreateParams(
                    profileId, string.Empty, pane.Cols, pane.Rows, dialog.SessionTitle, dialog.ProjectId, dialog.Worktree),
                CancellationToken.None);
            _board.Apply(session);
            SessionsTab.IsChecked = true;
            await pane.ShowAsync(client, session);
            Refresh();
            pane.FocusTerminal();
        });
    }

    /// <summary>
    /// Der Hinweis für den, der gerade woanders arbeitet (Vertrag 0003, E3): der Fenstertitel nennt, wie viele
    /// Sitzungen warten, und das Symbol in der Taskleiste blinkt, sobald eine dazukommt.
    /// </summary>
    private void ShowWaiting(IReadOnlyList<Session> sessions)
    {
        var added = _attention.Observe(sessions);
        Title = AttentionWatch.WindowTitle(_attention.Count);
        if (_attention.Count == 0)
        {
            Taskbar.StopFlash(this);
        }
        else if (added && !IsActive)
        {
            Taskbar.Flash(this);
        }
    }

    private SessionRow Row(Session session)
    {
        var tone = Labels.ToneOf(session.State);
        // Eine Verwaltungssitzung hat kein Profil; sie nennt stattdessen ihren Weg (Vertrag 0008, Regel 9).
        var profile = CliText.MaintenanceLabel(session) ?? _profiles.Find(session.ProfileId)?.Name ?? session.ProfileId;
        var folder = Path.GetFileName(Path.TrimEndingDirectorySeparator(session.Cwd));
        return new SessionRow(
            session.Id,
            session.Title,
            $"{profile} · {folder}",
            Inbox.Title(Inbox.GroupOf(session)),
            Labels.State(session.State),
            (Brush)FindResource($"Pill.{tone}.Text"),
            (Brush)FindResource($"Pill.{tone}.Back"))
        {
            Gate = GateBoard.RowText(session),
            GateText = GateBoard.Leading(session) is { } leading ? GateBrush(GateBoard.ToneOf(leading.Decision)) : null,
            GateSpoken = GateBoard.Spoken(session),
        };
    }

    private Brush GateBrush(GateTone tone) => (Brush)FindResource($"Gate.{tone}.Text");

    private void SyncSelection()
    {
        _syncingSelection = true;
        try
        {
            InboxList.SelectedItem = _rows.FirstOrDefault(r => r.Id == _active.SessionId);
        }
        finally
        {
            _syncingSelection = false;
        }
    }

    /// <summary>Was im aktiven Fenster in einem Terminal steht, hat der Nutzer gesehen (session.markSeen).</summary>
    private void MarkShownAsSeen()
    {
        // Gesehen ist nur, was zu sehen ist: in den Ansichten „Projekte" und „Quellen" sind die Terminals verdeckt.
        if (!IsActive || _client is not { } client || SessionsView.Visibility != Visibility.Visible)
        {
            return;
        }

        foreach (var pane in _panes)
        {
            if (_board.Find(pane.SessionId) is { Attention: true } session)
            {
                _ = Guarded(() => client.MarkSeenAsync(session.Id, CancellationToken.None));
            }
        }
    }

    // ---- Terminals in der Mitte -------------------------------------------------------------------

    private TerminalPane AddPane()
    {
        var pane = new TerminalPane();
        pane.Activated += (_, _) => Activate(pane);
        pane.Failed += (_, text) => ShowNotice(text, canReconnect: false);
        _panes.Add(pane);
        LayoutPanes();
        return pane;
    }

    private void LayoutPanes()
    {
        PaneHost.Children.Clear();
        PaneHost.ColumnDefinitions.Clear();
        for (var i = 0; i < _panes.Count; i++)
        {
            if (i > 0)
            {
                PaneHost.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                // Der Abstand zwischen den zwei Karten ist zugleich der Griff zum Verschieben.
                var splitter = new GridSplitter
                {
                    Width = 8,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Stretch,
                    Background = Brushes.Transparent,
                };
                Grid.SetColumn(splitter, PaneHost.ColumnDefinitions.Count - 1);
                PaneHost.Children.Add(splitter);
            }

            PaneHost.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star), MinWidth = 160 });
            Grid.SetColumn(_panes[i], PaneHost.ColumnDefinitions.Count - 1);
            PaneHost.Children.Add(_panes[i]);
        }

        var split = _panes.Count > 1 ? "Teilung aufheben" : "Mitte teilen";
        SplitLabel.Text = split;
        SplitButton.ToolTip = split;
        AutomationProperties.SetName(SplitButton, split);
        foreach (var pane in _panes)
        {
            pane.SetActive(ReferenceEquals(pane, _active), show: _panes.Count > 1);
        }
    }

    private void Activate(TerminalPane pane)
    {
        _active = pane;
        foreach (var other in _panes)
        {
            other.SetActive(ReferenceEquals(other, pane), show: _panes.Count > 1);
        }

        SyncSelection();
        UpdateContext();
        MarkShownAsSeen();
    }

    private void OnSplit(object sender, RoutedEventArgs e)
    {
        if (_panes.Count == 1)
        {
            Activate(AddPane());
            Refresh();
            return;
        }

        // Das Terminal, in dem der Nutzer gerade ist, bleibt; das andere geht.
        var closing = _panes.First(p => !ReferenceEquals(p, _active));
        _panes.Remove(closing);
        LayoutPanes();
        closing.Dispose();
        Activate(_active);
    }

    private void OnInboxSelection(object sender, SelectionChangedEventArgs e)
    {
        if (_syncingSelection || InboxList.SelectedItem is not SessionRow row || row.Id == _active.SessionId)
        {
            return;
        }

        // Steht die Sitzung schon im anderen Terminal, wird dorthin gewechselt statt sie doppelt anzuhängen.
        if (_panes.FirstOrDefault(p => p.SessionId == row.Id) is { } already)
        {
            Activate(already);
        }
        else
        {
            _ = _active.ShowAsync(_client, _board.Find(row.Id));
            UpdateContext();
            MarkShownAsSeen();
        }

        _active.FocusTerminal();
    }

    // ---- Kontext und Handgriffe -------------------------------------------------------------------

    private void UpdateContext()
    {
        if (Selected is not { } session)
        {
            ContextPanel.Visibility = Visibility.Hidden;
            return;
        }

        var ended = StateMachine.IsFinal(session.State);
        ContextPanel.Visibility = Visibility.Visible;
        ContextTitle.Text = session.Title;
        ContextState.Text = Labels.StateWithDetail(session);
        var tone = Labels.ToneOf(session.State);
        ContextPill.Background = (Brush)FindResource($"Pill.{tone}.Back");
        ContextState.Foreground = ContextDot.Fill = (Brush)FindResource($"Pill.{tone}.Text");
        ContextSince.Text = $"seit {Labels.Elapsed(DateTimeOffset.UtcNow - session.StateSince)} · {Labels.Source(session.StateSource)}";
        ShowGates(session);
        var profile = _profiles.Find(session.ProfileId);

        // Worüber die Sitzung läuft, steht in der Farbe ihrer Marke hinter dem Profil: „Netz" und die eigene
        // Anmeldung einer CLI sehen nie aus wie etwas, das sicher nichts kostet (Vertrag 0008, N13).
        ContextProfile.Inlines.Clear();
        ContextProfile.Inlines.Add(new Run(CliText.MaintenanceLabel(session) ?? profile?.Name ?? session.ProfileId));
        if (session.Maintenance is null && (session.Billing ?? profile?.Billing) is { } billing)
        {
            ContextProfile.Inlines.Add(new Run(" · "));
            ContextProfile.Inlines.Add(new Run(ProjectText.RunsOn(session, profile))
            {
                Foreground = (Brush)FindResource($"Chip.{ProfileText.BillingKey(billing)}.Text"),
            });
        }
        ContextFolder.Text = session.Cwd;
        ContextId.Text = session.Id;

        // Projekt und Worktree stehen nur da, wenn die Sitzung welche hat.
        var project = _projects.Find(session.ProjectId);
        ContextProjectCaption.Visibility = ContextProject.Visibility = project is null ? Visibility.Collapsed : Visibility.Visible;
        ContextProject.Text = project is null ? string.Empty
            : session.Worktree is null ? project.Name : $"{project.Name} · eigener Worktree";

        var canResume = ended && _harnesses.FirstOrDefault(h => h.Id == session.HarnessId) is { Capabilities.Resume: true };
        StopButton.Visibility = ended ? Visibility.Collapsed : Visibility.Visible;
        KillButton.Visibility = ended ? Visibility.Collapsed : Visibility.Visible;
        ResumeButton.Visibility = canResume ? Visibility.Visible : Visibility.Collapsed;
        RemoveButton.Visibility = ended ? Visibility.Visible : Visibility.Collapsed;
    }

    private async void OnNewSession(object sender, RoutedEventArgs e) => await NewSessionAsync(null);

    /// <summary>
    /// Hängt das gewählte Profil am geschlossenen Schlüsselspeicher, fragt das Fenster hier nach dem Passwort
    /// (Vertrag 0009, „Oberfläche"); danach startet die Sitzung. false: der Nutzer hat abgebrochen, es startet
    /// nichts. Jedes andere Profil geht ohne Frage durch.
    /// </summary>
    private bool UnlockFor(HubClient client, string profileId) =>
        _profiles.Find(profileId) is not { } profile
        || !SecretText.WaitsForUnlock(profile)
        || SecretDialogs.Unlock(this, client, $"Das Profil {profile.Name} läuft über eine Quelle mit gespeichertem Schlüssel.");

    /// <summary>
    /// Öffnet den Dialog „Neue Sitzung"; aus der Ansicht „Profile" mit dem dort gewählten Profil vorbelegt.
    /// Gestartet wird erst, wenn der Nutzer im Dialog „Starten" drückt.
    /// </summary>
    private async Task NewSessionAsync(string? profileId)
    {
        if (_client is not { } client)
        {
            return;
        }

        if (_profiles.Count == 0)
        {
            await Guarded(async () => _profiles.Replace(await client.ListProfilesAsync(CancellationToken.None)));
        }

        var dialog = new NewSessionWindow(
            _profiles.All(), _lastFolder ?? Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), preferred: profileId)
        { Owner = this };
        if (dialog.ShowDialog() != true || dialog.ProfileId is not { } chosen)
        {
            return;
        }

        _lastFolder = dialog.Folder;
        if (!UnlockFor(client, chosen))
        {
            return;
        }

        var pane = _active;
        await Guarded(async () =>
        {
            var session = await client.CreateSessionAsync(
                new SessionCreateParams(chosen, dialog.Folder, pane.Cols, pane.Rows, dialog.SessionTitle),
                CancellationToken.None);
            _board.Apply(session);
            SessionsTab.IsChecked = true;
            await pane.ShowAsync(client, session);
            Refresh();
            pane.FocusTerminal();
        });
    }

    /// <summary>
    /// Die Sperren der gewählten Sitzung im Kontext (Vertrag 0007). Die Liste wird nur ersetzt, wenn sich etwas
    /// geändert hat: die Uhr ruft hier alle paar Sekunden, und ein Knopf unter der Maus soll dabei nicht springen.
    /// </summary>
    private void ShowGates(Session session)
    {
        GateRow[] rows =
        [
            .. GateBoard.Views(session, DateTimeOffset.UtcNow).Select(view => new GateRow(
                view.Gate, GateBrush(view.Tone), $"{view.Answer} · {view.Meta}", view.Reason, view.Subject)
            {
                Answer = view.Answer,
                Meta = view.Meta,
                Back = (Brush)FindResource($"Gate.{view.Tone}.Back"),
                Edge = (Brush)FindResource($"Gate.{view.Tone}.Border"),
            }),
        ];
        ContextGatesCaption.Visibility = ContextGates.Visibility = rows.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
        if (ContextGates.ItemsSource is not GateRow[] shown || !shown.SequenceEqual(rows))
        {
            ContextGates.ItemsSource = rows;
        }
    }

    /// <summary>„Erledigt": nimmt die Sperre aus der Anzeige (session.clearGate). Am Gate ändert das nichts.</summary>
    private async void OnClearGate(object sender, RoutedEventArgs e)
    {
        if (_client is not { } client || Selected is not { } session || sender is not Button { Tag: string gate })
        {
            return;
        }

        await Guarded(async () =>
        {
            _board.Apply(await client.ClearGateAsync(session.Id, gate, CancellationToken.None));
            Refresh();
        });
    }

    private async void OnStop(object sender, RoutedEventArgs e) => await StopAsync(StopMode.Graceful);

    private async void OnKill(object sender, RoutedEventArgs e) => await StopAsync(StopMode.Kill);

    private async Task StopAsync(StopMode mode)
    {
        if (_client is { } client && Selected is { } session)
        {
            await Guarded(() => client.StopAsync(session.Id, mode, CancellationToken.None));
        }
    }

    private async void OnResume(object sender, RoutedEventArgs e)
    {
        if (_client is not { } client || Selected is not { } session)
        {
            return;
        }

        var pane = _active;
        await Guarded(async () =>
        {
            var resumed = await client.ResumeAsync(session.Id, pane.Cols, pane.Rows, CancellationToken.None);
            _board.Apply(resumed);
            await pane.ShowAsync(client, resumed);
            Refresh();
        });
    }

    private async void OnRemove(object sender, RoutedEventArgs e)
    {
        if (_client is { } client && Selected is { } session)
        {
            await Guarded(() => client.RemoveAsync(session.Id, CancellationToken.None));
        }
    }

    /// <summary>Führt einen Aufruf an den Dienst aus und zeigt dessen Fehler, statt ihn zu verschlucken.</summary>
    private async Task Guarded(Func<Task> call)
    {
        try
        {
            await call();
        }
        catch (RpcException e)
        {
            var detail = e.Data is { ValueKind: JsonValueKind.Object } data
                && data.TryGetProperty("detail", out var value) ? $" ({value.GetString()})" : string.Empty;
            ShowNotice(e.Message + detail, canReconnect: false);
        }
        catch (IOException)
        {
            // Die Verbindung ist weg; OnConnectionLost meldet es.
        }
    }

    // ---- Hinweisleiste ----------------------------------------------------------------------------

    private void ShowNotice(string text, bool canReconnect)
    {
        NoticeText.Text = text;
        ReconnectButton.Visibility = canReconnect ? Visibility.Visible : Visibility.Collapsed;
        NoticeBar.Visibility = Visibility.Visible;
    }

    private void HideNotice() => NoticeBar.Visibility = Visibility.Collapsed;

    private void OnDismissNotice(object sender, RoutedEventArgs e) => HideNotice();
}
