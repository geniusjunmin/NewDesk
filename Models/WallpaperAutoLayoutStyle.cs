namespace NewDesk.Models;

public enum WallpaperAutoLayoutStyle
{
    Minimal,
    Dashboard,
    Cinematic,
    Editorial,
    Balanced,
    Compact,
    Neon,
    Glass
}

public sealed record WallpaperAutoLayoutResult(
    int ArrangedCount,
    int SkippedLockedCount,
    string PrimaryZone,
    bool UsedImageAnalysis);
