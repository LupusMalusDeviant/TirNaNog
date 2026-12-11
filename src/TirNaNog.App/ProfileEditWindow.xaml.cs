using System.Windows;
using System.Windows.Controls;
using TirNaNog.App.Model;
using TirNaNog.Core;

namespace TirNaNog.App;

/// <summary>
/// Der Dialog für profile.create und profile.update: Name, CLI, Quelle, Modell, Argumente und Umgebung eines
/// Profils. Er prüft mit denselben Regeln wie der Dienst, was sich ohne ihn sagen lässt, und bleibt offen,
/// wenn der Dienst die Eingabe ablehnt – mit dessen Grund, statt die Eingabe zu verwerfen. Er startet nichts.
/// </summary>
public partial class ProfileEditWindow : Window
{
    private readonly Profile? _profile;
    private readonly IReadOnlyList<Harness> _harnesses;
    private readonly IReadOnlyList<ModelSource> _sources;
    private readonly Func<ProfileDraft, Task<string?>> _submit;
    private readonly bool _ready;
    private string? _refused;
    private bool _sending;
    private bool _syncing;

    /// <param name="profile">Das Profil, das bearbeitet wird; null beim Anlegen.</param>
    /// <param name="template">Beim Anlegen: ein Profil, dessen Angaben vorbelegt sind (Kopieren); sonst null.</param>
    /// <param name="submit">Schickt die Eingabe zum Dienst; liefert dessen Grund, wenn er sie ablehnt, sonst null.</param>
    public ProfileEditWindow(
        Profile? profile,
        Profile? template,
        IReadOnlyList<Harness> harnesses,
        IReadOnlyList<ModelSource> sources,
        Func<ProfileDraft, Task<string?>> submit)
    {
        InitializeComponent();
        WindowTone.Attach(this);
        _profile = profile;
        _harnesses = harnesses;
        _sources = sources;
        _submit = submit;

        var from = profile ?? template;
        if (profile is not null)
        {
            Title = "Profil bearbeiten";
            OkButton.Content = "Übernehmen";
        }
        else if (template is not null)
        {
            Title = "Profil kopieren";
        }

        var clis = ProfileText.CliChoices(harnesses);
        CliList.ItemsSource = clis;
        CliList.SelectedItem = clis.FirstOrDefault(c => c.Id == from?.HarnessId)
            ?? clis.FirstOrDefault(c => harnesses.Any(h => h.Id == c.Id && h.Installed))
            ?? (clis.Count > 0 ? clis[0] : null);
        NameBox.Text = from?.Name ?? string.Empty;
        ArgumentsBox.Text = from is null ? string.Empty : SourceText.ArgumentsText(from.Arguments);
        EnvironmentBox.Text = from is null ? string.Empty : ProfileText.EnvironmentText(from.Environment);
        ShowSources(from?.SourceId);
        ModelBox.Text = from?.Model ?? string.Empty;
        ShowModels();

        _ready = true;
        Update();
        Loaded += (_, _) =>
        {
            NameBox.Focus();
            NameBox.SelectAll();
        };
    }

    private Harness? Cli => CliList.SelectedItem is CliChoice choice ? _harnesses.FirstOrDefault(h => h.Id == choice.Id) : null;

    private string? SourceId => (SourceList.SelectedItem as SourceChoice)?.Id;

    private ModelSource? Source => _sources.FirstOrDefault(s => s.Id == SourceId);

    private ProfileDraft Draft(out string? environmentProblem)
    {
        var environment = ProfileText.ParseEnvironment(EnvironmentBox.Text, out environmentProblem);
        return new ProfileDraft(
            NameBox.Text.Trim(),
            Cli?.Id ?? string.Empty,
            SourceId,
            ModelBox.IsEnabled && ModelBox.Text.Trim().Length > 0 ? ModelBox.Text.Trim() : null,
            SourceText.ParseArguments(ArgumentsBox.Text),
            environment ?? ProfileRules.NoEnvironment);
    }

    /// <summary>
    /// Die Quellen für die gewählte CLI. Die bisherige Wahl bleibt, wenn die CLI mit ihr reden kann; ein
    /// Profil, das eine verschwundene Quelle nennt, zeigt sie weiter, damit ein Umbenennen sie nicht still entfernt.
    /// </summary>
    private void ShowSources(string? wanted)
    {
        var choices = ProfileText.SourceChoices(Cli, _sources).ToList();
        if (wanted is not null && choices.TrueForAll(c => c.Id != wanted))
        {
            choices.Add(new SourceChoice(wanted, wanted, "gibt es nicht mehr", Startable: false));
        }

        _syncing = true;
        try
        {
            SourceList.ItemsSource = choices;

            // Beim Öffnen steht da, was das Profil nennt, auch wenn es so nicht starten kann; nach einem Wechsel
            // der CLI fällt eine Quelle weg, mit der die neue CLI nie reden kann.
            var keep = choices.FirstOrDefault(c => c.Id == wanted && (c.Startable || !_ready));
            SourceList.SelectedItem = keep ?? choices[0];
        }
        finally
        {
            _syncing = false;
        }
    }

    /// <summary>Die Modelle der gewählten Quelle zum Anklicken, und der Satz, der sagt, was im Feld stehen darf.</summary>
    private void ShowModels()
    {
        var traits = ProfileText.Traits(Cli?.Id ?? string.Empty);
        var source = Source;
        var models = source is null ? [] : SourceText.Models(source);
        _syncing = true;
        try
        {
            ModelList.ItemsSource = models;
            ModelList.SelectedItem = models.FirstOrDefault(m => m.Name == ModelBox.Text.Trim());
        }
        finally
        {
            _syncing = false;
        }

        ModelList.Visibility = models.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
        ModelBox.IsEnabled = SourceId is not null || traits.ModelSwitch;
        ModelNote.Text = SourceId is not null
            ? source is null ? "Diese Quelle gibt es nicht mehr; ihre Modelle sind unbekannt."
                : models.Count > 0 ? "Eines aus der Liste wählen oder den Namen eintragen. Der Hub lädt kein Modell nach: führt die Quelle es nicht, startet das Profil nicht."
                : (SourceText.NoModels(source) ?? string.Empty) + " Den Namen kannst du trotzdem eintragen."
            : traits.Shell ? "Ein Terminal hat kein Modell."
            : traits.ModelSwitch ? "Freiwillig. Leer heißt: die CLI wählt selbst, und du stellst es in der Sitzung um."
            : $"{Cli?.Name ?? "Diese CLI"} hat keinen Schalter für ein Modell; ohne Quelle wählst du es in der Sitzung.";
    }

    private void OnCliChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!_ready)
        {
            return;
        }

        ShowSources(SourceId);
        ShowModels();
        Changed();
    }

    private void OnSourceChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!_ready || _syncing)
        {
            return;
        }

        ShowModels();
        Changed();
    }

    private void OnModelChosen(object sender, SelectionChangedEventArgs e)
    {
        if (!_ready || _syncing || ModelList.SelectedItem is not ModelLine model)
        {
            return;
        }

        ModelBox.Text = model.Name;
    }

    private void OnChanged(object sender, RoutedEventArgs e) => Changed();

    private void Changed()
    {
        // Eine Ablehnung des Dienstes gilt der Eingabe, die er gesehen hat; mit der nächsten Änderung ist sie überholt.
        _refused = null;
        Update();
    }

    private void Update()
    {
        // Die Felder melden sich schon, während das Fenster noch aufgebaut wird.
        if (!_ready)
        {
            return;
        }

        var draft = Draft(out var environmentProblem);
        var problem = environmentProblem ?? ProfileText.Problem(draft);

        // Ein neues Formular mahnt den fehlenden Namen noch nicht an: es zeigt, was sonst nicht stimmt, oder nichts.
        var unnamed = _profile is null && draft.Name.Length == 0;
        var shown = _refused ?? (unnamed ? environmentProblem ?? ProfileText.Problem(draft with { Name = "x" }) : problem);
        ProblemText.Text = shown ?? string.Empty;
        ProblemText.Visibility = shown is null ? Visibility.Collapsed : Visibility.Visible;
        RunsOnText.Text = ProfileText.Preview(draft, Source);
        OkButton.IsEnabled = problem is null && !_sending;
    }

    private async void OnOk(object sender, RoutedEventArgs e)
    {
        var draft = Draft(out var environmentProblem);
        if (_sending || environmentProblem is not null || ProfileText.Problem(draft) is not null)
        {
            return;
        }

        _sending = true;
        Update();
        try
        {
            _refused = await _submit(draft);
        }
        finally
        {
            _sending = false;
        }

        if (!IsVisible)
        {
            // Während der Dienst antwortete, hat der Nutzer das Fenster geschlossen.
            return;
        }

        if (_refused is null)
        {
            DialogResult = true;
            return;
        }

        Update();
    }
}
