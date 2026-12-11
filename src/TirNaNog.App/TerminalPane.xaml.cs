using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Microsoft.Web.WebView2.Core;
using TirNaNog.App.Model;
using TirNaNog.Core;
using TirNaNog.Protocol;

namespace TirNaNog.App;

/// <summary>
/// Ein Terminal in der Mitte des Fensters: zeigt die Ausgabe einer Sitzung in xterm.js und schickt, was der
/// Nutzer tippt, an ihren Datenkanal (Vertrag 0002, session.attach). Die Seite im WebView2 kommt aus dem
/// Ordner neben dem Programm; geladen wird nichts aus dem Netz (ADR 0003).
/// </summary>
public sealed partial class TerminalPane : UserControl, IDisposable
{
    private const string HostName = "tirnanog.example";

    private static readonly Lazy<Task<CoreWebView2Environment>> SharedEnvironment = new(() =>
        CoreWebView2Environment.CreateAsync(
            browserExecutableFolder: null,
            userDataFolder: Path.Combine(DataPaths.Root(), "webview")));

    private readonly TaskCompletionSource _ready = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly Queue<byte[]> _outgoing = new();
    private HubClient? _client;
    private Stream? _data;
    private CancellationTokenSource? _pump;
    private bool _initialized;
    private bool _sending;
    private int _generation;

    public TerminalPane()
    {
        InitializeComponent();
        // Derselbe Ton wie die Karte um das Terminal, damit beim Laden nichts aufblitzt.
        var back = (Color)FindResource("TerminalColor");
        Web.DefaultBackgroundColor = System.Drawing.Color.FromArgb(back.R, back.G, back.B);
    }

    /// <summary>Der Nutzer hat in dieses Terminal geklickt.</summary>
    public event EventHandler? Activated;

    /// <summary>Etwas ging schief, das der Nutzer wissen muss.</summary>
    public event EventHandler<string>? Failed;

    /// <summary>Die Sitzung, die dieses Terminal zeigt.</summary>
    public string? SessionId { get; private set; }

    /// <summary>Die Größe des Terminals in Zeichen; neue Sitzungen starten gleich damit.</summary>
    public int Cols { get; private set; } = 120;

    public int Rows { get; private set; } = 30;

    /// <summary>Hebt das Terminal hervor, in das die nächste gewählte Sitzung kommt.</summary>
    public void SetActive(bool active, bool show) =>
        Frame.BorderBrush = (Brush)FindResource(active && show ? "AccentBrush" : "BorderBrush");

    public void FocusTerminal()
    {
        Web.Focus();
        Post("""{"t":"focus"}""");
    }

    /// <summary>Zeigt eine Sitzung: Puffer des Dienstes, dann die laufende Ausgabe. Ohne Sitzung bleibt es leer.</summary>
    public async Task ShowAsync(HubClient? client, Session? session)
    {
        var generation = ++_generation;
        CloseChannel();
        SessionId = session?.Id;
        UpdateHeader(session);

        try
        {
            await _ready.Task;
        }
        catch (InvalidOperationException)
        {
            // WebView2 fehlt; das wurde schon gemeldet.
            return;
        }

        if (generation != _generation)
        {
            return;
        }

        if (session is null || client is null)
        {
            Notice("Keine Sitzung gewählt.");
            return;
        }

        // Eine beendete Verwaltungssitzung zeigt, was in ihrem Terminal stand (Vertrag 0008, Regel 13 und N57):
        // der Dienst liefert die Ausgabe und schließt den Kanal.
        if (StateMachine.IsFinal(session.State) && session.Maintenance is null)
        {
            Notice($"Diese Sitzung ist {Labels.StateWithDetail(session)}. Ihre Ausgabe hält der Dienst nur, solange sie läuft.");
            return;
        }

        Post("""{"t":"reset"}""");
        try
        {
            var attached = await client.AttachAsync(session.Id, Cols, Rows, CancellationToken.None);
            var data = await HubClient.OpenDataPipeAsync(attached.DataPipe, TimeSpan.FromSeconds(10), CancellationToken.None);
            if (generation != _generation)
            {
                await data.DisposeAsync();
                return;
            }

            _client = client;
            _data = data;
            _pump = new CancellationTokenSource();
            _ = PumpAsync(data, generation, _pump.Token);
        }
        catch (RpcException e)
        {
            Notice($"Die Sitzung lässt sich nicht anzeigen: {e.Message}");
        }
        catch (Exception e) when (e is IOException or TimeoutException)
        {
            Notice("Die Verbindung zum Dienst ist abgebrochen.");
        }
    }

    /// <summary>Der Zustand der gezeigten Sitzung hat sich geändert.</summary>
    public void Update(Session session)
    {
        if (session.Id == SessionId)
        {
            UpdateHeader(session);
        }
    }

    public void Dispose()
    {
        _generation++;
        CloseChannel();
        Web.Dispose();
    }

    private static string Json(string text) => JsonSerializer.Serialize(text);

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        if (_initialized)
        {
            return;
        }

        _initialized = true;
        try
        {
            await Web.EnsureCoreWebView2Async(await SharedEnvironment.Value);
            var core = Web.CoreWebView2;
            core.Settings.AreDefaultContextMenusEnabled = false;
            core.Settings.AreDevToolsEnabled = false;
            core.Settings.IsStatusBarEnabled = false;
            core.Settings.IsZoomControlEnabled = false;
            core.Settings.AreBrowserAcceleratorKeysEnabled = false;
            core.SetVirtualHostNameToFolderMapping(
                HostName, Path.Combine(AppContext.BaseDirectory, "web"), CoreWebView2HostResourceAccessKind.Deny);

            // Das Terminal bleibt auf seiner einen Seite: keine Verweise, keine neuen Fenster.
            core.NavigationStarting += (_, args) =>
                args.Cancel = !args.Uri.StartsWith($"https://{HostName}/", StringComparison.OrdinalIgnoreCase);
            core.NewWindowRequested += (_, args) => args.Handled = true;
            core.WebMessageReceived += OnWebMessage;
            core.Navigate($"https://{HostName}/terminal.html");
        }
        catch (Exception error) when (error is WebView2RuntimeNotFoundException or COMException or IOException or UnauthorizedAccessException)
        {
            _ready.TrySetException(new InvalidOperationException("WebView2 nicht verfügbar.", error));
            Failed?.Invoke(this, $"Das Terminal braucht die WebView2-Laufzeit von Microsoft Edge: {error.Message}");
        }
    }

    private void OnWebMessage(object? sender, CoreWebView2WebMessageReceivedEventArgs e)
    {
        using var message = JsonDocument.Parse(e.WebMessageAsJson);
        var root = message.RootElement;
        switch (root.GetProperty("t").GetString())
        {
            case "ready":
                Resized(root);
                _ready.TrySetResult();
                break;
            case "input":
                Send(Encoding.UTF8.GetBytes(root.GetProperty("d").GetString() ?? string.Empty));
                break;
            case "binary":
                // Mausberichte: jedes Zeichen ist ein Byte.
                Send([.. (root.GetProperty("d").GetString() ?? string.Empty).Select(c => (byte)c)]);
                break;
            case "resize":
                Resized(root);
                break;
            case "focused":
                Activated?.Invoke(this, EventArgs.Empty);
                break;
        }
    }

    private async void Resized(JsonElement size)
    {
        Cols = size.GetProperty("cols").GetInt32();
        Rows = size.GetProperty("rows").GetInt32();
        if (_client is null || _data is null || SessionId is not { } sessionId)
        {
            return;
        }

        try
        {
            await _client.ResizeAsync(sessionId, Cols, Rows, CancellationToken.None);
        }
        catch (Exception e) when (e is RpcException or IOException)
        {
            // Die Sitzung ist inzwischen beendet oder der Dienst weg; die Liste zeigt das.
        }
    }

    /// <summary>Schickt Eingabe an die Sitzung, in der Reihenfolge, in der sie getippt wurde.</summary>
    private async void Send(byte[] bytes)
    {
        _outgoing.Enqueue(bytes);
        if (_sending)
        {
            return;
        }

        _sending = true;
        try
        {
            while (_outgoing.TryDequeue(out var next))
            {
                if (_data is { } data)
                {
                    await data.WriteAsync(next);
                    await data.FlushAsync();
                }
            }
        }
        catch (Exception e) when (e is IOException or ObjectDisposedException)
        {
            _outgoing.Clear();
        }
        finally
        {
            _sending = false;
        }
    }

    private async Task PumpAsync(Stream data, int generation, CancellationToken cancellationToken)
    {
        var buffer = new byte[32 * 1024];
        try
        {
            while (true)
            {
                var read = await data.ReadAsync(buffer, cancellationToken);
                if (read == 0)
                {
                    break;
                }

                Web.CoreWebView2.PostWebMessageAsString(Convert.ToBase64String(buffer, 0, read));
            }
        }
        catch (Exception e) when (e is IOException or OperationCanceledException or ObjectDisposedException)
        {
            // Kanal geschlossen: von uns beim Wechsel der Sitzung, oder vom Dienst.
        }

        if (generation == _generation && !cancellationToken.IsCancellationRequested)
        {
            // Der Dienst hat den Kanal beendet: die Sitzung ist zu Ende.
            var note = Encoding.UTF8.GetBytes("\r\n\u001b[2m[Die Sitzung ist beendet.]\u001b[0m\r\n");
            Web.CoreWebView2.PostWebMessageAsString(Convert.ToBase64String(note));
        }
    }

    private void CloseChannel()
    {
        _pump?.Cancel();
        _pump?.Dispose();
        _pump = null;

        // Das Schließen genügt als Abmeldung: der Dienst räumt den Kanal weg, sobald unsere Seite zu ist.
        _data?.Dispose();
        _data = null;
        _client = null;
        _outgoing.Clear();
    }

    private void UpdateHeader(Session? session)
    {
        if (session is null)
        {
            TitleText.Text = "Keine Sitzung";
            FolderText.Text = string.Empty;
            Pill.Visibility = Visibility.Collapsed;
            return;
        }

        TitleText.Text = session.Title;
        FolderText.Text = Path.GetFileName(Path.TrimEndingDirectorySeparator(session.Cwd));
        FolderText.ToolTip = session.Cwd;
        PillText.Text = Labels.StateWithDetail(session);
        var tone = Labels.ToneOf(session.State);
        Pill.Background = (Brush)FindResource($"Pill.{tone}.Back");
        PillText.Foreground = PillDot.Fill = (Brush)FindResource($"Pill.{tone}.Text");
        Pill.Visibility = Visibility.Visible;
    }

    private void Notice(string text) => Post($$"""{"t":"notice","d":{{Json(text)}}}""");

    private void Post(string json)
    {
        if (Web.CoreWebView2 is { } core)
        {
            core.PostWebMessageAsJson(json);
        }
    }
}
