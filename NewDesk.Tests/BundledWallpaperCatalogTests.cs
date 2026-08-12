using System.IO;
using System.Windows.Media.Imaging;
using NewDesk.Models;
using NewDesk.Services;
using Xunit;

namespace NewDesk.Tests;

public sealed class BundledWallpaperCatalogTests
{
    [Fact]
    public void DefaultCatalog_ContainsEightUnique4KRedistributableAssets()
    {
        List<WallpaperState> presets = WallpaperService.GetDefaultPresets();

        Assert.Equal(8, presets.Count);
        Assert.Equal(8, presets.Select(item => item.BuiltInId).Distinct(StringComparer.OrdinalIgnoreCase).Count());
        Assert.All(presets, preset =>
        {
            Assert.False(string.IsNullOrWhiteSpace(preset.BuiltInId));
            Assert.Equal(WallpaperBackgroundMode.Image, preset.BackgroundMode);
            Assert.Equal(WallpaperImageFitMode.Cover, preset.BackgroundImageFitMode);
            Assert.Equal(3840, preset.DesignWidth);
            Assert.Equal(2160, preset.DesignHeight);
            Assert.True(File.Exists(preset.BackgroundImagePath), $"Missing bundled wallpaper: {preset.BackgroundImagePath}");

            using FileStream stream = File.OpenRead(preset.BackgroundImagePath!);
            BitmapFrame frame = BitmapFrame.Create(stream, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
            Assert.Equal(3840, frame.PixelWidth);
            Assert.Equal(2160, frame.PixelHeight);
        });
    }

    [Fact]
    public void MergeBuiltInWallpapers_PreservesUserItemsAndDoesNotDuplicateExistingBuiltIns()
    {
        var user = new WallpaperState { Name = "User wallpaper" };
        List<WallpaperState> builtIns = WallpaperService.GetDefaultPresets();
        WallpaperState existing = WallpaperEditorSession.DeepClone(builtIns[0]);
        existing.Name = "Customized built-in";

        List<WallpaperState> merged = WallpaperService.MergeBuiltInWallpapers([user, existing], builtIns);

        Assert.Same(user, merged[0]);
        Assert.Same(existing, merged[1]);
        Assert.Equal(9, merged.Count);
        Assert.Equal(8, merged.Where(item => item.BuiltInId != null)
            .Select(item => item.BuiltInId)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Count());
        Assert.Equal("Customized built-in", merged.Single(item => item.BuiltInId == existing.BuiltInId).Name);
    }

    [Fact]
    public void EditorCommit_PreservesBuiltInIdentity()
    {
        var original = new WallpaperState { BuiltInId = "misty-forest", Name = "Original" };
        var session = new WallpaperEditorSession(original);
        session.WorkingWallpaper.Name = "Edited";

        session.Commit();

        Assert.Equal("misty-forest", original.BuiltInId);
        Assert.Equal("Edited", original.Name);
    }
}
