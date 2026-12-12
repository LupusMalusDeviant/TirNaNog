using System.Collections.ObjectModel;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using TirNaNog.App.Model;
using TirNaNog.Core;
using TirNaNog.Protocol;

namespace TirNaNog.App;

/// <summary>Eine Zeile in der Liste der Quellen.</summary>
public sealed record SourceRow(string Id, string Name, string Line, string Endpoint, string Pill, Brush PillText, Brush PillBack)
{
    /// <summary>Wie ein Vorleseprogramm die Zeile nennt.</summary>
    public string Spoken => $"{Name}, {Pill}, {Line}";
}

/// <summary>
/// Die Ansicht „Quellen" (gewählte Variante B): links die Modell-Server dieses Rechners, rechts die Seite der
/// gewählten Quelle mit Modellen, den CLIs, die mit ihr können, und dem, was der Hub zum Starten weiß. Alles
/// läuft über das Protokoll des Dienstes (Vertrag 0004); die Ansicht selbst spricht mit keiner Quelle und
/// startet keinen Prozess.
/// </summary>
public partial class SourcesPane : UserControl
{
    /// <summary>So oft holt die sichtbare Ansicht den Stand; der Dienst fragt die Quellen im selben Takt (Regel 13).</summary>
    private const int ReloadEverySeconds = 15;

    private readonly ObservableCollection<SourceRow> _rows = [];
    private readonly DispatcherTimer _clock = new() { Interval = TimeSpan.FromSeconds(1) };
    private SourceBoard _sources = new();
    private HubClient? _client;
    private SecretStoreStatus? _secrets;
    private string? _selected;
    private int _sinceReload;
    private int _loadRound;
    private bool _syncing;

    public SourcesPane()
    {
        InitializeComponent();
        SourceList.ItemsSource = _rows;
        _clock.Tick += (_, _) => OnClock();
        IsVisibleChanged += (_, _) => OnVisibility();
        Unloaded += (_, _) => _clock.Stop();
    }

    /// <summary>Ein Aufruf an den Dienst ist gescheitert; das Fenster zeigt den Grund.</summary>
    public event EventHandler<string>? Failed;

    private ModelSource? Selected => _sources.Find(_selected);

    /// <summary>Die Verbindung zum Dienst; null, solange keine steht.</summary>
    public void Bind(HubClient? client)
    {
        _client = client;
        AddButton.IsEnabled = client is not null;
        if (client is null)
        {
            // Ohne Dienst weiß niemand, ob der Speicher offen ist.
            _secrets = null;
        }

        if (IsVisible)
        {
            _ = ReloadAsync();
        }

        Render();
    }

    /// <summary>secrets.changed: der Stand des Schlüsselspeichers, nie ein Schlüssel oder ein Passwort.</summary>
    public void ShowSecrets(SecretStoreStatus status)
    {
        _secrets = status;
        RenderStore();
    }

    /// <summary>Bringt die Ansicht auf den Stand der Quellen.</summary>
    public void Show(SourceBoard sources)
    {
        _sources = sources;
        Render();
    }

    private void OnVisibility()
    {
        if (IsVisible)
        {
            // Wer hinsieht, bekommt den Stand von jetzt (N11) und danach den Takt des Dienstes.
            _clock.Start();
            _ = ReloadAsync();
        }
        else
        {
            _clock.Stop();
        }
    }

    private void OnClock()
    {
        if (++_sinceReload >= ReloadEverySeconds)
        {
            _ = ReloadAsync();
        }
        else if (Selected is { } source)
        {
            ShowWhy(source);
        }
    }

    private async Task ReloadAsync()
    {
        _sinceReload = 0;
        if (_client is not { } client)
        {
            return;
        }

        var round = ++_loadRound;
        try
        {
            var sources = await client.ListSourcesAsync(CancellationToken.None);
            var secrets = await client.SecretsStatusAsync(CancellationToken.None);
            if (round == _loadRound && ReferenceEquals(client, _client))
            {
                _sources.Replace(sources);
                _secrets = secrets;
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

    /// <summary>
    /// Die Zeile des Schlüsselspeichers über der Liste (Vertrag 0009, „Oberfläche"): zu mahnt sie in der Farbe
    /// der Rückfragen, offen steht sie ruhig da; ohne Speicher gibt es sie nicht.
    /// </summary>
    private void RenderStore()
    {
        if (_client is null || SecretText.Band(_secrets) is not { } band)
        {
            StoreBand.Visibility = Visibility.Collapsed;
            return;
        }

        StoreBand.Visibility = Visibility.Visible;
        StoreBand.Background = (Brush)FindResource(band.Locked ? "Gate.Ask.Back" : "RaisedBrush");
        StoreBand.BorderBrush = (Brush)FindResource(band.Locked ? "Gate.Ask.Border" : "BorderBrush");
        StoreTitle.Foreground = (Brush)FindResource(band.Locked ? "Gate.Ask.Text" : "TextBrush");
        StoreTitle.Text = band.Title;
        StoreDetail.Text = band.Detail;
        UnlockButton.Visibility = band.Locked ? Visibility.Visible : Visibility.Collapsed;
        LockButton.Visibility = ChangePasswordButton.Visibility = band.Locked ? Visibility.Collapsed : Visibility.Visible;
    }

    private void Render()
    {
        RenderStore();
        var ordered = _sources.Ordered();
        _selected = _sources.Selection(_selected);
        _syncing = true;
        try
        {
            _rows.Clear();
            foreach (var source in ordered)
            {
                var tone = SourceText.ToneOf(source.State);
                _rows.Add(new SourceRow(
                    source.Id,
                    source.Name,
                    SourceText.ListLine(source),
                    source.Endpoint,
                    SourceText.State(source),
                    (Brush)FindResource($"Pill.{tone}.Text"),
                    (Brush)FindResource($"Pill.{tone}.Back")));
            }

            SourceList.SelectedItem = _rows.FirstOrDefault(r => r.Id == _selected);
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
        EndpointText.Text = selected.Endpoint;
        ShowChips(selected);

        var actions = SourceText.Actions(selected);
        var connected = _client is not null;
        var network = SourceText.IsNetwork(selected);

        // An einer Quelle im Netz gibt es nichts zu starten, zu stoppen oder zu fragen (Vertrag 0008, Regel 20).
        StartButton.Visibility = StopButton.Visibility = RefreshButton.Visibility =
            network ? Visibility.Collapsed : Visibility.Visible;
        StartCard.Visibility = network ? Visibility.Collapsed : Visibility.Visible;
        StartButton.IsEnabled = connected && actions.CanStart;
        StopButton.IsEnabled = connected && actions.CanStop;
        RefreshButton.IsEnabled = connected;
        EditButton.IsEnabled = connected;
        RemoveButton.IsEnabled = connected && actions.CanRemove;
        StartButton.ToolTip = actions.CanStart ? "Startet das eingetragene Programm ohne Fenster." : StartBlock(selected);
        StopButton.ToolTip = actions.CanStop
            ? "Beendet den Prozess, den der Hub gestartet hat."
            : "Stoppen geht nur bei Quellen, die der Hub gestartet hat.";

        var connection = SourceText.Connection(selected);
        ConnectionList.ItemsSource = connection;
        ConnectionCard.Visibility = connection.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
        RemoveButton.ToolTip = actions.CanRemove
            ? "Nimmt nur den Eintrag weg. Die Quelle selbst bleibt, wie sie ist."
            : "Der Hub hat diese Quelle gestartet: erst stoppen, dann entfernen.";

        var failed = selected.State == SourceState.Failed && !string.IsNullOrWhiteSpace(selected.StateDetail);
        ReasonText.Text = failed ? selected.StateDetail : string.Empty;
        ReasonText.Visibility = failed ? Visibility.Visible : Visibility.Collapsed;
        ShowWhy(selected);

        var models = SourceText.Models(selected);
        ModelList.ItemsSource = models;
        NoModelsText.Text = SourceText.NoModels(selected) ?? string.Empty;
        NoModelsText.Visibility = models.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        ModelTable.Visibility = models.Count == 0 ? Visibility.Collapsed : Visibility.Visible;

        UseList.ItemsSource = SourceText.UsableWith(selected);
        ToolCallNote.Visibility = selected.ToolCalls ? Visibility.Collapsed : Visibility.Visible;

        ProgramText.Text = SourceText.CommandLine(selected) ?? "nicht eingetragen";
        // Eine Ausgabe gibt es nur von einer Quelle, die der Hub startet.
        LogText.Text = selected.Program is null ? "–" : Path.Combine(DataPaths.Root(), "logs", $"quelle-{selected.Id}.log");
    }

    private static string StartBlock(ModelSource source) => source.State switch
    {
        SourceState.Running => "Die Quelle läuft bereits.",
        SourceState.Starting => "Die Quelle startet bereits.",
        _ => "Kein Programm eingetragen: der Hub kann die Quelle anzeigen, aber nicht starten.",
    };

    /// <summary>Der Satz unter den Knöpfen: was gesperrt ist und warum, ein Hinweis des Dienstes, und wann zuletzt gefragt wurde.</summary>
    private void ShowWhy(ModelSource source)
    {
        var parts = new List<string>();
        if (SourceText.Actions(source).Why is { } why)
        {
            parts.Add(why);
        }

        if (source.State != SourceState.Failed && !string.IsNullOrWhiteSpace(source.StateDetail))
        {
            parts.Add(char.ToUpperInvariant(source.StateDetail[0]) + source.StateDetail[1..].TrimEnd('.') + ".");
        }

        // Eine Quelle im Netz fragt der Hub nie; „noch nicht gefragt" klänge, als käme die Antwort noch.
        if (!SourceText.IsNetwork(source))
        {
            parts.Add(SourceText.Asked(source.CheckedAt, DateTimeOffset.UtcNow));
        }

        WhyText.Text = string.Join(' ', parts);
    }

    private void ShowChips(ModelSource source)
    {
        Chips.Children.Clear();
        if (SourceText.IsNetwork(source))
        {
            // „im Netz" ist kein Zustand, den der Hub erfragt hätte, sondern wo die Quelle liegt. Dieselbe Marke
            // wie an Profil und Sitzung: was hierüber läuft, rechnet nicht auf diesem Rechner.
            AddChip(SourceText.State(source), warn: true);
        }
        else
        {
            var tone = SourceText.ToneOf(source.State);
            Chips.Children.Add(new Border
            {
                CornerRadius = new CornerRadius(11),
                Padding = new Thickness(10, 2, 10, 3),
                Margin = new Thickness(0, 0, 6, 6),
                VerticalAlignment = VerticalAlignment.Center,
                Background = (Brush)FindResource($"Pill.{tone}.Back"),
                Child = new TextBlock
                {
                    Text = SourceText.State(source),
                    FontSize = 12,
                    Foreground = (Brush)FindResource($"Pill.{tone}.Text"),
                },
            });
        }

        AddChip(SourceText.KindAndVersion(source), warn: false);
        if (source.State is SourceState.Running or SourceState.Starting)
        {
            AddChip(source.Managed ? "vom Hub gestartet" : "nicht vom Hub gestartet", warn: false);
        }

        if (!source.ToolCalls)
        {
            AddChip("ohne Werkzeugaufrufe", warn: true);
        }
    }

    private void AddChip(string text, bool warn)
    {
        var label = new TextBlock { Text = text, Style = (Style)FindResource("ChipText") };
        var chip = new Border { Style = (Style)FindResource("Chip"), Child = label };
        if (warn)
        {
            label.Foreground = (Brush)FindResource("Chip.Dirty.Text");
            chip.BorderBrush = (Brush)FindResource("Chip.Dirty.Border");
        }

        Chips.Children.Add(chip);
    }

    // ---- Handgriffe -------------------------------------------------------------------------------

    private void OnSourceSelection(object sender, SelectionChangedEventArgs e)
    {
        if (_syncing || SourceList.SelectedItem is not SourceRow row || row.Id == _selected)
        {
            return;
        }

        _selected = row.Id;
        Render();
    }

    private async void OnStart(object sender, RoutedEventArgs e)
    {
        if (_client is not { } client || Selected is not { } source)
        {
            return;
        }

        await Guarded(async () => Took(await client.StartSourceAsync(source.Id, CancellationToken.None)));
    }

    private async void OnStop(object sender, RoutedEventArgs e)
    {
        if (_client is not { } client || Selected is not { } source)
        {
            return;
        }

        var answer = MessageBox.Show(
            Window.GetWindow(this)!,
            $"Die Quelle {source.Name} stoppen?\n\nDer Hub beendet den Prozess, den er gestartet hat. Sitzungen, die gerade ein Modell dieser Quelle benutzen, verlieren es.",
            "Quelle stoppen",
            MessageBoxButton.OKCancel,
            MessageBoxImage.Question,
            MessageBoxResult.Cancel);
        if (answer != MessageBoxResult.OK)
        {
            return;
        }

        await Guarded(async () => Took(await client.StopSourceAsync(source.Id, CancellationToken.None)));
    }

    private async void OnRefresh(object sender, RoutedEventArgs e)
    {
        if (_client is null || Selected is not { } source)
        {
            return;
        }

        await AskAsync(source.Id);
    }

    /// <summary>source.refresh für eine Quelle: der Dienst fragt sie jetzt, nur lesend (Regel 13).</summary>
    private Task AskAsync(string sourceId) => _client is not { } client
        ? Task.CompletedTask
        : Guarded(async () =>
        {
            foreach (var asked in await client.RefreshSourcesAsync(sourceId, CancellationToken.None))
            {
                _sources.Apply(asked);
            }

            Render();
        });

    private void OnAdd(object sender, RoutedEventArgs e)
    {
        if (_client is not { } client)
        {
            return;
        }

        // Lehnt der Dienst erst den Schlüssel ab, steht die Quelle schon: der nächste Versuch ändert sie, statt
        // sie ein zweites Mal einzutragen.
        ModelSource? added = null;
        SourceEditWindow? dialog = null;
        dialog = new SourceEditWindow(null, (draft, key) => Submit(
            client,
            dialog!,
            () => added is null
                ? client.AddSourceAsync(SourceText.Create(draft), CancellationToken.None)
                : client.UpdateSourceAsync(SourceText.Changes(added, draft), CancellationToken.None),
            key,
            source => added = source))
        {
            Owner = Window.GetWindow(this),
        };
        dialog.ShowDialog();
    }

    private void OnEdit(object sender, RoutedEventArgs e)
    {
        if (_client is not { } client || Selected is not { } source)
        {
            return;
        }

        SourceEditWindow? dialog = null;
        dialog = new SourceEditWindow(source, (draft, key) => Submit(
            client,
            dialog!,
            () => client.UpdateSourceAsync(SourceText.Changes(source, draft), CancellationToken.None),
            key))
        {
            Owner = Window.GetWindow(this),
        };
        dialog.ShowDialog();
    }

    /// <summary>
    /// Schickt eine Eingabe aus dem Dialog; liefert den Grund, wenn der Dienst sie ablehnt, damit der Dialog
    /// offen bleibt. Soll ein Schlüssel gespeichert werden, kommt zuerst der Speicher (anlegen oder
    /// aufschließen), dann die Quelle, dann der Schlüssel: bricht der Nutzer beim Passwort ab, ist noch nichts
    /// geändert. Der Schlüssel geht von hier zum Dienst und wird nirgends festgehalten.
    /// </summary>
    /// <param name="sent">Bekommt die Quelle, sobald der Dienst sie angenommen hat.</param>
    private async Task<string?> Submit(
        HubClient client, Window dialog, Func<Task<ModelSource>> call, SourceKeyEdit key, Action<ModelSource>? sent = null)
    {
        try
        {
            if (key.Key is not null && !await SecretDialogs.EnsureOpenAsync(dialog, client))
            {
                return SecretText.StoreNeeded;
            }

            var source = await call();
            sent?.Invoke(source);
            _selected = source.Id;
            Took(source);
            if (key.Key is { } value)
            {
                Took(await client.SetSourceKeyAsync(source.Id, value, CancellationToken.None));
            }
            else if (key.Clear)
            {
                Took(await client.ClearSourceKeyAsync(source.Id, CancellationToken.None));
            }

            // Eine neue oder geänderte Quelle soll nicht bis zum nächsten Takt „noch nicht gefragt" heißen.
            _ = AskAsync(source.Id);
            return null;
        }
        catch (RpcException e)
        {
            return e.Message;
        }
        catch (IOException)
        {
            return "Die Verbindung zum Dienst ist weg.";
        }
    }

    // ---- Schlüsselspeicher ------------------------------------------------------------------------

    private void OnUnlock(object sender, RoutedEventArgs e)
    {
        if (_client is { } client && Window.GetWindow(this) is { } owner && SecretDialogs.Unlock(owner, client))
        {
            // Der Stand kommt auch als Mitteilung; wer gerade aufgeschlossen hat, soll nicht darauf warten.
            _ = ReloadAsync();
        }
    }

    private async void OnLock(object sender, RoutedEventArgs e)
    {
        if (_client is not { } client)
        {
            return;
        }

        await Guarded(async () =>
        {
            _secrets = await client.LockSecretsAsync(CancellationToken.None);
            RenderStore();
        });
    }

    private void OnChangePassword(object sender, RoutedEventArgs e)
    {
        if (_client is { } client && Window.GetWindow(this) is { } owner)
        {
            SecretDialogs.Change(owner, client);
        }
    }

    private async void OnRemove(object sender, RoutedEventArgs e)
    {
        if (_client is not { } client || Selected is not { } source)
        {
            return;
        }

        // Mit der Quelle geht ihr gespeicherter Schlüssel (Vertrag 0009, Regel 8); das steht vorher da.
        var keyToo = SecretText.HasStoredKey(source) ? " Ihr gespeicherter Schlüssel wird mit gelöscht." : string.Empty;
        var answer = MessageBox.Show(
            Window.GetWindow(this)!,
            $"Die Quelle {source.Name} aus der Liste nehmen?\n\nEs geht nur der Eintrag.{keyToo} Der Hub beendet nichts und löscht sonst nichts; läuft die Quelle, läuft sie weiter.",
            "Quelle entfernen",
            MessageBoxButton.OKCancel,
            MessageBoxImage.Question,
            MessageBoxResult.Cancel);
        if (answer != MessageBoxResult.OK)
        {
            return;
        }

        await Guarded(async () =>
        {
            await client.RemoveSourceAsync(source.Id, CancellationToken.None);
            _sources.Remove(source.Id);
            Render();
        });
    }

    private void Took(ModelSource source)
    {
        _sources.Apply(source);
        Render();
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
            Failed?.Invoke(this, e.Message);
        }
        catch (IOException)
        {
            // Die Verbindung ist weg; das Fenster meldet es.
        }
    }
}
