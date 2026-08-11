namespace NewDesk.Services;

public static class WallpaperAutomaticTextColorService
{
    public static string FromLuminance(double luminance) =>
        Math.Clamp(luminance, 0, 1) >= 0.55 ? "#111111" : "#FFFFFF";
}
