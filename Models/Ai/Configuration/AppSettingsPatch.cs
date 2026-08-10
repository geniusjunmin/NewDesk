using NewDesk.Models;

namespace NewDesk.Models.Ai.Configuration;

public sealed class AppSettingsPatch
{
    public ThemeMode? Theme { get; set; }
    public StartupBehavior? StartupBehavior { get; set; }
    public CloseBehavior? CloseBehavior { get; set; }
    public int? AutoLockMinutes { get; set; }
    public bool? LockOnWindowsLock { get; set; }
    public bool? EnablePasswords { get; set; }
    public bool? EnableReminders { get; set; }
    public bool? EnableWallpaper { get; set; }
    public bool? EnableDynamicInfo { get; set; }
    public bool? EnableNotifications { get; set; }
    public bool? AutoClearClipboard { get; set; }
    public int? AutoClearClipboardSeconds { get; set; }
    public bool? EnableAiAssistant { get; set; }
    public bool? IsWallpaperRotationEnabled { get; set; }
    public int? WallpaperRotationIntervalMinutes { get; set; }
    public WallpaperRotationMode? WallpaperRotationMode { get; set; }
    public bool? WindowsAutoStart { get; set; }
    public HotkeyBinding? MainWindowHotkey { get; set; }
    public HotkeyBinding? AiQuickHotkey { get; set; }
    public HotkeyBinding? CommandPaletteHotkey { get; set; }
    public HotkeyBinding? ClipboardAiHotkey { get; set; }
    public AiNetworkMode? AiNetworkMode { get; set; }
    public bool? AllowAiClipboard { get; set; }
    public bool? AllowAiReminderContext { get; set; }
    public bool? AllowAiWallpaperContext { get; set; }
    public bool? AllowAiDynamicDataContext { get; set; }
    public bool? AllowAiSystemInfo { get; set; }
    public bool? AllowAiPasswordMetadata { get; set; }
    public bool? AllowAiLogAnalysis { get; set; }
    public bool? AllowBackgroundCloudRequests { get; set; }
}
