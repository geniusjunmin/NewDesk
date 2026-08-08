using System.Windows;
using System.Windows.Media;
using NewDesk.Models;

namespace NewDesk.Services;

public static class WallpaperBackgroundRenderer
{
    public static void Draw(
        DrawingContext drawingContext,
        WallpaperState state,
        Size renderSize,
        ImageSource? image = null)
    {
        var mode = state.BackgroundMode;
        if (mode == WallpaperBackgroundMode.Auto)
            mode = image != null ? WallpaperBackgroundMode.Image : WallpaperBackgroundMode.Solid;

        var bounds = new Rect(0, 0, renderSize.Width, renderSize.Height);
        if (mode == WallpaperBackgroundMode.Image && image != null)
        {
            drawingContext.DrawImage(image, bounds);
            return;
        }

        Brush brush = mode == WallpaperBackgroundMode.LinearGradient
            ? CreateGradient(state.BackgroundColor1, state.BackgroundColor2, state.BackgroundGradientAngle)
            : new SolidColorBrush(ParseColor(state.BackgroundColor1, Color.FromRgb(15, 23, 42)));
        if (brush.CanFreeze) brush.Freeze();
        drawingContext.DrawRectangle(brush, null, bounds);
    }

    private static Brush CreateGradient(string first, string second, double angle)
    {
        double radians = angle * Math.PI / 180.0;
        double x = Math.Cos(radians) * 0.5;
        double y = Math.Sin(radians) * 0.5;
        return new LinearGradientBrush(
            ParseColor(first, Color.FromRgb(15, 23, 42)),
            ParseColor(second, Color.FromRgb(30, 41, 59)),
            new Point(0.5 - x, 0.5 - y),
            new Point(0.5 + x, 0.5 + y));
    }

    private static Color ParseColor(string value, Color fallback)
    {
        try { return (Color)ColorConverter.ConvertFromString(value); }
        catch { return fallback; }
    }
}
