using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Data;
using System.Windows.Media.Imaging;
using NewDesk.Models;
using NewDesk.Services;

namespace NewDesk.Converters;

public sealed class WallpaperImageSourceConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        string path = value switch
        {
            WallpaperGalleryItem item => Resolve(item.Wallpaper),
            WallpaperState wallpaper => Resolve(wallpaper),
            string text => text,
            _ => string.Empty
        };

        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
            return DependencyProperty.UnsetValue;

        int decodeWidth = parameter is string textWidth && int.TryParse(textWidth, out int parsedWidth)
            ? Math.Clamp(parsedWidth, 16, 1920)
            : 640;

        try
        {
            var image = new BitmapImage();
            image.BeginInit();
            image.CacheOption = BitmapCacheOption.OnLoad;
            image.CreateOptions = BitmapCreateOptions.IgnoreImageCache;
            image.DecodePixelWidth = decodeWidth;
            image.UriSource = new Uri(Path.GetFullPath(path), UriKind.Absolute);
            image.EndInit();
            image.Freeze();
            return image;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException or UriFormatException)
        {
            return DependencyProperty.UnsetValue;
        }
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        throw new NotSupportedException();

    private static string Resolve(WallpaperState wallpaper) =>
        WallpaperService.ResolveAssetPath(wallpaper.BackgroundImagePath, wallpaper.BackgroundAssetId);
}
