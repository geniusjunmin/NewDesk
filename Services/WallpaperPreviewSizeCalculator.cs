using System.Windows;

namespace NewDesk.Services;

public static class WallpaperPreviewSizeCalculator
{
    public static Size Fit(double designWidth, double designHeight, int maximumWidth, int maximumHeight)
    {
        double safeWidth = Math.Max(1, designWidth);
        double safeHeight = Math.Max(1, designHeight);
        double scale = Math.Min(maximumWidth / safeWidth, maximumHeight / safeHeight);
        return new Size(
            Math.Max(1, Math.Round(safeWidth * scale)),
            Math.Max(1, Math.Round(safeHeight * scale)));
    }
}
