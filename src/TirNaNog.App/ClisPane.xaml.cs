using System.Collections.ObjectModel;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Win32;
using TirNaNog.App.Model;
using TirNaNog.Core;
using TirNaNog.Protocol;

namespace TirNaNog.App;

/// <summary>Eine Zeile in der Liste der CLIs.</summary>
/// <param name="Rest">Was hinter dem farbigen Wort steht, mit seinem Trenner; leer, wenn es nichts gibt.</param>
public sealed record CliRow(string Id, string Name, string Group, string State, string Rest, Brush Dot, string Spoken);

/// <summary>
/// Die Ansicht „CLIs" (Vertrag 0008, V8, Variante A): links die CLIs in den Gruppen „Eingebaut", „Katalog" und
/// „Eigene", rechts die Seite der gewählten CLI mit Schalter, Handgriffen, dem Plan vor der Freigabe, dem, was
/// sie kann, und ihren Wegen. Alles läuft über das Protokoll des Dienstes; die Ansicht selbst installiert
/// nichts und startet keinen Prozess. Ein Plan wird erst gezeigt und nur auf „Ausführen" freigegeben (Regel 8).
/// </summary>
public partial class ClisPane : UserControl
{
    /// <summary>So oft schreibt die sichtbare Ansicht ihre Zeitangaben neu.</summary>
    private static readonly TimeSpan ClockEvery = TimeSpan.FromSeconds(30);

    private readonly ObservableCollection<CliRow> _rows = [];
    private readonly DispatcherTimer _clock = new() { Interval = ClockEvery };
    private readonly CliBoard _clis = new();

    /// <summary>Die Fassung je CLI vor dem letzten Aktualisieren aus dieser Ansicht (Regel 18).</summary>
    private readonly Dictionary<string, string> _before = new(StringComparer.Ordinal);
    private IReadOnlyList<Session> _sessions = [];
    private HubClient? _client;
    private string? _selected;
    private MaintenancePlan? _plan;
    private MaintenanceAction? _planning;
    private string? _planProblem;
    private int _planRound;
    private int _loadRound;
    private bool _busy;
    private bool _syncing;

    /// <summary>Wohin der Schalter gerade gelegt wird, solange der Dienst noch nicht geantwortet hat.</summary>
    private bool? _switchTo;

    public ClisPane()
    {
        InitializeComponent();
        CliList.ItemsSource = _rows;
        var view = CollectionViewSource.GetDefaultView(_rows);
        view.GroupDescriptions.Add(new PropertyGroupDescription(nameof(CliRow.Group)));
        _clock.Tick += (_, _) => ShowWhy();
        IsVisibleChanged += (_, _) => OnVisibility();
        Unloaded += (_, _) => _clock.Stop();
    }

    /// <summary>Ein Aufruf an den Dienst ist gescheitert; das Fenster zeigt den Grund.</summary>
    public event EventHandler<string>? Failed;

    /// <summary>Ein freigegebener Plan läuft jetzt als Sitzung; das Fenster zeigt sie.</summary>
    public event EventHandler<Session>? SessionStarted;

    /// <summary>Die Größe des Terminals, in dem eine Verwaltungssitzung beginnt; das Fenster kennt sie.</summary>
    public Func<(int Cols, int Rows)>? TerminalSize { get; set; }

    private Harness? Selected => _clis.Find(_selected);

    /// <summary>Die Verbindung zum Dienst; null, solange keine steht.</summary>
    public void Bind(HubClient? client)
    {
        _client = client;
        AddButton.IsEnabled = client is not null;
        ClosePlan();
        if (IsVisible)
        {
            _ = ReloadAsync();
        }

        Render();
    }

    /// <summary>Bringt die Ansicht auf den Stand der CLIs und der Sitzungen.</summary>
    public void Show(IReadOnlyList<Harness> harnesses, IReadOnlyList<Session> sessions)
    {
        _clis.Replace(harnesses);
        _sessions = sessions;
        Render();
    }

    private void OnVisibility()
    {
        if (IsVisible)
        {
            _clock.Start();
            _ = ReloadAsync();
        }
        else
        {
            _clock.Stop();
        }
    }

    private async Task ReloadAsync()
    {
        if (_client is not { } client)
        {
            return;
        }

        var round = ++_loadRound;
        try
        {
            var harnesses = await client.ListHarnessesAsync(CancellationToken.None);
            if (round == _loadRound && ReferenceEquals(client, _client))
            {
                _clis.Replace(harnesses);
                Render();
            }
        }
        catch (RpcException e)
        {
            Failed?.Invoke(this, e.Message);
        }
        catch (IOException)
        {
            // Die Verbindung ist weg; das Fenster meldet es.
        }
    }

    private void Render()
    {
        var ordered = _clis.Ordered();
        _selected = _clis.Selection(_selected);
        _syncing = true;
        try
        {
            _rows.Clear();
            foreach (var harness in ordered)
            {
                var line = CliText.Line(harness);
                _rows.Add(new CliRow(
                    line.Id,
                    line.Name,
                    line.Group,
                    line.State,
                    line.Line.Length == 0 ? string.Empty : $" · {line.Line}",
                    (Brush)FindResource($"Pill.{line.Tone}.Text"),
                    line.Spoken));
            }

            CliList.SelectedItem = _rows.FirstOrDefault(r => r.Id == _selected);
            CountText.Text = ordered.Count == 0 ? string.Empty : CliText.Count(ordered);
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
        PathText.Text = CliText.Path(selected);
        ShowChips(selected);

        var actions = CliText.Actions(selected);
        var free = _client is not null && !_busy;
        EnabledSwitch.IsChecked = _switchTo ?? selected.Enabled;
        EnabledSwitch.IsEnabled = free && actions.CanSwitch;
        InstallButton.Visibility = actions.CanInstall ? Visibility.Visible : Visibility.Collapsed;
        InstallButton.IsEnabled = free;
        UpdateButton.Visibility = actions.CanUpdate ? Visibility.Visible : Visibility.Collapsed;
        UpdateButton.IsEnabled = free;
        UpdateButton.Style = (Style)FindResource(actions.UpdateIsMain ? "Primary" : typeof(Button));
        CheckButton.Visibility = selected.Installed ? Visibility.Visible : Visibility.Collapsed;
        CheckButton.IsEnabled = free && actions.CanCheck;
        CheckButton.ToolTip = actions.CheckBlock
            ?? "Fragt den Paketverwalter nach der neuesten Fassung. Das ist eine Anfrage an die Paketquelle, keine an einen Modell-Anbieter.";
        RemoveButton.Visibility = actions.CanRemove ? Visibility.Visible : Visibility.Collapsed;
        RemoveButton.IsEnabled = free;
        ForgetButton.Visibility = actions.CanForget ? Visibility.Visible : Visibility.Collapsed;
        ForgetButton.IsEnabled = free;
        ShowWhy();
        ShowPlan(selected);

        SetRows(CanList, CliText.Can(selected));
        var ways = CliText.Ways(selected);
        SetRows(WayList, ways);
        WayList.IsEnabled = free;
        NoWaysText.Text = CliText.NoWays(selected) ?? string.Empty;
        NoWaysText.Visibility = ways.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        HomepageRow.Visibility = selected.Homepage is null ? Visibility.Collapsed : Visibility.Visible;
        HomepageText.Text = selected.Homepage ?? string.Empty;
    }

    private void ShowWhy()
    {
        if (Selected is not { } selected)
        {
            return;
        }

        var why = CliText.Why(selected, _before.GetValueOrDefault(selected.Id), DateTimeOffset.UtcNow);
        WhyText.Text = why;
        WhyText.Visibility = why.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
    }

    /// <summary>
    /// Setzt die Zeilen einer Liste nur, wenn sie sich geändert haben. Die Anzeige läuft bei jeder Meldung des
    /// Dienstes neu; ohne das entstünde jedes Mal jede Zeile samt ihrem Knopf neu, und wer mit der Tastatur
    /// auf „Darüber installieren …" steht, verlöre seinen Platz.
    /// </summary>
    private static void SetRows<T>(ItemsControl list, IReadOnlyList<T> rows)
    {
        if (list.ItemsSource is IReadOnlyList<T> shown && shown.SequenceEqual(rows))
        {
            return;
        }

        list.ItemsSource = rows;
    }

    private void ShowChips(Harness harness)
    {
        Chips.Children.Clear();
        foreach (var chip in CliText.Chips(harness))
        {
            var label = new TextBlock { Text = chip.Text, Style = (Style)FindResource("ChipText") };
            var border = new Border { Style = (Style)FindResource("Chip"), Child = label };
            if (chip.Key is { } key)
            {
                label.Foreground = (Brush)FindResource($"Chip.{key}.Text");
                border.BorderBrush = (Brush)FindResource($"Chip.{key}.Border");
            }

            Chips.Children.Add(border);
        }
    }

    /// <summary>Die Karte des Plans: erst „der Dienst baut ihn", dann der Plan selbst, oder gar nicht.</summary>
    private void ShowPlan(Harness harness)
    {
        if (_planning is not { } action)
        {
            PlanCard.Visibility = Visibility.Collapsed;
            return;
        }

        PlanCard.Visibility = Visibility.Visible;
        PlanTitle.Text = $"Plan: {CliText.Action(action)}";
        if (_plan is not { } plan)
        {
            var failed = _planProblem is not null;
            PlanWait.Visibility = failed ? Visibility.Collapsed : Visibility.Visible;
            PlanCommandBox.Visibility = Visibility.Collapsed;
            PlanFacts.ItemsSource = null;
            PlanProblem.Text = _planProblem ?? string.Empty;
            PlanProblem.Visibility = failed ? Visibility.Visible : Visibility.Collapsed;
            PlanHint.Visibility = Visibility.Collapsed;
            RunButton.Visibility = Visibility.Collapsed;
            ClosePlanButton.Content = "Schließen";
            return;
        }

        var view = CliText.Plan(plan, harness, id => _sessions.FirstOrDefault(s => s.Id == id)?.Title);
        var problem = _planProblem ?? view.Problem;
        PlanWait.Visibility = Visibility.Collapsed;
        PlanCommandBox.Visibility = view.Command is null ? Visibility.Collapsed : Visibility.Visible;
        PlanCommand.Text = view.Command ?? string.Empty;
        PlanFacts.ItemsSource = view.Facts;
        PlanProblem.Text = problem ?? string.Empty;
        PlanProblem.Visibility = problem is null ? Visibility.Collapsed : Visibility.Visible;
        PlanHint.Text = view.Hint ?? string.Empty;
        PlanHint.Visibility = view.Hint is null || _planProblem is not null ? Visibility.Collapsed : Visibility.Visible;

        // Hat der Dienst die Freigabe abgelehnt, gilt dieser Plan nicht mehr: ein neuer Klick holt einen neuen.
        var canRun = view.CanRun && _planProblem is null;
        RunButton.Visibility = canRun ? Visibility.Visible : Visibility.Collapsed;
        RunButton.IsEnabled = _client is not null && !_busy;
        ClosePlanButton.Content = canRun ? "Abbrechen" : "Schließen";
    }

    private void ClosePlan()
    {
        _planRound++;
        _planning = null;
        _plan = null;
        _planProblem = null;
    }

    // ---- Handgriffe -------------------------------------------------------------------------------

    private void OnCliSelection(object sender, SelectionChangedEventArgs e)
    {
        if (_syncing || CliList.SelectedItem is not CliRow row || row.Id == _selected)
        {
            return;
        }

        // Ein Plan gilt der CLI, für die er gebaut wurde.
        _selected = row.Id;
        ClosePlan();
        Render();
    }

    /// <summary>
    /// harness.setEnabled. Hängt am Zustand des Schalters, nicht am Klick: ein Vorleseprogramm legt ihn um,
    /// ohne zu klicken. Setzt die Anzeige selbst den Stand des Dienstes, ist nichts zu tun.
    /// </summary>
    private async void OnSwitch(object sender, RoutedEventArgs e)
    {
        if (_client is not { } client || Selected is not { } harness || _switchTo is not null)
        {
            return;
        }

        var enabled = EnabledSwitch.IsChecked == true;
        if (enabled == harness.Enabled)
        {
            return;
        }

        _switchTo = enabled;
        try
        {
            ClosePlan();
            await Busy(async () => _clis.Apply(await client.SetHarnessEnabledAsync(harness.Id, enabled, CancellationToken.None)));
        }
        finally
        {
            // Lehnt der Dienst ab, steht der Schalter wieder, wie der Dienst es sagt.
            _switchTo = null;
            Render();
        }
    }

    private void OnInstall(object sender, RoutedEventArgs e) => _ = AskPlanAsync(MaintenanceAction.Install, way: null);

    private void OnUpdate(object sender, RoutedEventArgs e) => _ = AskPlanAsync(MaintenanceAction.Update, way: null);

    private void OnRemove(object sender, RoutedEventArgs e) => _ = AskPlanAsync(MaintenanceAction.Remove, way: null);

    /// <summary>harness.plan: der Dienst baut den Plan und führt nichts aus (Regel 8).</summary>
    private async Task AskPlanAsync(MaintenanceAction action, string? way)
    {
        if (_client is not { } client || Selected is not { } harness)
        {
            return;
        }

        ClosePlan();
        var round = _planRound;
        _planning = action;
        Render();
        try
        {
            var plan = await client.PlanHarnessAsync(new HarnessPlanParams(harness.Id, action, way), CancellationToken.None);
            if (round == _planRound)
            {
                _plan = plan;
            }
        }
        catch (RpcException e)
        {
            if (round == _planRound)
            {
                _planProblem = e.Message;
            }
        }
        catch (IOException)
        {
            if (round == _planRound)
            {
                _planProblem = "Die Verbindung zum Dienst ist weg.";
            }
        }

        Render();
    }

    /// <summary>
    /// harness.run: die Freigabe. Der Dienst bekommt genau die Befehlszeile, die der Plan gezeigt hat; baut er
    /// in dem Moment eine andere, lehnt er ab, und der Grund steht in der Karte.
    /// </summary>
    private async void OnRun(object sender, RoutedEventArgs e)
    {
        if (_client is not { } client || Selected is not { } harness || _plan is not { Command: { } command, Way: { } way } plan || _busy)
        {
            return;
        }

        var (cols, rows) = TerminalSize?.Invoke() ?? (120, 30);
        _busy = true;
        Render();
        try
        {
            var session = await client.RunHarnessAsync(
                new HarnessRunParams(harness.Id, plan.Action, way, command, cols, rows), CancellationToken.None);
            if (plan.Action == MaintenanceAction.Update && harness.Version is { Length: > 0 } version)
            {
                _before[harness.Id] = version;
            }
            else
            {
                _before.Remove(harness.Id);
            }

            ClosePlan();
            SessionStarted?.Invoke(this, session);
        }
        catch (RpcException refused)
        {
            _planProblem = refused.Message;
        }
        catch (IOException)
        {
            _planProblem = "Die Verbindung zum Dienst ist weg.";
        }
        finally
        {
            _busy = false;
        }

        Render();
    }

    private void OnClosePlan(object sender, RoutedEventArgs e)
    {
        ClosePlan();
        Render();
    }

    /// <summary>harness.check: nur auf Wunsch und je CLI (Regel 17). Der Dienst wartet höchstens 20 Sekunden.</summary>
    private async void OnCheck(object sender, RoutedEventArgs e)
    {
        if (_client is not { } client || Selected is not { } harness)
        {
            return;
        }

        CheckButton.Content = "Sieht nach …";
        try
        {
            await Busy(async () => _clis.Apply(await client.CheckHarnessAsync(harness.Id, CancellationToken.None)));
        }
        finally
        {
            CheckButton.Content = "Nach Updates sehen";
        }
    }

    /// <summary>Der Knopf an einem Weg: darüber installieren (erst der Plan) oder dem Hub den Weg nennen (Regel 10).</summary>
    private async void OnWayAction(object sender, RoutedEventArgs e)
    {
        if (_client is not { } client || Selected is not { } harness || sender is not Button { Tag: string way, DataContext: WayLine line })
        {
            return;
        }

        if (line.CanInstall)
        {
            await AskPlanAsync(MaintenanceAction.Install, way);
            return;
        }

        if (!line.CanName)
        {
            return;
        }

        ClosePlan();
        await Busy(async () => _clis.Apply(await client.SetHarnessWayAsync(harness.Id, way, CancellationToken.None)));
    }

    /// <summary>harness.describe: eine Beschreibung aus einer Datei, die der Nutzer wählt. Installiert wird dabei nichts.</summary>
    private async void OnAdd(object sender, RoutedEventArgs e)
    {
        if (_client is not { } client)
        {
            return;
        }

        var dialog = new OpenFileDialog
        {
            Title = "Beschreibung einer CLI wählen",
            Filter = "Beschreibungen (*.json)|*.json|Alle Dateien (*.*)|*.*",
            CheckFileExists = true,
        };
        if (dialog.ShowDialog(Window.GetWindow(this)) != true)
        {
            return;
        }

        string description;
        try
        {
            if (new FileInfo(dialog.FileName).Length > HarnessDescriptionRules.MaxBytes)
            {
                Failed?.Invoke(this, $"Die Datei ist größer als {HarnessDescriptionRules.MaxBytes / 1024} KiB; eine Beschreibung ist das nicht.");
                return;
            }

            description = await File.ReadAllTextAsync(dialog.FileName);
        }
        catch (Exception unreadable) when (unreadable is IOException or UnauthorizedAccessException)
        {
            Failed?.Invoke(this, $"Die Datei ließ sich nicht lesen: {dialog.FileName}");
            return;
        }

        ClosePlan();
        await Busy(async () =>
        {
            var harness = await client.DescribeHarnessAsync(description, CancellationToken.None);
            _clis.Apply(harness);
            _selected = harness.Id;
        });
    }

    /// <summary>harness.forget: nimmt eine eigene Beschreibung aus der Ablage (Regel 16).</summary>
    private async void OnForget(object sender, RoutedEventArgs e)
    {
        if (_client is not { } client || Selected is not { } harness)
        {
            return;
        }

        var answer = MessageBox.Show(
            Window.GetWindow(this)!,
            $"Die Beschreibung von {harness.Name} vergessen?\n\nEs geht nur die Beschreibung im Hub. Das Programm bleibt installiert; "
            + "ihr festes Profil verschwindet, eigene Profile dieser CLI bleiben und starten nicht mehr. Gibt es für sie einen Eintrag im Katalog, gilt danach wieder der.",
            "Beschreibung vergessen",
            MessageBoxButton.OKCancel,
            MessageBoxImage.Question,
            MessageBoxResult.Cancel);
        if (answer != MessageBoxResult.OK)
        {
            return;
        }

        ClosePlan();
        await Busy(async () =>
        {
            await client.ForgetHarnessAsync(harness.Id, CancellationToken.None);
            _clis.Remove(harness.Id);
            _before.Remove(harness.Id);

            // Nach dem Vergessen kann der Katalogeintrag derselben Kennung wieder gelten.
            _clis.Replace(await client.ListHarnessesAsync(CancellationToken.None));
        });
    }

    /// <summary>
    /// Führt einen Aufruf an den Dienst aus, sperrt so lange die Handgriffe und meldet dessen Fehler, statt
    /// ihn zu verschlucken. Danach steht die Ansicht wieder auf dem, was der Dienst zuletzt gesagt hat.
    /// </summary>
    private async Task Busy(Func<Task> call)
    {
        if (_busy)
        {
            return;
        }

        _busy = true;
        Render();
        try
        {
            await call();
        }
        catch (RpcException e)
        {
            Failed?.Invoke(this, e.Message);
        }
        catch (IOException)
        {
            // Die Verbindung ist weg; das Fenster meldet es.
        }
        finally
        {
            _busy = false;
        }

        Render();
    }
}
