using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using TirNaNog.App.Model;
using TirNaNog.Protocol;

namespace TirNaNog.App;

/// <summary>
/// Die Verbrauchsleiste im Kopf des Fensters (Vertrag 0005, gewählte Variante A): je CLI mit Kontingent ein
/// Feld, in jeder Ansicht sichtbar; ein Klick klappt die Fenster mit Balken, Zeit des Zurücksetzens und Alter
/// des Stands auf. Die Zahlen sind die des Dienstes; die Leiste fragt selbst niemanden außer ihm.
/// </summary>
public partial class UsageStrip : UserControl
{
    private UsageBoard _usage = new();
    private Func<string, string?> _name = _ => null;
    private IReadOnlyList<UsageMeter> _shown = [];
    private UsageDetail? _shownDetail;
    private IReadOnlyList<UsageMeter> _measured = [];
    private double _measuredWidth;
    private double _available = double.PositiveInfinity;
    private HubClient? _client;
    private bool _refreshing;
    private string? _open;
    private (string HarnessId, DateTime At)? _justClosed;

    public UsageStrip()
    {
        InitializeComponent();
    }

    /// <summary>Ein Aufruf an den Dienst ist gescheitert; das Fenster zeigt den Grund.</summary>
    public event EventHandler<string>? Failed;

    /// <summary>Die Verbindung zum Dienst; null, solange keine steht.</summary>
    public void Bind(HubClient? client)
    {
        _client = client;
        if (client is null)
        {
            Fly.IsOpen = false;
        }
    }

    /// <summary>Zeigt den Stand; ist nichts anders als zuletzt, bleibt alles stehen, auch der Tastaturfokus.</summary>
    public void Show(UsageBoard usage, Func<string, string?> name)
    {
        _usage = usage;
        _name = name;
        Render();
    }

    /// <summary>
    /// Der Kopf gibt der Leiste, was neben Name, Dienst und Knöpfen übrig ist. Reicht das nicht für alle
    /// Fenster, zeigt sie je CLI nur das vollste.
    /// </summary>
    protected override Size MeasureOverride(Size constraint)
    {
        if (!constraint.Width.Equals(_available))
        {
            _available = constraint.Width;
            RenderMeters(DateTimeOffset.UtcNow);
        }

        return base.MeasureOverride(constraint);
    }

    private void Render()
    {
        var now = DateTimeOffset.UtcNow;
        RenderMeters(now);
        if (!Fly.IsOpen)
        {
            return;
        }

        if (_usage.Detail(_open, _name, now, TimeZoneInfo.Local) is { } detail)
        {
            FillFly(detail);
        }
        else
        {
            Fly.IsOpen = false;
        }
    }

    /// <summary>Wie breit die Felder nebeneinander wären.</summary>
    private double WidthOf(IReadOnlyList<UsageMeter> meters)
    {
        if (!meters.SequenceEqual(_measured))
        {
            _measured = meters;
            _measuredWidth = 0;
            foreach (var meter in meters)
            {
                var field = Field(meter);
                field.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
                _measuredWidth += field.DesiredSize.Width;
            }
        }

        return _measuredWidth;
    }

    private void RenderMeters(DateTimeOffset now)
    {
        var meters = _usage.Meters(_name, now, compact: false);
        if (WidthOf(meters) > _available)
        {
            meters = _usage.Meters(_name, now, compact: true);
        }

        if (!meters.SequenceEqual(_shown))
        {
            _shown = meters;
            var focused = (Keyboard.FocusedElement as Button)?.Tag as string;
            Meters.Children.Clear();
            foreach (var meter in meters)
            {
                var field = Field(meter);
                Meters.Children.Add(field);
                if (meter.HarnessId == _open)
                {
                    Fly.PlacementTarget = field;
                }

                if (meter.HarnessId == focused)
                {
                    field.Focus();
                }
            }
        }
    }

    /// <summary>Ein Feld der Leiste: der Name der CLI, ihre Fenster, bei einem alten Stand sein Alter.</summary>
    private Button Field(UsageMeter meter)
    {
        var content = new StackPanel { Orientation = Orientation.Horizontal };
        content.Children.Add(new TextBlock { Text = meter.Name, Style = (Style)FindResource("Muted"), Margin = new Thickness(0, 0, 6, 0) });
        var value = new TextBlock { Text = meter.Text };
        if (meter.Level != UsageLevel.Normal)
        {
            value.Foreground = (Brush)FindResource($"Usage.{meter.Level}.Text");
            value.FontWeight = FontWeights.SemiBold;
        }
        else if (meter.Old || !meter.Known)
        {
            value.Foreground = (Brush)FindResource("MutedBrush");
        }

        content.Children.Add(value);
        if (meter.Note is { } note)
        {
            content.Children.Add(new TextBlock { Text = $" · {note}", Style = (Style)FindResource("Muted") });
        }

        var field = new Button
        {
            Style = (Style)FindResource("Meter"),
            Content = content,
            Tag = meter.HarnessId,
            ToolTip = "Zeigt die Zeitfenster dieses Abos, wann sie sich zurücksetzen und von wann der Stand ist.",
        };
        if (meter.Level != UsageLevel.Normal)
        {
            field.Background = (Brush)FindResource($"Usage.{meter.Level}.Back");
            field.BorderBrush = (Brush)FindResource($"Usage.{meter.Level}.Border");
        }

        // Ein alter Stand bekommt einen gestrichelten Rand; das regelt der Stil über diese Eigenschaft.
        AutomationProperties.SetItemStatus(field, meter.Old ? "alt" : string.Empty);
        AutomationProperties.SetName(field, meter.Spoken);
        field.Click += OnField;
        return field;
    }

    private void OnField(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: string harnessId } field)
        {
            return;
        }

        // Der Klick auf das Feld eines offenen Aufklappfelds hat es gerade geschlossen; er öffnet es nicht wieder.
        if (_justClosed is { } closed && closed.HarnessId == harnessId && DateTime.UtcNow - closed.At < TimeSpan.FromMilliseconds(250))
        {
            _justClosed = null;
            return;
        }

        if (_usage.Detail(harnessId, _name, DateTimeOffset.UtcNow, TimeZoneInfo.Local) is not { } detail)
        {
            return;
        }

        _open = harnessId;
        FillFly(detail, force: true);
        Fly.PlacementTarget = field;
        Fly.IsOpen = true;
        (FlyBody.Children.OfType<Button>().FirstOrDefault() as IInputElement ?? FlyBody).Focus();
    }

    private void OnFlyClosed(object? sender, EventArgs e)
    {
        if (_open is { } harnessId)
        {
            _justClosed = (harnessId, DateTime.UtcNow);
        }

        _open = null;
        _shownDetail = null;
    }

    private void OnFlyKey(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Escape)
        {
            return;
        }

        var field = Fly.PlacementTarget as Button;
        Fly.IsOpen = false;
        _justClosed = null;
        field?.Focus();
        e.Handled = true;
    }

    /// <summary>Das Aufklappfeld: Name und Tarif, Stand, je Fenster ein Balken, dann „Neu lesen" oder warum nicht.</summary>
    private void FillFly(UsageDetail detail, bool force = false)
    {
        if (!force && _shownDetail is { } shown && Same(shown, detail))
        {
            return;
        }

        _shownDetail = detail;
        FlyBody.Children.Clear();
        FlyBody.Focusable = true;
        AutomationProperties.SetName(FlyBody, $"Verbrauch {detail.Title}");

        FlyBody.Children.Add(Line(
            new TextBlock { Text = detail.Title, FontSize = 14, FontWeight = FontWeights.SemiBold },
            detail.Plan));
        FlyBody.Children.Add(new TextBlock
        {
            Text = detail.Stand,
            Style = (Style)FindResource("Muted"),
            FontSize = 12,
            Margin = new Thickness(0, 2, 0, 0),
            TextWrapping = TextWrapping.Wrap,
        });
        if (detail.Problem is { } problem)
        {
            FlyBody.Children.Add(new TextBlock { Text = problem, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 0) });
        }

        foreach (var group in detail.Groups)
        {
            if (group.Name is { } name)
            {
                FlyBody.Children.Add(new TextBlock
                {
                    Text = name,
                    Style = (Style)FindResource("Muted"),
                    FontSize = 12,
                    Margin = new Thickness(0, 12, 0, 0),
                });
            }

            foreach (var bar in group.Bars)
            {
                FlyBody.Children.Add(Bar(bar));
            }
        }

        if (detail.CanRefresh)
        {
            var refresh = new Button
            {
                Style = (Style)FindResource("Small"),
                Content = "Neu lesen",
                HorizontalAlignment = HorizontalAlignment.Left,
                Margin = new Thickness(0, 14, 0, 0),
                IsEnabled = _client is not null && !_refreshing,
                ToolTip = "Der Dienst liest die Quelle dieser CLI neu. Einen Anbieter fragt er dabei nicht selbst.",
            };
            refresh.Click += OnRefresh;
            FlyBody.Children.Add(refresh);
        }
        else if (detail.Hint is { } hint)
        {
            FlyBody.Children.Add(new TextBlock
            {
                Text = hint,
                Style = (Style)FindResource("Muted"),
                FontSize = 12,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 12, 0, 0),
            });
        }

        if (detail.Others.Count > 0)
        {
            FlyBody.Children.Add(new Border
            {
                BorderBrush = (Brush)FindResource("BorderBrush"),
                BorderThickness = new Thickness(0, 1, 0, 0),
                Margin = new Thickness(0, 12, 0, 0),
                Padding = new Thickness(0, 8, 0, 0),
                Child = new TextBlock
                {
                    Text = string.Join(Environment.NewLine, detail.Others),
                    Style = (Style)FindResource("Muted"),
                    FontSize = 12,
                    TextWrapping = TextWrapping.Wrap,
                },
            });
        }
    }

    private static bool Same(UsageDetail left, UsageDetail right) =>
        left with { Groups = [], Others = [] } == right with { Groups = [], Others = [] }
        && left.Others.SequenceEqual(right.Others)
        && left.Groups.Count == right.Groups.Count
        && left.Groups.Zip(right.Groups).All(pair => pair.First.Name == pair.Second.Name && pair.First.Bars.SequenceEqual(pair.Second.Bars));

    /// <summary>Ein Fenster: Name und Prozent, rechts die Zeit des Zurücksetzens, darunter der Balken.</summary>
    private StackPanel Bar(UsageBar bar)
    {
        var level = bar.Level == UsageLevel.Normal ? null : (Brush)FindResource($"Usage.{bar.Level}.Text");
        var label = new TextBlock();
        label.Inlines.Add(new Run($"{bar.Label} · "));
        var percent = new Run(bar.Percent) { FontWeight = FontWeights.SemiBold };
        if (level is not null)
        {
            percent.Foreground = level;
        }

        label.Inlines.Add(percent);

        var track = new Grid();
        track.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(bar.Share, GridUnitType.Star) });
        track.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1 - bar.Share, GridUnitType.Star) });
        track.Children.Add(new Border { Background = level ?? (Brush)FindResource("AccentBrush"), CornerRadius = new CornerRadius(3) });

        var row = new StackPanel { Margin = new Thickness(0, 8, 0, 0) };
        row.Children.Add(Line(label, bar.Reset));
        row.Children.Add(new Border
        {
            Height = 8,
            Margin = new Thickness(0, 4, 0, 0),
            CornerRadius = new CornerRadius(4),
            Background = (Brush)FindResource("Usage.Track"),
            BorderBrush = (Brush)FindResource("Usage.TrackEdge"),
            BorderThickness = new Thickness(1),
            Child = track,
        });
        return row;
    }

    /// <summary>Links der Text, rechts leise die Angabe dazu; in dieser Folge liest sie auch ein Vorleseprogramm.</summary>
    private Grid Line(TextBlock left, string? right)
    {
        var line = new Grid();
        line.ColumnDefinitions.Add(new ColumnDefinition());
        line.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        line.Children.Add(left);
        if (!string.IsNullOrEmpty(right))
        {
            var note = new TextBlock
            {
                Text = right,
                Style = (Style)FindResource("Muted"),
                FontSize = 12,
                Margin = new Thickness(10, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Bottom,
            };
            Grid.SetColumn(note, 1);
            line.Children.Add(note);
        }

        return line;
    }

    private async void OnRefresh(object sender, RoutedEventArgs e)
    {
        if (_client is not { } client || _open is not { } harnessId || _refreshing)
        {
            return;
        }

        _refreshing = true;
        if (sender is Button button)
        {
            button.IsEnabled = false;
            button.Content = "liest …";
        }

        try
        {
            _usage.Replace(await client.RefreshUsageAsync(harnessId, CancellationToken.None));
        }
        catch (RpcException error)
        {
            Failed?.Invoke(this, error.Message);
        }
        catch (IOException)
        {
            // Die Verbindung ist weg; das Fenster meldet es.
        }
        finally
        {
            _refreshing = false;
        }

        // Auch bei gleichem Stand neu zeichnen: der Knopf soll wieder „Neu lesen" heißen.
        _shownDetail = null;
        Render();
    }
}
