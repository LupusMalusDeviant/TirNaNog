using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;

namespace TirNaNog.App;

/// <summary>
/// Färbt die Titelleiste eines Fensters in seinem eigenen Grundton, damit sie nicht hell über der dunklen
/// Oberfläche sitzt. Die Leiste bleibt die von Windows – mit ihren Knöpfen, dem Andocken und dem Menü am
/// Maximieren-Knopf; nur Farbe und Schriftfarbe kommen aus <c>Theme.xaml</c>. Wo Windows das nicht kann
/// (vor Windows 11), bleibt es bei der dunklen Leiste des Systems oder bei der üblichen.
/// </summary>
internal static class WindowTone
{
    private const int UseImmersiveDarkMode = 20;
    private const int CaptionColor = 35;
    private const int TextColor = 36;

    /// <summary>Im Konstruktor aufzurufen: gefärbt wird, sobald das Fenster seinen Griff hat, also vor dem ersten Bild.</summary>
    public static void Attach(Window window) => window.SourceInitialized += (_, _) => Apply(window);

    private static void Apply(Window window)
    {
        var handle = new WindowInteropHelper(window).Handle;
        if (handle == IntPtr.Zero)
        {
            return;
        }

        var dark = 1;
        _ = DwmSetWindowAttribute(handle, UseImmersiveDarkMode, ref dark, sizeof(int));
        if (window.Background is SolidColorBrush back)
        {
            var caption = ColorRef(back.Color);
            _ = DwmSetWindowAttribute(handle, CaptionColor, ref caption, sizeof(int));
        }

        if (window.TryFindResource("TextColor") is Color text)
        {
            var color = ColorRef(text);
            _ = DwmSetWindowAttribute(handle, TextColor, ref color, sizeof(int));
        }
    }

    /// <summary>Windows erwartet die Farbe als 0x00BBGGRR.</summary>
    private static int ColorRef(Color color) => color.R | (color.G << 8) | (color.B << 16);

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr window, int attribute, ref int value, int size);
}
