using System.IO;
using NewDesk.Models;
using NewDesk.Models.Ai;
using NewDesk.Models.Ai.Configuration;
using NewDesk.Services.Ai.Configuration;
using Xunit;

namespace NewDesk.Tests;

public sealed class SmartSetupSelectionTests : IDisposable
{
    private readonly string _checkpointRoot = Path.Combine(Path.GetTempPath(), $"NewDeskSelection_{Guid.NewGuid():N}");

    public void Dispose()
    {
        if (Directory.Exists(_checkpointRoot)) Directory.Delete(_checkpointRoot, recursive: true);
    }

    [Fact]
    public async Task SmartSetup_UncheckedWallpaper_DoesNotApply()
    {
        var backend = new PreparedConfigurationTests.FakeBackend(PreparedConfigurationTests.InitialState());
        PreparedAiConfiguration prepared = Prepare(PreparedConfigurationTests.WeatherWallpaperPlan(), backend.CaptureState());
        string themeKey = prepared.Diff.Single(item => item.PropertyName == nameof(AppSettingsPatch.Theme)).SelectionKey;

        AiConfigurationApplyResult result = await Service(backend).ApplyPreparedAsync(
            prepared,
            Selected(themeKey));

        Assert.True(result.IsSuccess, result.Message);
        Assert.Equal(ThemeMode.Dark, backend.State.Settings.Theme);
        Assert.False(backend.State.Settings.EnableWallpaper);
        Assert.Equal("Original", backend.State.Settings.CurrentWallpaperName);
        Assert.DoesNotContain(backend.State.Wallpapers, wallpaper => wallpaper.Name == "AI Weather");
    }

    [Fact]
    public async Task SmartSetup_UncheckedDynamicDraft_DoesNotApply()
    {
        var backend = new PreparedConfigurationTests.FakeBackend(PreparedConfigurationTests.InitialState());
        AiConfigurationPlan plan = PreparedConfigurationTests.WeatherWallpaperPlan();
        plan.Wallpaper = null;
        PreparedAiConfiguration prepared = Prepare(plan, backend.CaptureState());
        string themeKey = prepared.Diff.Single(item => item.PropertyName == nameof(AppSettingsPatch.Theme)).SelectionKey;

        AiConfigurationApplyResult result = await Service(backend).ApplyPreparedAsync(
            prepared,
            Selected(themeKey));

        Assert.True(result.IsSuccess, result.Message);
        Assert.Empty(backend.State.DynamicDataSources);
        Assert.False(backend.State.Settings.EnableDynamicInfo);
    }

    [Fact]
    public async Task Wallpaper_DependencyUnchecked_ReturnsErrorWithoutWriting()
    {
        var backend = new PreparedConfigurationTests.FakeBackend(PreparedConfigurationTests.InitialState());
        PreparedAiConfiguration prepared = Prepare(PreparedConfigurationTests.WeatherWallpaperPlan(), backend.CaptureState());
        string wallpaperKey = prepared.Diff.Single(item => item.ComponentType == ConfigurationComponentType.Wallpaper).SelectionKey;

        AiConfigurationApplyResult result = await Service(backend).ApplyPreparedAsync(
            prepared,
            Selected(wallpaperKey));

        Assert.False(result.IsSuccess);
        Assert.Equal(0, backend.ApplyCount);
        Assert.Contains("依赖动态数据", result.Message);
    }

    [Fact]
    public async Task SafeApply_DoesNotBypassComponentRisk()
    {
        var provider = new AiProviderConfig
        {
            ProviderId = "cloud",
            Name = "Cloud",
            BaseUrl = "https://example.com/v1",
            SelectedModel = "model"
        };
        var plan = new AiConfigurationPlan
        {
            Title = "Cloud text",
            DynamicDataDrafts =
            [
                new DynamicDataDraft
                {
                    DraftRef = "daily_quote",
                    Kind = DynamicDataDraftKind.AiText,
                    Name = "Daily quote",
                    ProviderId = "cloud",
                    ModelId = "model",
                    AiPrompt = "Write one short sentence",
                    RefreshIntervalMinutes = 30
                }
            ]
        };
        var backend = new PreparedConfigurationTests.FakeBackend(PreparedConfigurationTests.InitialState());
        PreparedAiConfiguration prepared = Prepare(plan, backend.CaptureState(), [provider]);
        ConfigurationDiffItem dynamicItem = Assert.Single(prepared.Diff, item =>
            item.ComponentType == ConfigurationComponentType.DynamicData);
        Assert.Equal(ConfigurationRiskLevel.Medium, dynamicItem.RiskLevel);

        AiConfigurationApplyResult result = await Service(backend).ApplyPreparedAsync(
            prepared,
            new AiConfigurationApplyOptions
            {
                UserApproved = true,
                ApplyOnlyLowRisk = true,
                SelectedComponents = [dynamicItem.SelectionKey]
            });

        Assert.True(result.IsSuccess);
        Assert.False(result.Applied);
        Assert.Empty(backend.State.DynamicDataSources);
        Assert.Equal(0, backend.ApplyCount);
    }

    private static PreparedAiConfiguration Prepare(
        AiConfigurationPlan plan,
        AiConfigurationState state,
        IEnumerable<AiProviderConfig>? providers = null)
    {
        AiConfigurationPreparationResult result = new AiConfigurationPreparationService().Prepare(
            plan,
            state,
            AiSetupMode.SmartApply,
            providers ?? []);
        return Assert.IsType<PreparedAiConfiguration>(result.Prepared);
    }

    private AiConfigurationApplyService Service(PreparedConfigurationTests.FakeBackend backend) => new(
        backend,
        new AiConfigurationCheckpointService(_checkpointRoot),
        new AiConfigurationPlanValidator());

    private static AiConfigurationApplyOptions Selected(params string[] keys) => new()
    {
        UserApproved = true,
        SelectedComponents = keys.ToHashSet(StringComparer.Ordinal)
    };
}
