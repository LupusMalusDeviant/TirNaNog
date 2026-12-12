using System.Windows;
using System.Windows.Automation;
using TirNaNog.App.Model;
using TirNaNog.Core;

namespace TirNaNog.App;

/// <summary>
/// Fragt nach dem Passwort des Schlüsselspeichers: zum Aufschließen eines, zum Anlegen das neue zweimal, zum
/// Ändern dazu das bisherige (Vertrag 0009, „Oberfläche"). Der Dialog bleibt offen, wenn der Dienst die
/// Eingabe ablehnt, und zeigt dessen Grund. Was eingegeben wurde, zeigt er nie.
/// </summary>
public partial class SecretPromptWindow : Window
{
    private readonly SecretPrompt _prompt;
    private readonly Func<string, string?, Task<string?>> _submit;
    private string? _refused;
    private bool _sending;

    /// <param name="submit">
    /// Schickt das Passwort (und beim Ändern das bisherige) zum Dienst; liefert dessen Grund, wenn er ablehnt, sonst null.
    /// </param>
    /// <param name="context">Wofür gerade aufgeschlossen wird; steht vor dem ersten Satz.</param>
    public SecretPromptWindow(SecretPrompt prompt, Func<string, string?, Task<string?>> submit, string? context = null)
    {
        InitializeComponent();
        WindowTone.Attach(this);
        _prompt = prompt;
        _submit = submit;

        Title = SecretText.PromptTitle(prompt);
        OkButton.Content = SecretText.PromptAction(prompt);
        IntroText.Text = SecretText.PromptIntro(prompt, context);
        NoteText.Text = SecretText.PromptNote(prompt);
        PasswordCaption.Text = prompt == SecretPrompt.Unlock
            ? "Passwort"
            : $"Neues Passwort (mindestens {SecretRules.MinPasswordLength} Zeichen)";

        // Das Feld heißt für ein Vorleseprogramm wie seine Beschriftung, nicht in jedem Dialog „Passwort".
        AutomationProperties.SetName(PasswordField, prompt == SecretPrompt.Unlock ? "Passwort" : "Neues Passwort");
        if (prompt != SecretPrompt.Change)
        {
            CurrentCaption.Visibility = CurrentBox.Visibility = Visibility.Collapsed;
        }

        if (prompt == SecretPrompt.Unlock)
        {
            RepeatCaption.Visibility = RepeatBox.Visibility = Visibility.Collapsed;
        }

        Update();
        Loaded += (_, _) => (prompt == SecretPrompt.Change ? CurrentBox : PasswordField).Focus();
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
        if (OkButton is null || ProblemText is null)
        {
            return;
        }

        var shown = _refused ?? SecretText.PromptProblem(_prompt, PasswordField.Password, RepeatBox.Password);
        ProblemText.Text = shown ?? string.Empty;
        ProblemText.Visibility = shown is null ? Visibility.Collapsed : Visibility.Visible;
        OkButton.IsEnabled = !_sending
            && SecretText.PromptReady(_prompt, CurrentBox.Password, PasswordField.Password, RepeatBox.Password);
    }

    private async void OnOk(object sender, RoutedEventArgs e)
    {
        if (_sending || !SecretText.PromptReady(_prompt, CurrentBox.Password, PasswordField.Password, RepeatBox.Password))
        {
            return;
        }

        _sending = true;
        Update();
        try
        {
            _refused = await _submit(PasswordField.Password, _prompt == SecretPrompt.Change ? CurrentBox.Password : null);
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

        // Nach einem falschen Passwort tippt man es neu: das Feld ist gewählt, überschreiben genügt.
        var again = _prompt == SecretPrompt.Change ? CurrentBox : PasswordField;
        again.Focus();
        again.SelectAll();
    }
}
