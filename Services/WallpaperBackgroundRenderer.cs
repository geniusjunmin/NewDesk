using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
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
            if (state.BackgroundImageFitMode == WallpaperImageFitMode.Contain)
                DrawImageContain(drawingContext, image, renderSize, state.BackgroundColor1);
            else
                DrawImageCover(drawingContext, image, renderSize);
            return;
        }

        Brush brush = mode == WallpaperBackgroundMode.LinearGradient
            ? CreateGradient(state.BackgroundColor1, state.BackgroundColor2, state.BackgroundGradientAngle)
            : new SolidColorBrush(ParseColor(state.BackgroundColor1, Color.FromRgb(15, 23, 42)));
        if (brush.CanFreeze) brush.Freeze();
        drawingContext.DrawRectangle(brush, null, bounds);
    }

    internal static void DrawImageCover(DrawingContext drawingContext, ImageSource image, Size renderSize)
    {
        var bounds = new Rect(0, 0, renderSize.Width, renderSize.Height);
        Size sourceSize = image is BitmapSource bitmap && bitmap.PixelWidth > 0 && bitmap.PixelHeight > 0
            ? new Size(bitmap.PixelWidth, bitmap.PixelHeight)
            : new Size(image.Width, image.Height);
        Rect destination = GetUniformToFillRect(
            sourceSize,
            renderSize);

        drawingContext.PushClip(new RectangleGeometry(bounds));
        drawingContext.DrawImage(image, destination);
        drawingContext.Pop();
    }

    internal static Rect GetUniformToFillRect(Size sourceSize, Size targetSize)
    {
        if (sourceSize.Width <= 0 || sourceSize.Height <= 0 ||
            targetSize.Width <= 0 || targetSize.Height <= 0)
            return new Rect(0, 0, Math.Max(0, targetSize.Width), Math.Max(0, targetSize.Height));

        double scale = Math.Max(
            targetSize.Width / sourceSize.Width,
            targetSize.Height / sourceSize.Height);
        double width = sourceSize.Width * scale;
        double height = sourceSize.Height * scale;
        return new Rect(
            (targetSize.Width - width) / 2,
            (targetSize.Height - height) / 2,
            width,
            height);
    }

    internal static void DrawImageContain(
        DrawingContext drawingContext,
        ImageSource image,
        Size renderSize,
        string backgroundColor)
    {
        var bounds = new Rect(0, 0, renderSize.Width, renderSize.Height);
        drawingContext.DrawRectangle(
            new SolidColorBrush(ParseColor(backgroundColor, Color.FromRgb(15, 23, 42))),
            null,
            bounds);
        Size sourceSize = image is BitmapSource bitmap && bitmap.PixelWidth > 0 && bitmap.PixelHeight > 0
            ? new Size(bitmap.PixelWidth, bitmap.PixelHeight)
            : new Size(image.Width, image.Height);
        drawingContext.DrawImage(image, GetUniformToFitRect(sourceSize, renderSize));
    }

    internal static Rect GetUniformToFitRect(Size sourceSize, Size targetSize)
    {
        if (sourceSize.Width <= 0 || sourceSize.Height <= 0 || targetSize.Width <= 0 || targetSize.Height <= 0)
            return new Rect(0, 0, Math.Max(0, targetSize.Width), Math.Max(0, targetSize.Height));
        double scale = Math.Min(targetSize.Width / sourceSize.Width, targetSize.Height / sourceSize.Height);
        double width = sourceSize.Width * scale;
        double height = sourceSize.Height * scale;
        return new Rect((targetSize.Width - width) / 2, (targetSize.Height - height) / 2, width, height);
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
