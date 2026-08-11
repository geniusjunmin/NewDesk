namespace NewDesk.Models;

public sealed record WallpaperSaveOptions(
    string Name,
    bool ApplyToDesktop,
    bool EnableRotation,
    int RotationIntervalMinutes,
    WallpaperRotationMode RotationMode,
    int RefreshIntervalMinutes);
