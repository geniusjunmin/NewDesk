namespace NewDesk.Models;

public enum WallpaperAutoLayoutStyle
{
    Minimal,
    Dashboard,
    Cinematic,
    Editorial
}

public sealed record WallpaperAutoLayoutResult(
    int ArrangedCount,
    int SkippedLockedCount,
    string PrimaryZone,
    bool UsedImageAnalysis);
