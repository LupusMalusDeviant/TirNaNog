using System.Collections.ObjectModel;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using System.Windows.Threading;
using TirNaNog.App.Model;
using TirNaNog.Core;
using TirNaNog.Protocol;

namespace TirNaNog.App;

/// <summary>Eine Zeile in der Liste der Profile.</summary>
/// <param name="Group">„Eigene" oder „Eingebaut".</param>
/// <param name="Chip">Worüber das Profil läuft.</param>
/// <param name="Dim">Nicht startbar: der Name tritt zurück, der Grund steht in der Zeile darunter.</param>
public sealed record ProfileItem(string Id, string Name, string Line, string Group, string Chip, Brush ChipText, Brush ChipBorder, bool Dim)
{
    /// <summary>Wie ein Vorleseprogramm die Zeile nennt.</summary>
    public string Spoken => $"{Name}, {Chip}, {Line}";
}

/// <summary>
/// Die Ansicht „Profile" (gewählte Variante A): links die eigenen und die eingebauten Profile, rechts die
/// Seite des gewählten mit dem, worüber es läuft, was es der CLI mitgibt und den Sitzungen, die es benutzen.
/// Alles läuft über das Protokoll des Dienstes (Vertrag 0004); die Ansicht startet nichts selbst: eine
/// Sitzung beginnt erst im Dialog „Neue Sitzung".
/// </summary>
public partial class ProfilesPane : UserControl
{
    /// <summary>So oft holt die sichtbare Ansicht den Stand; profile.list fragt die Quellen, wenn ihr Stand zu alt ist (N35).</summary>
    private const int ReloadEverySeconds = 15;

    private const string OwnGroup = "Eigene";
    private const string BuiltInGroup = "Eingebaut";

    private readonly ObservableCollection<ProfileItem> _rows = [];
    private readonly DispatcherTimer _clock = new() { Interval = TimeSpan.FromSeconds(1) };
    private ProfileBoard _profiles = new();
    private SourceBoard _sources = new();
    private ProjectBoard _projects = new();
    private IReadOnlyList<Harness> _harnesses = [];
    private IReadOnlyList<Session> _sessions = [];
    private HubClient? _client;
    private string? _selected;
    private int _sinceReload;
    private int _loadRound;
    private bool _syncing;

    public ProfilesPane()
    {
        InitializeComponent();
        var view = CollectionViewSource.GetDefaultView(_rows);
        view.GroupDescriptions.Add(new PropertyGroupDescription(nameof(ProfileItem.Group)));
        ProfileList.ItemsSource = view;
        _clock.Tick += (_, _) => OnClock();
        IsVisibleChanged += (_, _) => OnVisibility();
        Unloaded += (_, _) => _clock.Stop();
    }

    /// <summary>Ein Aufruf an den Dienst ist gescheitert; das Fenster zeigt den Grund.</summary>
    public event EventHandler<string>? Failed;

    /// <summary>Der Nutzer will eine Sitzung mit diesem Profil beginnen; das Fenster öffnet den Dialog dafür.</summary>
    public event EventHandler<string>? SessionRequested;

    /// <summary>Der Nutzer hat eine Sitzung des Profils gewählt; das Fenster zeigt sie.</summary>
    public event EventHandler<string>? SessionChosen;

    /// <summary>Die Ansicht hat den Stand der Profile geändert oder neu geholt; wer ihre Namen zeigt, zeichnet neu.</summary>
    public event EventHandler? Changed;

    private Profile? Selected => _profiles.Find(_selected);

    /// <summary>Die Verbindung zum Dienst; null, solange keine steht.</summary>
    public void Bind(HubClient? client)
    {
        _client = client;
        AddButton.IsEnabled = client is not null;
        if (IsVisible)
        {
            _ = ReloadAsync();
        }

        Render();
    }

    /// <summary>Bringt die Ansicht auf den Stand von Profilen, Quellen, CLIs und Sitzungen.</summary>
    public void Show(
        ProfileBoard profiles,
        SourceBoard sources,
        IReadOnlyList<Harness> harnesses,
        IReadOnlyList<Session> sessions,
        ProjectBoard projects)
    {
        _profiles = profiles;
        _sources = sources;
        _harnesses = harnesses;
        _sessions = sessions;
        _projects = projects;
        Render();
    }

    private void OnVisibility()
    {
        if (IsVisible)
        {
            // Wer hinsieht, bekommt den Stand von jetzt und danach den Takt des Dienstes.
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
    }

    /// <summary>
    /// Holt Profile und Quellen. Erst die Profile: profile.list fragt die Quellen, wenn ihr Stand zu alt ist,
    /// und die Liste der Quellen danach ist dann dieselbe, aus der die Startbarkeit kommt.
    /// </summary>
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
            var profiles = await client.ListProfilesAsync(CancellationToken.None);
            var sources = await client.ListSourcesAsync(CancellationToken.None);
            if (round == _loadRound && ReferenceEquals(client, _client))
            {
                _profiles.Replace(profiles);
                _sources.Replace(sources);
                Render();
                Changed?.Invoke(this, EventArgs.Empty);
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

    private Harness? HarnessOf(Profile profile) => _harnesses.FirstOrDefault(h => h.Id == profile.HarnessId);

    private void Render()
    {
        _selected = _profiles.Selection(_selected);
        _syncing = true;
        try
        {
            _rows.Clear();
            foreach (var profile in _profiles.Own())
            {
                _rows.Add(Item(profile, OwnGroup));
            }

            foreach (var profile in _profiles.BuiltIn())
            {
                _rows.Add(Item(profile, BuiltInGroup));
            }

            ProfileList.SelectedItem = _rows.FirstOrDefault(r => r.Id == _selected);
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

        var source = _sources.Find(selected.SourceId);
        var harness = HarnessOf(selected);
        Detail.Visibility = Visibility.Visible;
        NameText.Text = selected.Name;
        ShowChips(selected, harness, source);

        var actions = ProfileText.Actions(selected, _sessions);
        var connected = _client is not null;
        StartButton.IsEnabled = connected && actions.CanStart;
        EditButton.IsEnabled = connected && actions.CanEdit;
        CopyButton.IsEnabled = connected;
        RemoveButton.IsEnabled = connected && actions.CanRemove;
        StartButton.ToolTip = actions.StartBlock
            ?? (SecretText.WaitsForUnlock(selected)
                ? SecretText.StartAsksSentence
                : "Öffnet den Dialog „Neue Sitzung“ mit diesem Profil; dort wählst du den Ordner.");
        EditButton.ToolTip = actions.CanEdit
            ? "Was du änderst, gilt ab dem nächsten Start; laufende Sitzungen bleiben, wie sie sind."
            : "Eingebaute Profile lassen sich nicht ändern, nur kopieren.";
        RemoveButton.ToolTip = actions.RemoveBlock ?? "Löscht nur das Profil. Beendete Sitzungen bleiben stehen, lassen sich aber nicht mehr fortsetzen.";

        // Am geschlossenen Schlüsselspeicher ist das Profil nicht gesperrt: der Start fragt nach dem Passwort.
        var blocked = !SecretText.CanStart(selected);
        ReasonText.Text = blocked ? $"Nicht startbar: {selected.Reason ?? "ohne Grund"}" : string.Empty;
        ReasonText.Visibility = blocked ? Visibility.Visible : Visibility.Collapsed;
        WhyText.Text = SecretText.WaitsForUnlock(selected)
            ? SecretText.StartAsksSentence + " " + ProfileText.Why(selected, source)
            : ProfileText.Why(selected, source);

        RunsOverList.ItemsSource = ProfileText.RunsOver(selected, harness, source);
        StartList.ItemsSource = ProfileText.Start(selected);
        ShowSessions(selected);
    }

    private ProfileItem Item(Profile profile, string group)
    {
        var source = _sources.Find(profile.SourceId);
        var key = ProfileText.BillingKey(profile.Billing);
        return new ProfileItem(
            profile.Id,
            profile.Name,
            ProfileText.ListLine(profile, HarnessOf(profile), source),
            group,
            ProfileText.ListChip(profile.Billing),
            (Brush)FindResource($"Chip.{key}.Text"),
            (Brush)FindResource($"Chip.{key}.Border"),
            Dim: !SecretText.CanStart(profile));
    }

    private void ShowChips(Profile profile, Harness? harness, ModelSource? source)
    {
        Chips.Children.Clear();
        var key = ProfileText.BillingKey(profile.Billing);
        AddChip(ProfileText.Billing(profile, source), (Brush)FindResource($"Chip.{key}.Text"), (Brush)FindResource($"Chip.{key}.Border"));
        AddChip(ProfileText.Cli(profile, harness));
        if (source is not null)
        {
            AddChip($"{source.Name} · {SourceText.State(source)}");
            if (!source.ToolCalls)
            {
                AddChip("ohne Werkzeugaufrufe", (Brush)FindResource("Chip.Dirty.Text"), (Brush)FindResource("Chip.Dirty.Border"));
            }
        }

        if (profile.BuiltIn)
        {
            AddChip("eingebaut");
        }
    }

    private void AddChip(string text, Brush? foreground = null, Brush? border = null)
    {
        var label = new TextBlock { Text = text, Style = (Style)FindResource("ChipText") };
        var chip = new Border { Style = (Style)FindResource("Chip"), Child = label };
        if (foreground is not null)
        {
            label.Foreground = foreground;
        }

        if (border is not null)
        {
            chip.BorderBrush = border;
        }

        Chips.Children.Add(chip);
    }

    private void ShowSessions(Profile profile)
    {
        var rows = Inbox.Order(_sessions.Where(s => s.ProfileId == profile.Id))
            .Select(session =>
            {
                var tone = Labels.ToneOf(session.State);
                var place = _projects.Find(session.ProjectId)?.Name
                    ?? Path.GetFileName(Path.TrimEndingDirectorySeparator(session.Cwd));
                return new SessionRow(
                    session.Id,
                    session.Title,
                    $"{ProjectText.RunsOn(session, profile)} · {place}",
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

    // ---- Handgriffe -------------------------------------------------------------------------------

    private void OnProfileSelection(object sender, SelectionChangedEventArgs e)
    {
        if (_syncing || ProfileList.SelectedItem is not ProfileItem row || row.Id == _selected)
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

    private void OnNewSession(object sender, RoutedEventArgs e)
    {
        if (Selected is { } profile && SecretText.CanStart(profile))
        {
            SessionRequested?.Invoke(this, profile.Id);
        }
    }

    private async void OnAdd(object sender, RoutedEventArgs e)
    {
        if (_client is not { } client)
        {
            return;
        }

        await OpenAsync(client, edited: null, template: null);
    }

    private async void OnCopy(object sender, RoutedEventArgs e)
    {
        if (_client is not { } client || Selected is not { } profile)
        {
            return;
        }

        var name = ProfileText.CopyName(profile.Name, _profiles.All().Select(p => p.Name));
        await OpenAsync(client, edited: null, template: profile with { Name = name });
    }

    private async void OnEdit(object sender, RoutedEventArgs e)
    {
        if (_client is not { } client || Selected is not { BuiltIn: false } profile)
        {
            return;
        }

        await OpenAsync(client, edited: profile, template: null);
    }

    /// <summary>Öffnet den Dialog zum Anlegen (mit oder ohne Vorlage) oder zum Bearbeiten.</summary>
    private async Task OpenAsync(HubClient client, Profile? edited, Profile? template)
    {
        if (_harnesses.Count == 0)
        {
            // Die CLIs nach ihrer Fassung zu fragen dauert beim ersten Mal; ohne sie gäbe es nichts zu wählen.
            await Guarded(async () => _harnesses = await client.ListHarnessesAsync(CancellationToken.None));
            if (_harnesses.Count == 0)
            {
                return;
            }
        }

        Func<ProfileDraft, Task<string?>> submit = edited is null
            ? draft => Submit(() => client.CreateProfileAsync(ProfileText.Create(draft), CancellationToken.None))
            : draft => Submit(() => client.UpdateProfileAsync(ProfileText.Changes(edited, draft), CancellationToken.None));
        var dialog = new ProfileEditWindow(edited, template, _harnesses, _sources.Ordered(), submit)
        {
            Owner = Window.GetWindow(this),
        };
        dialog.ShowDialog();
    }

    /// <summary>Schickt eine Eingabe aus dem Dialog; liefert den Grund, wenn der Dienst sie ablehnt, damit der Dialog offen bleibt.</summary>
    private async Task<string?> Submit(Func<Task<Profile>> call)
    {
        try
        {
            var profile = await call();
            _selected = profile.Id;
            _profiles.Apply(profile);
            Render();
            Changed?.Invoke(this, EventArgs.Empty);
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

    private async void OnRemove(object sender, RoutedEventArgs e)
    {
        if (_client is not { } client || Selected is not { BuiltIn: false } profile)
        {
            return;
        }

        var ended = _sessions.Count(s => s.ProfileId == profile.Id);
        var answer = MessageBox.Show(
            Window.GetWindow(this)!,
            $"Das Profil {profile.Name} löschen?\n\n"
            + (ended == 0
                ? "Es gibt keine Sitzung mit diesem Profil."
                : "Beendete Sitzungen mit diesem Profil bleiben in der Liste, lassen sich danach aber nicht mehr fortsetzen."),
            "Profil löschen",
            MessageBoxButton.OKCancel,
            MessageBoxImage.Question,
            MessageBoxResult.Cancel);
        if (answer != MessageBoxResult.OK)
        {
            return;
        }

        await Guarded(async () =>
        {
            await client.RemoveProfileAsync(profile.Id, CancellationToken.None);
            _profiles.Remove(profile.Id);
            Render();
            Changed?.Invoke(this, EventArgs.Empty);
        });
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
