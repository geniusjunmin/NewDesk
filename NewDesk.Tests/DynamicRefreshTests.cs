using NewDesk.Models;
using NewDesk.Models.Ai;
using NewDesk.Models.Ai.Configuration;
using NewDesk.Models.DynamicData;
using NewDesk.Services.Ai.Configuration;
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
        var source = new DynamicDataSource
        {
            Id = "gold",
            Name = "今日金价",
            RefreshIntervalMinutes = 5
        };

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
    public void CloudAiWithoutBackgroundPermission_DoesNotEnableWallpaperRefresh()
    {
        var wallpaper = new WallpaperState();
        var source = new DynamicDataSource
        {
            Id = "ai",
            Name = "AI 摘要",
            Type = DynamicDataSourceType.AiText,
            RefreshIntervalMinutes = 15,
            AllowBackgroundCloudRequests = false
        };

        int interval = WallpaperDynamicRefreshPolicy.ApplySourceRecommendation(wallpaper, source);

        Assert.Equal(0, interval);
        Assert.Equal(0, wallpaper.RefreshIntervalMinutes);
    }

    [Fact]
    public void WallpaperRefresh_SynchronizesBoundSourceCacheWithoutSlowingExistingSource()
    {
        var wallpaper = new WallpaperState
        {
            TextElements =
            [
                new TextElementState
                {
                    DynamicType = "DataSource",
                    DataSourceId = "gold",
                    IsVisible = true
                }
            ]
        };
        var source = new DynamicDataSource
        {
            Id = "gold",
            Name = "今日金价",
            RefreshIntervalMinutes = 0,
            CacheTtlMinutes = 15
        };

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

    [Fact]
    public void BoundDataSource_DerivesWallpaperRefresh()
    {
        AiConfigurationPlan plan = PreparedConfigurationTests.WeatherWallpaperPlan();
        plan.Wallpaper!.RefreshIntervalMinutes = 0;

        AiConfigurationPreparationResult result = new AiConfigurationPreparationService().Prepare(
            plan,
            PreparedConfigurationTests.InitialState(),
            AiSetupMode.SmartApply,
            []);

        PreparedAiConfiguration prepared = Assert.IsType<PreparedAiConfiguration>(result.Prepared);
        Assert.Equal(30, prepared.PreparedWallpaper!.RefreshIntervalMinutes);
    }

    [Fact]
    public void CloudAiTextWithoutBackgroundAuthorization_DoesNotEnableRefreshLoop()
    {
        var provider = new AiProviderConfig
        {
            ProviderId = "cloud",
            BaseUrl = "https://example.com/v1",
            SelectedModel = "model",
            IsEnabled = true
        };
        var plan = new AiConfigurationPlan
        {
            Title = "Quote",
            DynamicDataDrafts =
            [
                new DynamicDataDraft
                {
                    DraftRef = "quote",
                    Kind = DynamicDataDraftKind.AiText,
                    Name = "Daily quote",
                    ProviderId = "cloud",
                    ModelId = "model",
                    AiPrompt = "One short sentence",
                    RefreshIntervalMinutes = 15
                }
            ],
            Wallpaper = new WallpaperDesignPlan
            {
                Name = "Quote wallpaper",
                RefreshIntervalMinutes = 0,
                Elements = [new WallpaperElementPlan { ElementType = "DataSource", DataSourceRef = "quote" }]
            }
        };

        AiConfigurationPreparationResult result = new AiConfigurationPreparationService().Prepare(
            plan,
            PreparedConfigurationTests.InitialState(),
            AiSetupMode.SmartApply,
            [provider]);

        PreparedAiConfiguration prepared = Assert.IsType<PreparedAiConfiguration>(result.Prepared);
        Assert.Equal(0, prepared.PreparedWallpaper!.RefreshIntervalMinutes);
        Assert.Contains(prepared.Warnings, warning => warning.Contains("后台 Cloud AI 授权"));
    }
}
