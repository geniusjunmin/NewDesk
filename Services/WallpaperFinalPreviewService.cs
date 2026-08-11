using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using NewDesk.Models;

namespace NewDesk.Services;

public static class WallpaperFinalPreviewService
{
    public static RenderTargetBitmap Render(
        WallpaperState wallpaper,
        int pixelWidth,
        int pixelHeight,
        ImageSource? backgroundImage = null,
        WallpaperRenderContext? renderContext = null)
    {
        pixelWidth = Math.Max(1, pixelWidth);
        pixelHeight = Math.Max(1, pixelHeight);
        var visual = new DrawingVisual();
        RenderOptions.SetBitmapScalingMode(visual, BitmapScalingMode.HighQuality);
        using (DrawingContext drawing = visual.RenderOpen())
            WallpaperPreviewRenderer.DrawWallpaperPreview(
                drawing, wallpaper, new Size(pixelWidth, pixelHeight), backgroundImage, renderContext);
        var bitmap = new RenderTargetBitmap(pixelWidth, pixelHeight, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(visual);
        if (bitmap.CanFreeze) bitmap.Freeze();
        return bitmap;
    }
}
