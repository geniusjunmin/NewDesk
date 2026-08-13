using System;
using System.Windows;
using System.Windows.Media;
using System.Windows.Interop;
using Microsoft.Win32;
using ThemeMode = NewDesk.Models.ThemeMode;

namespace NewDesk.Services;

public static class ThemeManager
{
    private const int DwmUseImmersiveDarkModeBefore20H1 = 19;
    private const int DwmUseImmersiveDarkMode = 20;
    private static bool _isHookedSystemTheme = false;
    private static ThemeMode _currentMode = ThemeMode.System;

    public static bool IsDarkTheme { get; private set; } = true;
    public static event EventHandler? ThemeChanged;

    public static void ApplyTheme(ThemeMode mode)
    {
        _currentMode = mode;

        if (!_isHookedSystemTheme)
        {
            SystemEvents.UserPreferenceChanged += (s, e) =>
            {
                if (_currentMode == ThemeMode.System)
                {
                    Application.Current.Dispatcher.Invoke(() => SetTheme(IsSystemDarkTheme()));
                }
            };
            _isHookedSystemTheme = true;
        }

        if (mode == ThemeMode.System)
        {
            SetTheme(IsSystemDarkTheme());
        }
        else
        {
            SetTheme(mode == ThemeMode.Dark);
        }
    }

    private static bool IsSystemDarkTheme()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            if (key?.GetValue("AppsUseLightTheme") is int useLightTheme)
            {
                return useLightTheme == 0;
            }
        }
        catch
        {
            // Default fallback
        }
        return true;
    }

    private static void SetTheme(bool isDark)
    {
        IsDarkTheme = isDark;
        foreach ((string key, string color) in GetPalette(isDark)) SetColor(key, color);
        ApplyWindowChromeToOpenWindows();
        ThemeChanged?.Invoke(null, EventArgs.Empty);
    }

    public static void ApplyWindowChrome(Window window)
    {
        ArgumentNullException.ThrowIfNull(window);
        void Apply()
        {
            IntPtr handle = new WindowInteropHelper(window).Handle;
            if (handle == IntPtr.Zero) return;
            int enabled = IsDarkTheme ? 1 : 0;
            int result = NativeMethods.DwmSetWindowAttribute(handle, DwmUseImmersiveDarkMode, ref enabled, sizeof(int));
            if (result != 0)
                NativeMethods.DwmSetWindowAttribute(handle, DwmUseImmersiveDarkModeBefore20H1, ref enabled, sizeof(int));
        }

        if (window.IsInitialized) Apply();
        else window.SourceInitialized += (_, _) => Apply();
    }

    private static void ApplyWindowChromeToOpenWindows()
    {
        if (Application.Current == null) return;
        foreach (Window window in Application.Current.Windows) ApplyWindowChrome(window);
    }

    internal static IReadOnlyDictionary<string, string> GetPalette(bool isDark) => isDark
        ? new Dictionary<string, string>
        {
            ["WindowBackground"] = "#111827", ["SurfaceBackground"] = "#1F2937",
            ["SurfaceSecondaryBackground"] = "#374151", ["SurfaceHoverBackground"] = "#4B5563",
            ["TextPrimary"] = "#F9FAFB", ["TextSecondary"] = "#9CA3AF", ["TextMuted"] = "#6B7280",
            ["BorderBrushColor"] = "#374151", ["InputBackground"] = "#111827",
            ["SidebarBackground"] = "#111827", ["SidebarItemHover"] = "#1F2937",
            ["SidebarItemSelected"] = "#2563EB", ["SidebarTextSelected"] = "#FFFFFF",
            ["AccentTextBrush"] = "#93C5FD", ["InfoSurfaceBrush"] = "#172554",
            ["InfoBorderBrush"] = "#1D4ED8", ["InfoTextBrush"] = "#BFDBFE",
            ["SuccessSurfaceBrush"] = "#143D2B", ["SuccessTextBrush"] = "#A7F3D0",
            ["SuccessStrongTextBrush"] = "#6EE7B7", ["WarningTextBrush"] = "#FCD34D",
            ["DangerSurfaceBrush"] = "#3F1D24",
            ["DangerTextBrush"] = "#FCA5A5"
        }
        : new Dictionary<string, string>
        {
            ["WindowBackground"] = "#F3F4F6", ["SurfaceBackground"] = "#FFFFFF",
            ["SurfaceSecondaryBackground"] = "#E5E7EB", ["SurfaceHoverBackground"] = "#D1D5DB",
            ["TextPrimary"] = "#111827", ["TextSecondary"] = "#4B5563", ["TextMuted"] = "#9CA3AF",
            ["BorderBrushColor"] = "#E5E7EB", ["InputBackground"] = "#FFFFFF",
            ["SidebarBackground"] = "#FFFFFF", ["SidebarItemHover"] = "#F3F4F6",
            ["SidebarItemSelected"] = "#2563EB", ["SidebarTextSelected"] = "#FFFFFF",
            ["AccentTextBrush"] = "#1D4ED8", ["InfoSurfaceBrush"] = "#EFF6FF",
            ["InfoBorderBrush"] = "#93C5FD", ["InfoTextBrush"] = "#1E3A8A",
            ["SuccessSurfaceBrush"] = "#ECFDF5", ["SuccessTextBrush"] = "#065F46",
            ["SuccessStrongTextBrush"] = "#047857", ["WarningTextBrush"] = "#92400E",
            ["DangerSurfaceBrush"] = "#FEF2F2",
            ["DangerTextBrush"] = "#B91C1C"
        };

    private static void SetColor(string key, string hexColor)
    {
        try
        {
            var color = (Color)ColorConverter.ConvertFromString(hexColor);
            Application.Current.Resources[key] = new SolidColorBrush(color);
        }
        catch
        {
            // Fallback
        }
    }
}
