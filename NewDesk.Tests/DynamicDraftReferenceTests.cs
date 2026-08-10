using NewDesk.Models;
using NewDesk.Models.Ai.Configuration;
using NewDesk.Services.Ai.Configuration;
using Xunit;

namespace NewDesk.Tests;

public sealed class DynamicDraftReferenceTests
{
    private readonly AiConfigurationPlanValidator _validator = new();

    [Fact]
    public void NewWeatherDraft_WallpaperReference_Validates()
    {
        var plan = PlanWithWeather("weather_london");

        var result = _validator.Validate(plan, new AiConfigurationSnapshot(), AiSetupMode.SmartApply);

        Assert.True(result.IsValid, string.Join(Environment.NewLine, result.Errors));
    }

    [Fact]
    public void DraftRef_DuplicateRejected()
    {
        var plan = PlanWithWeather("weather_london");
        plan.DynamicDataDrafts.Add(new DynamicDataDraft
        {
            DraftRef = "weather_london",
            Kind = DynamicDataDraftKind.WeatherPreset,
            Name = "Second weather",
            Preset = "Weather",
            City = "Paris"
        });

        var result = _validator.Validate(plan, new AiConfigurationSnapshot(), AiSetupMode.SmartApply);

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, error => error.Contains("DraftRef") && error.Contains("重复"));
    }

    [Fact]
    public void DraftRef_CannotOverwriteExistingId()
    {
        var plan = PlanWithWeather("existing-source");
        var snapshot = new AiConfigurationSnapshot
        {
            DynamicDataSources = [new AiDynamicDataMetadata { Id = "existing-source" }]
        };

        var result = _validator.Validate(plan, snapshot, AiSetupMode.SmartApply);

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, error => error.Contains("覆盖已有数据源 ID"));
        Assert.Contains(result.Errors, error => error.Contains("歧义"));
    }

    [Fact]
    public void Materializer_GeneratesActualPersistentId()
    {
        var draft = new DynamicDataDraft
        {
            DraftRef = "weather_london",
            Kind = DynamicDataDraftKind.WeatherPreset,
            Name = "London weather",
            Preset = "Weather",
            City = "London"
        };

        DynamicDataMaterializationResult result = DynamicDataDraftMaterializer.Materialize([draft], []);

        DynamicDataSource source = Assert.Single(result.Sources);
        Assert.NotEqual(draft.DraftRef, source.Id);
        Assert.True(Guid.TryParseExact(source.Id, "N", out _));
        Assert.Equal(source.Id, result.ReferenceMap[draft.DraftRef]);
    }

    private static AiConfigurationPlan PlanWithWeather(string draftRef) => new()
    {
        Title = "Weather wallpaper",
        DynamicDataDrafts =
        [
            new DynamicDataDraft
            {
                DraftRef = draftRef,
                Kind = DynamicDataDraftKind.WeatherPreset,
                Name = "London weather",
                Preset = "Weather",
                City = "London",
                RefreshIntervalMinutes = 30
            }
        ],
        Wallpaper = new WallpaperDesignPlan
        {
            Elements =
            [
                new WallpaperElementPlan
                {
                    ElementType = "DataSource",
                    DataSourceRef = draftRef
                }
            ]
        }
    };
}
