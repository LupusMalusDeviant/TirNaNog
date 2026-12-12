using System.Collections.ObjectModel;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using TirNaNog.App.Model;
using TirNaNog.Core;
using TirNaNog.Protocol;

namespace TirNaNog.App;

/// <summary>Eine Zeile der Tabelle der Skills.</summary>
public sealed record SkillRow(
    string Name,
    string State,
    Brush PillText,
    Brush PillBack,
    string Action,
    string Note,
    Brush NoteBrush,
    bool CanForce,
    bool CanExclude,
    bool Excluded,
    string Spoken)
{
    public string ExcludeLabel => Excluded ? "Wieder aufnehmen" : "Ausnehmen";

    public string ExcludeTip => Excluded
        ? "Nimmt den Skill wieder in den Abgleich."
        : "Gleicht diesen Skill nicht ab. War er schon gelegt, entfernt ihn das nächste Schreiben.";
}

/// <summary>Eine CLI im MCP-Teil.</summary>
/// <param name="Ready">Der Dienst ist da und nicht beschäftigt: die Knöpfe der Zeile lassen sich drücken.</param>
public sealed record McpRow(
    string HarnessId,
    string Name,
    string State,
    Brush PillText,
    Brush PillBack,
    string Others,
    string Note,
    string? Command,
    bool ByHand,
    string? ApplyText,
    bool CanRemove,
    bool Ready,
    string Spoken)
{
    public bool HasCommand => Command is not null;

    public bool CanApply => ApplyText is not null;

    public string OthersText => Others == "–" ? "–" : $"andere: {Others}";

    public string OthersTip => Others == "–"
        ? "Diese CLI hat keinen anderen MCP-Eintrag."
        : $"Andere MCP-Einträge dieser CLI, die der Hub nicht anfasst: {Others}";

    public string Caption => ByHand
        ? $"Selbst auszuführen – {McpRules.TokenPlaceholder} durch den Token ersetzen:"
        : "Führt der Hub nach deinem Ja aus:";
}

/// <summary>
/// Die Ansicht „Abgleich" (gewählte Variante A): eine Tabelle der Skills mit Stand, Aktion und Hinweisen,
/// Filter darüber, die Plan-Leiste darunter – und darunter der MCP-Eintrag je CLI. Alles läuft über das
/// Protokoll des Dienstes (Vertrag 0006); die Ansicht selbst liest und schreibt keine Datei und startet
/// keinen Befehl. Gelesen wird, wenn die Ansicht aufgeht und auf „Neu lesen" – nicht im Takt (Regeln 6 und
/// 18); die CLIs fragt nur „Neu lesen" im MCP-Teil und der Schritt vor einer Rückfrage. Geschrieben wird nur
/// nach einer Rückfrage, die sagt, was geschrieben oder ausgeführt wird (Regeln 7 und 19).
/// </summary>
public partial class SyncPane : UserControl
{
    private readonly ObservableCollection<SkillRow> _rows = [];
    private readonly SyncBoard _board = new();
    private readonly ObservableCollection<McpRow> _mcpRows = [];
    private readonly McpBoard _mcp = new();
    private string? _mcpSelected;
    private string? _mcpNote;
    private int _mcpRound;
    private HubClient? _client;
    private SkillFilter _filter = SkillFilter.All;
    private string? _selected;
    private int _loadRound;
    private bool _syncing;
    private bool _busy;

    public SyncPane()
    {
        InitializeComponent();
        SkillList.ItemsSource = _rows;
        McpList.ItemsSource = _mcpRows;
        IsVisibleChanged += (_, _) =>
        {
            if (IsVisible)
            {
                _ = ReloadAsync();
            }
        };
        Render();
    }

    /// <summary>Ein Aufruf an den Dienst ist gescheitert; das Fenster zeigt den Grund.</summary>
    public event EventHandler<string>? Failed;

    /// <summary>Die Verbindung zum Dienst; null, solange keine steht.</summary>
    public void Bind(HubClient? client)
    {
        _client = client;
        _busy = false;
        if (client is null)
        {
            _board.Clear();
            _mcp.Clear();
            _mcpNote = null;
        }
        else if (IsVisible)
        {
            _ = ReloadAsync();
        }

        Render();
    }

    /// <summary>Der Dienst meldet einen neuen Stand: nach einem Schreiben oder Ausnehmen, auch von der Befehlszeile aus.</summary>
    public void Apply(SkillReport report)
    {
        // Eine Antwort, die noch unterwegs ist, wäre älter als diese Mitteilung.
        _loadRound++;
        _board.Replace(report);
        Render();
    }

    /// <summary>Wie die CLIs heißen; der MCP-Teil nennt sie beim Namen statt bei ihrer Kennung.</summary>
    public void Names(IReadOnlyDictionary<string, string> names)
    {
        _mcp.Replace(_mcp.Report, names);
        Render();
    }

    /// <summary>Der Dienst meldet einen neuen Stand des MCP-Eintrags, auch von der Befehlszeile aus.</summary>
    public void ApplyMcp(McpReport report)
    {
        _mcpRound++;
        _mcp.Replace(report);
        Render();
    }

    private async Task ReloadAsync()
    {
        if (_client is not { } client)
        {
            return;
        }

        var round = ++_loadRound;
        var mcpRound = ++_mcpRound;
        try
        {
            var report = await client.SkillsStatusAsync(CancellationToken.None);
            if (round == _loadRound && ReferenceEquals(client, _client))
            {
                _board.Replace(report);
                Render();
            }

            // Der zuletzt gelesene Stand; das fragt keine CLI (Regel 18).
            var mcp = await client.McpAsync(CancellationToken.None);
            if (mcpRound == _mcpRound && ReferenceEquals(client, _client))
            {
                _mcp.Replace(mcp);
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

    /// <summary>Ein Aufruf, der den Stand ändert. Währenddessen ruht die Ansicht, danach zeigt sie die Antwort.</summary>
    private async Task RunAsync(Func<HubClient, Task<SkillReport>> call)
    {
        if (_client is not { } client || _busy)
        {
            return;
        }

        _busy = true;
        Render();
        try
        {
            var report = await call(client);
            _loadRound++;
            _board.Replace(report);
            if (report.Entries.FirstOrDefault(entry => entry.Problem is not null && entry.State != SkillState.Invalid) is { } failed)
            {
                Failed?.Invoke(this, $"{failed.Name}: {failed.Problem}");
            }
        }
        catch (RpcException e) when (e.Code == ErrorCodes.PlanStale)
        {
            Failed?.Invoke(this, "Quelle oder Ziel haben sich geändert, seit der Plan zu sehen war. Nichts wurde geschrieben; hier steht jetzt der neue Stand.");
            _busy = false;
            await ReloadAsync();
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
            Render();
        }
    }

    /// <summary>
    /// Ein Aufruf zum MCP-Eintrag. Währenddessen ruht die Ansicht, danach zeigt sie die Antwort.
    /// </summary>
    /// <returns>true, wenn der Dienst geantwortet hat.</returns>
    private async Task<bool> RunMcpAsync(Func<HubClient, Task<McpReport>> call)
    {
        if (_client is not { } client || _busy)
        {
            return false;
        }

        _busy = true;
        _mcpNote = null;
        Render();
        try
        {
            var report = await call(client);
            _mcpRound++;
            _mcp.Replace(report);
            return true;
        }
        catch (RpcException e)
        {
            Failed?.Invoke(this, e.Message);
            try
            {
                // Ein gescheiterter Befehl kann den Stand trotzdem geändert haben; gezeigt wird, was der Dienst weiß.
                _mcpRound++;
                _mcp.Replace(await client.McpAsync(CancellationToken.None));
            }
            catch (Exception inner) when (inner is RpcException or IOException)
            {
                // Der alte Stand bleibt stehen.
            }

            return false;
        }
        catch (IOException)
        {
            // Die Verbindung ist weg; das Fenster meldet es.
            return false;
        }
        finally
        {
            _busy = false;
            Render();
        }
    }

    private void RenderMcp()
    {
        var lines = _mcp.Lines();
        _mcpSelected = _mcp.Selection(_mcpSelected);
        _syncing = true;
        try
        {
            _mcpRows.Clear();
            foreach (var line in lines)
            {
                _mcpRows.Add(new McpRow(
                    line.HarnessId,
                    line.Name,
                    line.State,
                    (Brush)FindResource($"Pill.{line.Tone}.Text"),
                    (Brush)FindResource($"Pill.{line.Tone}.Back"),
                    line.Others,
                    line.Note,
                    line.Command,
                    line.ByHand,
                    line.ApplyText,
                    line.CanRemove,
                    Ready,
                    line.Spoken));
            }

            McpList.SelectedItem = _mcpRows.FirstOrDefault(row => row.HarnessId == _mcpSelected);
        }
        finally
        {
            _syncing = false;
        }

        McpTargetText.Text = _client is null ? "Der Dienst ist nicht verbunden."
            : _mcp.Report is null ? "Der Stand wird gelesen …"
            : _mcp.TargetText();
        var summary = _busy ? "Der Dienst arbeitet …" : _mcp.Summary();
        McpSummaryText.Text = _mcpNote is null ? summary : summary.Length == 0 ? _mcpNote : $"{summary} · {_mcpNote}";
        McpSummaryText.Visibility = McpSummaryText.Text.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
        McpList.Visibility = lines.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
        McpReloadButton.IsEnabled = Ready && _mcp.CanCheck;
        McpReloadButton.ToolTip = _mcp.CanCheck
            ? "Fragt die CLIs nach ihren MCP-Einträgen. Geändert wird dabei nichts."
            : "Erst den Eintrag festlegen: tirnanog mcp set <url>";
    }

    private void Render()
    {
        RenderMcp();
        var lines = _board.Lines(_filter);
        _selected = _board.Selection(_selected, _filter);
        _syncing = true;
        try
        {
            var chips = _board.Chips();
            AllChip.Content = chips[0].Text;
            WriteChip.Content = chips[1].Text;
            ConflictChip.Content = chips[2].Text;
            ExcludedChip.Content = chips[3].Text;

            _rows.Clear();
            var muted = (Brush)FindResource("MutedBrush");
            var failed = (Brush)FindResource("Pill.Failed.Text");
            foreach (var line in lines)
            {
                _rows.Add(new SkillRow(
                    line.Name,
                    line.State,
                    (Brush)FindResource($"Pill.{line.Tone}.Text"),
                    (Brush)FindResource($"Pill.{line.Tone}.Back"),
                    line.Action,
                    line.Note,
                    line.NoteIsProblem ? failed : muted,
                    line.CanForce && Ready,
                    line.CanExclude && Ready,
                    line.Excluded,
                    line.Spoken));
            }

            SkillList.SelectedItem = _rows.FirstOrDefault(row => row.Name == _selected);
        }
        finally
        {
            _syncing = false;
        }

        WhereText.Text = _board.Where();
        ReadersText.Text = _board.Readers();
        WhereText.Visibility = ReadersText.Visibility = _board.Report is null ? Visibility.Collapsed : Visibility.Visible;
        ProblemText.Text = _board.Report?.Problem ?? string.Empty;
        ProblemText.Visibility = _board.Report?.Problem is null ? Visibility.Collapsed : Visibility.Visible;

        EmptyText.Text = Empty(lines.Count);
        EmptyText.Visibility = lines.Count == 0 ? Visibility.Visible : Visibility.Collapsed;

        PlanText.Text = _busy ? "Der Dienst arbeitet …" : _board.PlanText();
        ReloadButton.IsEnabled = Ready;
        WriteButton.IsEnabled = Ready && _board.CanWrite;
        WriteButton.ToolTip = _board.CanWrite
            ? "Zeigt, was geschrieben wird, und schreibt nach deinem Ja."
            : "Es gibt gerade nichts zu schreiben.";
    }

    /// <summary>Der Dienst ist da und nicht beschäftigt.</summary>
    private bool Ready => _client is not null && !_busy;

    private string Empty(int shown)
    {
        if (shown > 0)
        {
            return string.Empty;
        }

        if (_client is null)
        {
            return "Der Dienst ist nicht verbunden.";
        }

        if (_board.Report is not { } report)
        {
            return "Der Stand wird gelesen …";
        }

        if (report.Problem is not null)
        {
            return string.Empty;
        }

        return report.Entries.Count == 0
            ? "In der Quelle liegt kein Skill: kein Ordner dort hat eine SKILL.md."
            : "Kein Skill in dieser Auswahl.";
    }

    private void OnFilter(object sender, RoutedEventArgs e)
    {
        // Das erste „Checked" kommt, während die Ansicht noch aufgebaut wird.
        if (ExcludedChip is null || SkillList is null)
        {
            return;
        }

        _filter = WriteChip.IsChecked == true ? SkillFilter.ToWrite
            : ConflictChip.IsChecked == true ? SkillFilter.Conflicts
            : ExcludedChip.IsChecked == true ? SkillFilter.Excluded
            : SkillFilter.All;
        Render();
    }

    private void OnSelection(object sender, SelectionChangedEventArgs e)
    {
        if (!_syncing && SkillList.SelectedItem is SkillRow row)
        {
            _selected = row.Name;
        }
    }

    private void OnReload(object sender, RoutedEventArgs e) => _ = ReloadAsync();

    private void OnMcpSelection(object sender, SelectionChangedEventArgs e)
    {
        if (!_syncing && McpList.SelectedItem is McpRow row)
        {
            _mcpSelected = row.HarnessId;
        }
    }

    private void OnMcpReload(object sender, RoutedEventArgs e) =>
        _ = RunMcpAsync(client => client.CheckMcpAsync(null, CancellationToken.None));

    private void OnMcpApply(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is McpRow row)
        {
            _ = ApplyMcpAsync(row);
        }
    }

    /// <summary>
    /// Liest die CLI neu, zeigt die Befehlszeile und lässt sie nur auf ein Ja ausführen (Regel 19). Was die
    /// Rückfrage zeigt, ist der Stand von eben, nicht der von vorhin.
    /// </summary>
    private async Task ApplyMcpAsync(McpRow row)
    {
        if (!await RunMcpAsync(client => client.CheckMcpAsync(row.HarnessId, CancellationToken.None)))
        {
            return;
        }

        if (_mcp.AskApply(row.HarnessId) is not { } ask)
        {
            _mcpNote = $"In {row.Name} gibt es nichts mehr einzutragen.";
            Render();
            return;
        }

        if (Confirm(ask))
        {
            await RunMcpAsync(client => client.ApplyMcpAsync(ask.HarnessId, ask.Command, ask.Replace, CancellationToken.None));
        }
    }

    private void OnMcpRemove(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is McpRow row && _mcp.AskRemove(row.HarnessId) is { } ask && Confirm(ask))
        {
            _ = RunMcpAsync(client => client.RemoveMcpAsync(ask.HarnessId, ask.Entry, CancellationToken.None));
        }
    }

    private void OnMcpCopy(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is not McpRow { Command: { } command } row)
        {
            return;
        }

        try
        {
            Clipboard.SetText(command);
            _mcpNote = $"Befehl für {row.Name} kopiert.";
            Render();
        }
        catch (ExternalException)
        {
            Failed?.Invoke(this, "Die Zwischenablage ist gerade belegt. Bitte noch einmal.");
        }
    }

    private bool Confirm(McpAsk ask) =>
        MessageBox.Show(
            Window.GetWindow(this)!, ask.Text, ask.Title, MessageBoxButton.OKCancel, MessageBoxImage.Question, MessageBoxResult.Cancel)
        == MessageBoxResult.OK;

    private void OnWrite(object sender, RoutedEventArgs e)
    {
        if (_board.AskWrite() is { } ask)
        {
            _ = AskAsync(ask);
        }
    }

    private void OnForce(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is SkillRow row && _board.AskForce(row.Name) is { } ask)
        {
            _ = AskAsync(ask);
        }
    }

    private void OnExclude(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is SkillRow row)
        {
            _ = RunAsync(client => client.ExcludeSkillAsync(row.Name, !row.Excluded, CancellationToken.None));
        }
    }

    /// <summary>Zeigt, was geschrieben wird, und schreibt nur auf ein Ja – mit der Prüfsumme genau dieses Plans.</summary>
    private Task AskAsync(SkillAsk ask)
    {
        var answer = MessageBox.Show(
            Window.GetWindow(this)!, ask.Text, ask.Title, MessageBoxButton.OKCancel, MessageBoxImage.Question, MessageBoxResult.Cancel);
        return answer == MessageBoxResult.OK
            ? RunAsync(client => client.ApplySkillsAsync(ask.PlanId, ask.Only, ask.Force, CancellationToken.None))
            : Task.CompletedTask;
    }
}
