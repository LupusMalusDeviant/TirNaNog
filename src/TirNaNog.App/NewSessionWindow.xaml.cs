using System.IO;
using System.Windows;
using Microsoft.Win32;
using TirNaNog.Core;

namespace TirNaNog.App;

/// <summary>Ein Profil in der Auswahl; nicht startbare stehen mit ihrem Grund da, lassen sich aber nicht wählen.</summary>
public sealed record ProfileChoice(string Id, string Name, string Note, bool Startable)
{
    /// <summary>Wie ein Vorleseprogramm die Zeile nennt.</summary>
    public string Spoken => $"{Name}, {Note}";
}

/// <summary>Der Dialog für session.create: welches Profil, in welchem Ordner, unter welchem Titel.</summary>
public partial class NewSessionWindow : Window
{
    public NewSessionWindow(IReadOnlyList<Profile> profiles, string folder)
    {
        InitializeComponent();
        var choices = profiles
            .Select(p => new ProfileChoice(
                p.Id,
                p.Name,
                p.Startable ? (p.Billing == Billing.Subscription ? "läuft über dein Abo" : "läuft lokal") : p.Reason ?? "nicht startbar",
                p.Startable))
            .ToList();
        ProfileList.ItemsSource = choices;
        ProfileList.SelectedItem = choices.FirstOrDefault(c => c.Startable);
        FolderBox.Text = folder;
    }

    public string? ProfileId { get; private set; }

    public string Folder { get; private set; } = string.Empty;

    public string? SessionTitle { get; private set; }

    private void OnChanged(object sender, RoutedEventArgs e)
    {
        if (StartButton is null || FolderBox is null)
        {
            return;
        }

        StartButton.IsEnabled = ProfileList.SelectedItem is ProfileChoice { Startable: true } && Directory.Exists(FolderBox.Text.Trim());
    }

    private void OnBrowse(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFolderDialog { Title = "Ordner für die Sitzung" };
        if (Directory.Exists(FolderBox.Text.Trim()))
        {
            dialog.InitialDirectory = FolderBox.Text.Trim();
        }

        if (dialog.ShowDialog(this) == true)
        {
            FolderBox.Text = dialog.FolderName;
        }
    }

    private void OnStart(object sender, RoutedEventArgs e)
    {
        if (ProfileList.SelectedItem is not ProfileChoice { Startable: true } choice)
        {
            return;
        }

        ProfileId = choice.Id;
        Folder = Path.GetFullPath(FolderBox.Text.Trim());
        SessionTitle = string.IsNullOrWhiteSpace(TitleBox.Text) ? null : TitleBox.Text.Trim();
        DialogResult = true;
    }
}
