using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using Amisona.App.Theme;

namespace Amisona.App.Views;

/// <summary>
/// Tints the native title bar to the palette's base colour on Windows 11 (addendum 2.4): immersive dark mode in the
/// dark palette, no system backdrop, and the caption colour. WPF's Fluent theme sets its own backdrop and dark mode
/// on the window when it applies a theme, and again when Windows' colours or accent change, so this runs after it:
/// after every theme change, and once things settle after any such message from Windows. In a high-contrast theme
/// the caption goes back to Windows' own colour. Windows 10 keeps its normal title bar: it knows dark mode but not
/// the caption colour, so nothing is set there. There's no custom chrome, so snap layouts keep working. Windows'
/// "accent colour on title bars and window borders" still draws its 1 px border.
/// </summary>
internal static class TitleBar
{
    private const int UseImmersiveDarkMode = 20; // DWMWA_USE_IMMERSIVE_DARK_MODE
    private const int CaptionColor = 35; // DWMWA_CAPTION_COLOR
    private const int SystemBackdropType = 38; // DWMWA_SYSTEMBACKDROP_TYPE
    private const int NoBackdrop = 1; // DWMSBT_NONE
    private const int DefaultColor = unchecked((int)0xFFFFFFFF); // DWMWA_COLOR_DEFAULT

    private const int SettingChange = 0x001A; // WM_SETTINGCHANGE
    private const int ThemeChanged = 0x031A; // WM_THEMECHANGED
    private const int ColorizationChanged = 0x0320; // WM_DWMCOLORIZATIONCOLORCHANGED

    public static void Follow(Window window, ThemeWatcher theme)
    {
        if (!OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22000))
        {
            return;
        }

        void Later(DispatcherPriority priority) => window.Dispatcher.BeginInvoke(() => Tint(window, theme.Mode), priority);
        void Setup()
        {
            Later(DispatcherPriority.Background);
            HwndSource.FromHwnd(new WindowInteropHelper(window).Handle)?.AddHook(
                (IntPtr handle, int message, IntPtr wParam, IntPtr lParam, ref bool handled) =>
                {
                    if (Retints(message))
                    {
                        Later(DispatcherPriority.ContextIdle);
                    }

                    return IntPtr.Zero;
                });
        }

        if (new WindowInteropHelper(window).Handle != IntPtr.Zero)
        {
            Setup(); // already has its window: SourceInitialized has come and gone
        }
        else
        {
            window.SourceInitialized += (_, _) => Setup();
        }

        theme.Applied += (_, _) => Later(DispatcherPriority.Background);
    }

    /// <summary>The messages after which Fluent may have put its own title bar back.</summary>
    internal static bool Retints(int message) => message is SettingChange or ThemeChanged or ColorizationChanged;

    /// <summary>A colour as Windows' COLORREF: red in the lowest byte.</summary>
    internal static int ColorRef(Color color) => color.R | color.G << 8 | color.B << 16;

    private static void Tint(Window window, string? mode)
    {
        var handle = new WindowInteropHelper(window).Handle;
        if (handle == IntPtr.Zero)
        {
            return;
        }

        if (mode == "HighContrast")
        {
            // Only the caption colour goes back, on purpose: Fluent resets dark mode and the backdrop itself in a
            // high-contrast theme.
            Set(handle, CaptionColor, DefaultColor);
            return;
        }

        var palette = mode == "Dark" ? EmberPalette.Dark : EmberPalette.Light;
        Set(handle, UseImmersiveDarkMode, palette.IsDark ? 1 : 0);
        Set(handle, SystemBackdropType, NoBackdrop);
        Set(handle, CaptionColor, ColorRef(palette.Base));
    }

    /// <summary>The result is ignored: Windows 10 and older builds don't know these attributes, and that's fine.</summary>
    private static void Set(IntPtr handle, int attribute, int value) => _ = DwmSetWindowAttribute(handle, attribute, ref value, sizeof(int));

    [DllImport("dwmapi.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern int DwmSetWindowAttribute(IntPtr window, int attribute, ref int value, int size);
}
