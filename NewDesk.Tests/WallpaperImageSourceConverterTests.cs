using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Media.Imaging;
using NewDesk.Converters;
using NewDesk.Models;
using Xunit;

namespace NewDesk.Tests;

public sealed class WallpaperImageSourceConverterTests
{
    private readonly WallpaperImageSourceConverter _converter = new();

    [Fact]
    public void Convert_NullOrMissingPath_ReturnsUnsetValue()
    {
        Assert.Same(
            DependencyProperty.UnsetValue,
            _converter.Convert(null, typeof(BitmapSource), "128", CultureInfo.GetCultureInfo("en-US")));
        Assert.Same(
            DependencyProperty.UnsetValue,
            _converter.Convert(new WallpaperState { BackgroundImagePath = "missing.jpg" }, typeof(BitmapSource), "128", CultureInfo.InvariantCulture));
    }

    [Fact]
    public void Convert_ValidWallpaper_DecodesBoundedFrozenThumbnail()
    {
        string path = Path.Combine(AppContext.BaseDirectory, "Resources", "Wallpapers", "anime-sky-city.jpg");

        object result = _converter.Convert(
            new WallpaperState { BackgroundImagePath = path },
            typeof(BitmapSource),
            "128",
            CultureInfo.InvariantCulture);

        BitmapSource image = Assert.IsAssignableFrom<BitmapSource>(result);
        Assert.True(image.IsFrozen);
        Assert.Equal(128, image.PixelWidth);
        Assert.InRange(image.PixelHeight, 70, 73);
    }

    [Fact]
    public void ImageSourceBindings_UseSafeWallpaperConverter()
    {
        string root = FindRepositoryRoot();
        string editor = File.ReadAllText(Path.Combine(root, "WallpaperEditorWindow.xaml"));
        string gallery = File.ReadAllText(Path.Combine(root, "Views", "WallpapersView.xaml"));

        Assert.Contains("Source=\"{Binding Converter={StaticResource WallpaperImageSourceConverter}", editor, StringComparison.Ordinal);
        Assert.Contains("Source=\"{Binding Wallpaper, Converter={StaticResource WallpaperImageSourceConverter}", gallery, StringComparison.Ordinal);
        Assert.DoesNotContain("Source=\"{Binding BackgroundImagePath}\"", editor, StringComparison.Ordinal);
        Assert.DoesNotContain("Source=\"{Binding PreviewImagePath}\"", gallery, StringComparison.Ordinal);
    }

    private static string FindRepositoryRoot()
    {
        DirectoryInfo? directory = new(AppContext.BaseDirectory);
        while (directory != null && !File.Exists(Path.Combine(directory.FullName, "NewDesk.csproj")))
            directory = directory.Parent;
        return directory?.FullName ?? throw new DirectoryNotFoundException("NewDesk repository root was not found.");
    }
}
