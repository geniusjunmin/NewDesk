using NewDesk.Models;
using NewDesk.Models.Ai;
using NewDesk.Models.Ai.Configuration;
using NewDesk.Services.Ai.Configuration;
using Xunit;

namespace NewDesk.Tests;

public sealed class DynamicRefreshTests
{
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
