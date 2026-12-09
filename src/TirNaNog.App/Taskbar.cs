using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace TirNaNog.App;

/// <summary>
/// Lässt das Symbol des Fensters in der Taskleiste blinken (Vertrag 0003, E3). Kein Ton, keine
/// Benachrichtigung von Windows: nur das Symbol, bis der Nutzer das Fenster nach vorn holt.
/// </summary>
internal static class Taskbar
{
    private const uint Stop = 0x0;
    private const uint Tray = 0x2;
    private const uint UntilForeground = 0xC;

    public static void Flash(Window window) => Set(window, Tray | UntilForeground);

    public static void StopFlash(Window window) => Set(window, Stop);

    private static void Set(Window window, uint flags)
    {
        var handle = new WindowInteropHelper(window).Handle;
        if (handle == IntPtr.Zero)
        {
            return;
        }

        var info = new FlashInfo
        {
            Size = (uint)Marshal.SizeOf<FlashInfo>(),
            Window = handle,
            Flags = flags,
            Count = flags == Stop ? 0u : uint.MaxValue,
            Timeout = 0,
        };
        _ = FlashWindowEx(ref info);
    }

    [DllImport("user32.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool FlashWindowEx(ref FlashInfo info);

    [StructLayout(LayoutKind.Sequential)]
    private struct FlashInfo
    {
        public uint Size;
        public IntPtr Window;
        public uint Flags;
        public uint Count;
        public uint Timeout;
    }
}
