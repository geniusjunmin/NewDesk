using System.IO;
using NewDesk.Models;
using NewDesk.Services;
using Xunit;

namespace NewDesk.Tests;

public sealed class WallpaperGalleryPresentationTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), $"newdesk-gallery-{Guid.NewGuid():N}");

    public WallpaperGalleryPresentationTests()
    {
        Directory.CreateDirectory(_root);
        AppEnvironment.SetTestEnvironment(_root);
        AppDataPath.Initialize();
    }

    public void Dispose()
    {
        AppEnvironment.ResetToNormalEnvironment();
        if (Directory.Exists(_root)) Directory.Delete(_root, recursive: true);
    }

    [Fact]
    public void CreateItems_ResolvesBothImportedAssetsAndDirectPaths()
    {
        string imported = Path.Combine(AppDataPath.WallpapersAssetsFolder, "asset.jpg");
        string direct = Path.Combine(_root, "direct.jpg");
        File.WriteAllText(imported, "asset");
        File.WriteAllText(direct, "direct");
        WallpaperState[] wallpapers =
        [
            new() { Name = "Imported", BackgroundAssetId = "asset.jpg" },
            new() { Name = "Direct", BackgroundImagePath = direct }
        ];

        IReadOnlyList<WallpaperGalleryItem> items = WallpaperGalleryPresentationService.CreateItems(wallpapers, null);

        Assert.Equal(imported, items[0].PreviewImagePath);
        Assert.Equal(direct, items[1].PreviewImagePath);
    }

    [Fact]
    public void CreateItems_MarksOnlyFirstExactCurrentName()
    {
        WallpaperState[] wallpapers =
        [
            new() { Name = "Other" },
            new() { Name = "Current" },
            new() { Name = "Current" }
        ];

        IReadOnlyList<WallpaperGalleryItem> items = WallpaperGalleryPresentationService.CreateItems(wallpapers, "Current");

        Assert.False(items[0].IsCurrent);
        Assert.True(items[1].IsCurrent);
        Assert.False(items[2].IsCurrent);
        Assert.Single(items, item => item.IsCurrent);
    }

    [Fact]
    public void CreateItems_WithNoCurrentWallpaper_HidesEveryBadge()
    {
        WallpaperState[] wallpapers = [new() { Name = "One" }, new() { Name = "Two" }];

        IReadOnlyList<WallpaperGalleryItem> items = WallpaperGalleryPresentationService.CreateItems(wallpapers, null);

        Assert.All(items, item => Assert.False(item.IsCurrent));
    }
}
