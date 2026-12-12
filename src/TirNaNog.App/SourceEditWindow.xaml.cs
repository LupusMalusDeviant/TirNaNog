using System.IO;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;
using TirNaNog.App.Model;
using TirNaNog.Core;

namespace TirNaNog.App;

/// <summary>
/// Der Dialog für source.add und source.update: Art, Name, Adresse, Programm und Argumente einer Quelle, bei
/// der Art „kompatibel" dazu ihr Schlüssel (Vertrag 0009). Er prüft, was sich ohne den Dienst sagen lässt, und
/// bleibt offen, wenn der Dienst die Eingabe ablehnt – mit dessen Grund, statt die Eingabe zu verwerfen. Einen
/// gespeicherten Schlüssel kennt er nicht: das Feld ist beim Öffnen immer leer.
/// </summary>
public partial class SourceEditWindow : Window
{
    private readonly ModelSource? _source;
    private readonly Func<SourceDraft, SourceKeyEdit, Task<string?>> _submit;
    private readonly bool _ready;
    private string? _refused;
    private bool _sending;
    private bool _clearKey;

    /// <param name="source">Die Quelle, die bearbeitet wird; null beim Eintragen.</param>
    /// <param name="submit">
    /// Schickt die Eingabe und, was am Schlüssel geändert werden soll, zum Dienst; liefert dessen Grund, wenn er
    /// sie ablehnt, sonst null.
    /// </param>
    public SourceEditWindow(ModelSource? source, Func<SourceDraft, SourceKeyEdit, Task<string?>> submit)
    {
        InitializeComponent();
        WindowTone.Attach(this);
        KeyNote.Text = SecretText.StoredNote;
        KeyCaption.Text = SecretText.KeyCaption(source);

        // Nie höher als der Bildschirm: darüber rollen die Felder, die Knöpfe bleiben stehen.
        MaxHeight = SystemParameters.WorkArea.Height - 24;
        _source = source;
        _submit = submit;

        if (source is null)
        {
            KindList.ItemsSource = SourceText.Kinds;
            KindList.SelectedIndex = 0;
            ApplyKind(null, SourceText.Kinds[0]);
        }
        else
        {
            Title = "Quelle bearbeiten";
            OkButton.Content = "Übernehmen";
            KindList.Visibility = Visibility.Collapsed;
            KindText.Visibility = Visibility.Visible;
            KindText.Text = SourceText.KindName(source.Kind);
            NameBox.Text = source.Name;
            EndpointBox.Text = source.Endpoint;
            ProgramBox.Text = source.Program ?? string.Empty;
            ArgumentsBox.Text = SourceText.ArgumentsText(source.Arguments);
            if (source.Kind == SourceRules.CompatibleKind)
            {
                BasePathBox.Text = source.BasePath ?? SourceRules.DefaultBasePath;
                AnthropicBox.IsChecked = source.Apis.Contains(SourceApis.Anthropic);
                ChatBox.IsChecked = source.Apis.Contains(SourceApis.OpenAiChat);
                ResponsesBox.IsChecked = source.Apis.Contains(SourceApis.OpenAiResponses);
                ToolCallsBox.IsChecked = source.ToolCalls;
                KeyVariableBox.Text = source.KeyVariable ?? string.Empty;

                // Eingeklappt, solange die Variable nicht das ist, was gerade gilt.
                VariableFold.IsExpanded = source.Key == SourceKeyOrigin.Variable;
            }

            var free = SourceText.Actions(source).CanChangeStart;
            EndpointBox.IsEnabled = ProgramBox.IsEnabled = ArgumentsBox.IsEnabled = BrowseButton.IsEnabled = free;
            BasePathBox.IsEnabled = free;
            ManagedNote.Visibility = free ? Visibility.Collapsed : Visibility.Visible;
        }

        _ready = true;
        Update();
        Loaded += (_, _) =>
        {
            NameBox.Focus();
            NameBox.SelectAll();
        };
    }

    private string Kind => _source?.Kind ?? (KindList.SelectedItem as SourceKindChoice)?.Id ?? string.Empty;

    private bool Compatible => Kind == SourceRules.CompatibleKind;

    /// <summary>true: die Adresse im Feld ist gültig und liegt im Netz; der Hub startet dort nichts (Vertrag 0008, Regel 20).</summary>
    private bool Network =>
        Compatible
        && SourceRules.NormalizeCompatibleEndpoint(EndpointBox.Text, out _) is { } endpoint
        && SourceRules.ScopeOf(endpoint) == SourceScopes.Network;

    private SourceDraft Draft
    {
        get
        {
            // Im Netz gibt es weder Programm noch Argumente; was dort noch im Feld steht, geht nicht mit.
            var start = !Network;
            var draft = new SourceDraft(
                Kind,
                NameBox.Text.Trim(),
                EndpointBox.Text.Trim(),
                start && !string.IsNullOrWhiteSpace(ProgramBox.Text) ? ProgramBox.Text.Trim().Trim('"') : null,
                start ? SourceText.ParseArguments(ArgumentsBox.Text) : []);
            return !Compatible
                ? draft
                : draft with
                {
                    BasePath = BasePathBox.Text.Trim().Length == 0 ? null : BasePathBox.Text.Trim(),
                    KeyVariable = KeyVariableBox.Text.Trim().Length == 0 ? null : KeyVariableBox.Text.Trim(),
                    Apis = [.. SourceText.Apis.Where(Speaks)],
                    ToolCalls = ToolCallsBox.IsChecked == true,
                };
        }
    }

    /// <summary>
    /// Was am Schlüssel geschehen soll. Ein neu eingegebener ersetzt den gespeicherten; „entfernen" gilt nur,
    /// wenn kein neuer dasteht. Bei den anderen Arten gibt es keinen Schlüssel.
    /// </summary>
    private SourceKeyEdit KeyEdit => !Compatible ? SourceKeyEdit.None
        : KeyBox.Password.Length > 0 ? new SourceKeyEdit(KeyBox.Password, Clear: false)
        : new SourceKeyEdit(null, _clearKey);

    private bool Speaks(string api) => api switch
    {
        SourceApis.Anthropic => AnthropicBox.IsChecked == true,
        SourceApis.OpenAiChat => ChatBox.IsChecked == true,
        _ => ResponsesBox.IsChecked == true,
    };

    private void OnKindChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!_ready || KindList.SelectedItem is not SourceKindChoice kind)
        {
            return;
        }

        ApplyKind(e.RemovedItems.Count > 0 ? e.RemovedItems[0] as SourceKindChoice : null, kind);
        Update();
    }

    /// <summary>Belegt Name und Adresse mit dem Üblichen der Art vor, solange der Nutzer dort nichts Eigenes stehen hat.</summary>
    private void ApplyKind(SourceKindChoice? before, SourceKindChoice kind)
    {
        if (NameBox.Text.Length == 0 || NameBox.Text == before?.Name)
        {
            NameBox.Text = kind.Name;
        }

        if (EndpointBox.Text.Length == 0 || EndpointBox.Text == before?.DefaultEndpoint)
        {
            EndpointBox.Text = kind.DefaultEndpoint;
        }
    }

    private void OnChanged(object sender, RoutedEventArgs e)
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

        // Was die Art „kompatibel" dazubringt, steht nur bei ihr da; Programm und Argumente nur, wo der Hub starten kann.
        var network = Network;
        CompatibleFields.Visibility = Compatible ? Visibility.Visible : Visibility.Collapsed;
        StartFields.Visibility = network ? Visibility.Collapsed : Visibility.Visible;
        NetworkNote.Visibility = network ? Visibility.Visible : Visibility.Collapsed;
        EndpointCaption.Text = Compatible
            ? "Adresse ohne Pfad (dieser Rechner mit http, im Netz mit https)"
            : "Adresse (nur dieser Rechner, mit Port)";

        // Der Stand des Schlüssels: was der Dienst zuletzt sagte, oder was dieser Dialog gleich daran ändert.
        var stored = SecretText.HasStoredKey(_source);
        var replaces = KeyBox.Password.Length > 0;
        KeyStateText.Text = SecretText.DialogKeyState(_source, replaces, _clearKey);
        ClearKeyButton.Visibility = stored && !replaces ? Visibility.Visible : Visibility.Collapsed;
        ClearKeyButton.Content = _clearKey ? "Doch behalten" : "Schlüssel entfernen";

        var problem = SourceText.Problem(Draft) ?? (Compatible ? SecretText.KeyProblem(KeyBox.Password) : null);
        var shown = _refused ?? (Touched() ? problem : null);
        ProblemText.Text = shown ?? string.Empty;
        ProblemText.Visibility = shown is null ? Visibility.Collapsed : Visibility.Visible;
        OkButton.IsEnabled = problem is null && !_sending;
    }

    /// <summary>Ein leeres Formular mahnt noch nichts an: erst wenn eine Adresse dasteht, wird sie auch geprüft.</summary>
    private bool Touched() => _source is not null || EndpointBox.Text.Trim().Length > 0;

    /// <summary>„Schlüssel entfernen": gilt erst mit „Übernehmen"; bis dahin lässt es sich zurücknehmen.</summary>
    private void OnClearKey(object sender, RoutedEventArgs e)
    {
        _clearKey = !_clearKey;
        _refused = null;
        Update();
    }

    private void OnBrowse(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog
        {
            Title = "Programm der Quelle wählen",
            Filter = "Programme (*.exe;*.cmd;*.bat)|*.exe;*.cmd;*.bat|Alle Dateien (*.*)|*.*",
            CheckFileExists = true,
        };
        var current = ProgramBox.Text.Trim().Trim('"');
        if (current.Length > 0 && Path.GetDirectoryName(current) is { Length: > 0 } folder && Directory.Exists(folder))
        {
            dialog.InitialDirectory = folder;
        }

        if (dialog.ShowDialog(this) == true)
        {
            ProgramBox.Text = dialog.FileName;
        }
    }

    private async void OnOk(object sender, RoutedEventArgs e)
    {
        var draft = Draft;
        var key = KeyEdit;
        if (_sending || SourceText.Problem(draft) is not null || SecretText.KeyProblem(key.Key) is not null)
        {
            return;
        }

        _sending = true;
        Update();
        try
        {
            _refused = await _submit(draft, key);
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
