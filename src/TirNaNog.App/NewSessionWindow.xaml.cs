using System.IO;
using System.Windows;
using Microsoft.Win32;
using TirNaNog.App.Model;
using TirNaNog.Core;
using TirNaNog.Protocol;

namespace TirNaNog.App;

/// <summary>Ein Profil in der Auswahl; nicht startbare stehen mit ihrem Grund da, lassen sich aber nicht wählen.</summary>
public sealed record ProfileChoice(string Id, string Name, string Note, bool Startable)
{
    /// <summary>Wie ein Vorleseprogramm die Zeile nennt.</summary>
    public string Spoken => $"{Name}, {Note}";

    /// <summary>Die Marke rechts in der Zeile: worüber das Profil läuft. Leer bei einem nicht startbaren.</summary>
    public string? Chip { get; init; }

    public System.Windows.Media.Brush? ChipText { get; init; }

    public System.Windows.Media.Brush? ChipBorder { get; init; }

    public bool HasChip => Chip is not null;
}

/// <summary>Das Projekt, in dem die Sitzung starten soll, und wo darin.</summary>
/// <param name="WorktreePath">Ein vorhandener Worktree; null für den Hauptordner oder einen neuen.</param>
/// <param name="WorktreeLabel">Wie der vorhandene Worktree heißt, etwa sein Zweig.</param>
/// <param name="NewWorktree">Die Wahl „eigener Worktree" ist vorbelegt.</param>
public sealed record ProjectPlace(Project Project, string? WorktreePath, string? WorktreeLabel, bool NewWorktree);

/// <summary>
/// Der Dialog für session.create: welches Profil, unter welchem Titel, und wo – in einem Ordner nach Wahl
/// oder in einem Projekt (Hauptordner, vorhandener oder neuer Worktree).
/// </summary>
public partial class NewSessionWindow : Window
{
    private readonly ProjectPlace? _place;

    /// <param name="preferred">Das Profil, das vorbelegt sein soll, wenn es startbar ist; sonst das erste startbare.</param>
    public NewSessionWindow(IReadOnlyList<Profile> profiles, string folder, ProjectPlace? place = null, string? preferred = null)
    {
        InitializeComponent();
        WindowTone.Attach(this);
        _place = place;
        var choices = profiles
            .Select(p => new ProfileChoice(
                p.Id,
                p.Name,
                p.Startable
                    ? p.Billing switch
                    {
                        Billing.Subscription => "läuft über dein Abo",
                        Billing.Remote => "läuft über die Quelle ins Netz",
                        _ => "läuft lokal",
                    }
                    : p.Reason ?? "nicht startbar",
                p.Startable)
            {
                Chip = p.Startable
                    ? p.Billing switch
                    {
                        Billing.Subscription => "Abo",
                        Billing.Remote => "Netz",
                        _ => "lokal",
                    }
                    : null,
                ChipText = (System.Windows.Media.Brush)FindResource($"Chip.{ProfileText.BillingKey(p.Billing)}.Text"),
                ChipBorder = (System.Windows.Media.Brush)FindResource($"Chip.{ProfileText.BillingKey(p.Billing)}.Border"),
            })
            .ToList();
        ProfileList.ItemsSource = choices;
        ProfileList.SelectedItem = choices.FirstOrDefault(c => c.Startable && c.Id == preferred)
            ?? choices.FirstOrDefault(c => c.Startable);
        FolderBox.Text = folder;

        // Mit eigenen Profilen ist die Liste länger als ihr Platz; das gewählte soll zu sehen sein.
        Loaded += (_, _) =>
        {
            if (ProfileList.SelectedItem is { } chosen)
            {
                ProfileList.ScrollIntoView(chosen);
            }
        };

        if (place is not null)
        {
            FolderPanel.Visibility = Visibility.Collapsed;
            ProjectPanel.Visibility = Visibility.Visible;
            ProjectNameText.Text = place.Project.Name;
            var canBranch = place.WorktreePath is null && place.Project.Git is not null;
            WorktreeCheck.Visibility = canBranch ? Visibility.Visible : Visibility.Collapsed;
            WorktreeCheck.IsChecked = canBranch && place.NewWorktree;
        }

        Update();
    }

    public string? ProfileId { get; private set; }

    /// <summary>Der Ordner der Sitzung; leer, wenn ein Projekt ihn bestimmt.</summary>
    public string Folder { get; private set; } = string.Empty;

    public string? SessionTitle { get; private set; }

    /// <summary>Das Projekt der Sitzung; null bei einem Ordner nach Wahl.</summary>
    public string? ProjectId { get; private set; }

    /// <summary>Der gewählte Worktree: ein vorhandener, ein neuer, oder null für den Hauptordner.</summary>
    public WorktreeChoice? Worktree { get; private set; }

    private bool WantsWorktree => WorktreeCheck.IsChecked == true;

    private void OnChanged(object sender, RoutedEventArgs e) => Update();

    private void Update()
    {
        // Die Felder melden sich schon, während das Fenster noch aufgebaut wird.
        if (StartButton is null || FolderBox is null || TitleBox is null || WorktreePreview is null)
        {
            return;
        }

        var profile = ProfileList.SelectedItem is ProfileChoice { Startable: true };
        if (_place is null)
        {
            StartButton.IsEnabled = profile && Directory.Exists(FolderBox.Text.Trim());
            return;
        }

        StartButton.IsEnabled = profile && _place.Project.Exists;
        WorktreePanel.Visibility = WantsWorktree ? Visibility.Visible : Visibility.Collapsed;
        PlaceText.Text = _place.WorktreePath is { } existing
            ? $"im Worktree {_place.WorktreeLabel ?? existing}: {existing}"
            : WantsWorktree ? $"Der Hauptordner {_place.Project.Path} bleibt unberührt."
            : $"im Hauptordner {_place.Project.Path}";
        if (WantsWorktree)
        {
            WorktreePreview.Text = Preview(_place.Project, WorktreeBox.Text, TitleBox.Text);
        }
    }

    /// <summary>Was entsteht, bevor es entsteht: Zweig und Ordner des neuen Worktrees (Regeln 7 und 8).</summary>
    private static string Preview(Project project, string name, string title)
    {
        var now = DateTimeOffset.Now;
        var chosen = WorktreeNames.Choose(name, title, now, "0000");
        if (chosen == WorktreeNames.Choose(null, null, now, "0000"))
        {
            return "Ohne Namen und Titel heißt er nach Datum und Sitzung, etwa " + chosen[..^4] + "ab12.";
        }

        var root = project.WorktreeRoot ?? project.Path.TrimEnd('\\', '/') + ".worktrees";
        return $"Zweig {WorktreeNames.Branch(chosen)} · Ordner {Path.Combine(root, chosen)}";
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
        SessionTitle = string.IsNullOrWhiteSpace(TitleBox.Text) ? null : TitleBox.Text.Trim();
        if (_place is null)
        {
            Folder = Path.GetFullPath(FolderBox.Text.Trim());
        }
        else
        {
            ProjectId = _place.Project.Id;
            Worktree = _place.WorktreePath is { } existing ? new WorktreeChoice(Path: existing)
                : WantsWorktree ? new WorktreeChoice(string.IsNullOrWhiteSpace(WorktreeBox.Text) ? null : WorktreeBox.Text.Trim())
                : null;
        }

        DialogResult = true;
    }
}
