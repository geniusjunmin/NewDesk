namespace NewDesk.Services;

public static class WallpaperCanvasFitCalculator
{
    public static double CalculateScale(
        double designWidth,
        double designHeight,
        double viewportWidth,
        double viewportHeight,
        double padding = 24)
    {
        if (!double.IsFinite(designWidth) || designWidth <= 0 ||
            !double.IsFinite(designHeight) || designHeight <= 0 ||
            !double.IsFinite(viewportWidth) || viewportWidth <= 0 ||
            !double.IsFinite(viewportHeight) || viewportHeight <= 0)
        {
            return 1;
        }

        double safePadding = double.IsFinite(padding) ? Math.Max(0, padding) : 0;
        double usableWidth = Math.Max(1, viewportWidth - (safePadding * 2));
        double usableHeight = Math.Max(1, viewportHeight - (safePadding * 2));
        double scale = Math.Min(usableWidth / designWidth, usableHeight / designHeight);
        return Math.Clamp(scale, 0.05, 3.0);
    }
}
