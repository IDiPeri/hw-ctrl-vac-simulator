using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace VacuumSim.App.Views;

internal static class WindowTheme
{
    /// <summary>Asks Windows for a dark title bar. Ignored by versions that do not support it.</summary>
    public static void UseDarkTitleBar(Window window) => window.SourceInitialized += (_, _) =>
    {
        int on = 1;
        _ = DwmSetWindowAttribute(new WindowInteropHelper(window).Handle, 20 /* DWMWA_USE_IMMERSIVE_DARK_MODE */, ref on, sizeof(int));
    };

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr window, int attribute, ref int value, int size);
}
