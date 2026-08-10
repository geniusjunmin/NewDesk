using NewDesk.Models;
using NewDesk.Models.Ai;

namespace NewDesk.Models.Ai.Configuration;

public sealed class AiConfigurationSnapshot
{
    public AiAppSettingsSnapshot Settings { get; set; } = new();
    public AiWallpaperRotationSnapshot WallpaperRotation { get; set; } = new();
    public SanitizedDisplaySnapshot Display { get; set; } = new();
    public int WallpaperCount { get; set; }
    public string? CurrentWallpaperName { get; set; }
    public List<AiProviderMetadata> Providers { get; set; } = new();
    public List<AiDynamicDataMetadata> DynamicDataSources { get; set; } = new();
    public List<AiWallpaperMetadata> Wallpapers { get; set; } = new();
}

public enum DisplayOrientation
{
    Landscape,
    Portrait,
    Square
}

public sealed class SanitizedDisplaySnapshot
{
    public int MonitorCount { get; set; }
    public int PrimaryWidth { get; set; }
    public int PrimaryHeight { get; set; }
    public DisplayOrientation Orientation { get; set; }
    public List<SanitizedDisplaySize> Displays { get; set; } = new();
}

public sealed class SanitizedDisplaySize
{
    public int Width { get; set; }
    public int Height { get; set; }
    public DisplayOrientation Orientation { get; set; }
}

public sealed class AiAppSettingsSnapshot
{
    public ThemeMode Theme { get; set; }
    public StartupBehavior StartupBehavior { get; set; }
    public CloseBehavior CloseBehavior { get; set; }
    public int AutoLockMinutes { get; set; }
    public bool LockOnWindowsLock { get; set; }
    public bool EnablePasswords { get; set; }
    public bool EnableReminders { get; set; }
    public bool EnableWallpaper { get; set; }
    public bool EnableDynamicInfo { get; set; }
    public bool EnableNotifications { get; set; }
    public bool AutoClearClipboard { get; set; }
    public int AutoClearClipboardSeconds { get; set; }
    public AiNetworkMode AiNetworkMode { get; set; }
    public bool AllowAiPasswordMetadata { get; set; }
    public bool AllowAiLogAnalysis { get; set; }
}

public sealed class AiWallpaperRotationSnapshot
{
    public bool IsEnabled { get; set; }
    public int IntervalMinutes { get; set; }
    public WallpaperRotationMode Mode { get; set; }
}

public sealed class AiProviderMetadata
{
    public string ProviderId { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public AiProviderKind Kind { get; set; }
    public string SelectedModel { get; set; } = string.Empty;
    public bool IsLocal { get; set; }
    public bool IsEnabled { get; set; }
}

public sealed class AiDynamicDataMetadata
{
    public string Id { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public DynamicDataSourceType Type { get; set; }
}

public sealed class AiWallpaperMetadata
{
    public string Name { get; set; } = string.Empty;
    public double DesignWidth { get; set; }
    public double DesignHeight { get; set; }
    public int ElementCount { get; set; }
}
