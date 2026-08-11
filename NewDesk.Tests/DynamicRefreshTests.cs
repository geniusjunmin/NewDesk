using NewDesk.Models;
using NewDesk.Models.DynamicData;
using NewDesk.Services;
using NewDesk.Services.DynamicData;
using Xunit;

namespace NewDesk.Tests;

public sealed class DynamicRefreshTests
{
    [Fact]
    public void WizardAddDataSource_EnablesRecommendedWallpaperRefresh()
    {
        var wallpaper = new WallpaperState();
        var source = new DynamicDataSource { Id = "gold", Name = "今日金价", RefreshIntervalMinutes = 5 };

        new WallpaperWizardContentService().AddDataSource(wallpaper, source);

        Assert.Equal(5, wallpaper.RefreshIntervalMinutes);
    }

    [Fact]
    public void BrowserSource_UsesSafeWallpaperRefreshMinimum()
    {
        var wallpaper = new WallpaperState();
        var source = new DynamicDataSource
        {
            Id = "browser",
            Name = "网页数据",
            RefreshIntervalMinutes = 5,
            Recipe = new DynamicExtractionRecipe { AcquisitionKind = DynamicDataAcquisitionKind.BrowserDom }
        };

        int interval = WallpaperDynamicRefreshPolicy.ApplySourceRecommendation(wallpaper, source);

        Assert.Equal(15, interval);
    }

    [Fact]
    public void WallpaperRefresh_SynchronizesBoundSourceCacheWithoutSlowingExistingSource()
    {
        var wallpaper = new WallpaperState
        {
            TextElements = [new TextElementState { DynamicType = "DataSource", DataSourceId = "gold", IsVisible = true }]
        };
        var source = new DynamicDataSource { Id = "gold", Name = "今日金价", RefreshIntervalMinutes = 0, CacheTtlMinutes = 15 };

        bool changed = WallpaperDynamicRefreshPolicy.SynchronizeBoundSources(wallpaper, [source], 5);

        Assert.True(changed);
        Assert.Equal(5, source.RefreshIntervalMinutes);
        Assert.Equal(5, source.CacheTtlMinutes);

        source.RefreshIntervalMinutes = 1;
        changed = WallpaperDynamicRefreshPolicy.SynchronizeBoundSources(wallpaper, [source], 15);
        Assert.False(changed);
        Assert.Equal(1, source.RefreshIntervalMinutes);
        Assert.Equal(5, source.CacheTtlMinutes);
    }
}
