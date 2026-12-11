using System.Windows;

namespace TirNaNog.App;

/// <summary>Fragt nach einer Zeile Text, etwa dem neuen Namen eines Projekts. Leer lässt sich nicht übernehmen.</summary>
public partial class TextPromptWindow : Window
{
    public TextPromptWindow(string title, string label, string value)
    {
        InitializeComponent();
        WindowTone.Attach(this);
        Title = title;
        LabelText.Text = label;
        ValueBox.Text = value;
        ValueBox.SelectAll();
        Loaded += (_, _) => ValueBox.Focus();
    }

    /// <summary>Der eingegebene Text ohne Leerraum am Rand.</summary>
    public string Value { get; private set; } = string.Empty;

    private void OnChanged(object sender, RoutedEventArgs e)
    {
        if (OkButton is not null)
        {
            OkButton.IsEnabled = !string.IsNullOrWhiteSpace(ValueBox.Text);
        }
    }

    private void OnOk(object sender, RoutedEventArgs e)
    {
        Value = ValueBox.Text.Trim();
        DialogResult = true;
    }
}
