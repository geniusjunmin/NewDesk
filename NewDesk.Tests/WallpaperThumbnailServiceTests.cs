using System.Diagnostics;
using System.IO;
using NewDesk.Services;
using Xunit;

namespace NewDesk.Tests;

public sealed class WallpaperThumbnailServiceTests
{
    [Fact]
    public async Task GetAsync_DecodesOffCallerPathAndCachesFrozenThumbnail()
    {
        WallpaperThumbnailService.ClearCache();
        string path = Path.Combine(AppContext.BaseDirectory, "Resources", "Wallpapers", "anime-sky-city.jpg");

        var stopwatch = Stopwatch.StartNew();
        Task<System.Windows.Media.Imaging.BitmapSource?> firstTask = WallpaperThumbnailService.GetAsync(path, 320);
        stopwatch.Stop();
        var first = await firstTask;
        var second = await WallpaperThumbnailService.GetAsync(path, 320);

        Assert.True(stopwatch.ElapsedMilliseconds < 100, $"GetAsync blocked for {stopwatch.ElapsedMilliseconds} ms.");
        Assert.NotNull(first);
        Assert.True(first.IsFrozen);
        Assert.Equal(320, first.PixelWidth);
        Assert.Same(first, second);
        Assert.Equal(1, WallpaperThumbnailService.CachedCount);
    }

    [Fact]
    public async Task GetAsync_MissingPathCompletesWithoutDecode()
    {
        WallpaperThumbnailService.ClearCache();

        var result = await WallpaperThumbnailService.GetAsync("missing-wallpaper.jpg", 320);

        Assert.Null(result);
        Assert.Equal(0, WallpaperThumbnailService.CachedCount);
    }

    [Fact]
    public void NavigationRefreshesWallpaperDataAndKeepsThumbnailLoadingLazy()
    {
        string root = FindRepositoryRoot();
        string mainWindow = File.ReadAllText(Path.Combine(root, "MainWindow.xaml.cs"));
        string wallpaperView = File.ReadAllText(Path.Combine(root, "Views", "WallpapersView.xaml.cs"));

        Assert.Contains("_wallpapersView.Value.RefreshData();", mainWindow, StringComparison.Ordinal);
        Assert.Contains("public void RefreshData()", wallpaperView, StringComparison.Ordinal);
        Assert.Contains("editor.ShowDialog();", wallpaperView, StringComparison.Ordinal);
        Assert.Contains("RefreshData();", wallpaperView, StringComparison.Ordinal);
        Assert.DoesNotContain("Loaded +=", wallpaperView, StringComparison.Ordinal);
        Assert.Contains("item.PreviewImage == null", wallpaperView, StringComparison.Ordinal);
    }

    private static string FindRepositoryRoot()
    {
        DirectoryInfo? directory = new(AppContext.BaseDirectory);
        while (directory != null && !File.Exists(Path.Combine(directory.FullName, "NewDesk.csproj")))
            directory = directory.Parent;
        return directory?.FullName ?? throw new DirectoryNotFoundException("NewDesk repository root was not found.");
    }
}
