using System.IO;
using System.Text.Json;
using NewDesk.Models;
using NewDesk.Models.Ai.Configuration;
using NewDesk.Services.Ai.Configuration;
using Xunit;

namespace NewDesk.Tests;

public sealed class PreparedConfigurationTests : IDisposable
{
    private readonly string _checkpointRoot = Path.Combine(Path.GetTempPath(), $"NewDeskPrepared_{Guid.NewGuid():N}");

    public void Dispose()
    {
        if (Directory.Exists(_checkpointRoot)) Directory.Delete(_checkpointRoot, recursive: true);
    }

    [Fact]
    public void Prepare_DoesNotMutateOrPersistInputState()
    {
        AiConfigurationState state = InitialState();
        string before = JsonSerializer.Serialize(state);

        AiConfigurationPreparationResult result = Prepare(WeatherWallpaperPlan(), state);

        Assert.True(result.IsSuccess, result.Error);
        Assert.Equal(before, JsonSerializer.Serialize(state));
        Assert.Single(state.Wallpapers);
        Assert.Empty(state.DynamicDataSources);
    }

    [Fact]
    public void Prepare_ResolvesDraftRefOnceIntoWallpaperCandidate()
    {
        AiConfigurationPreparationResult result = Prepare(WeatherWallpaperPlan(), InitialState());

        PreparedAiConfiguration prepared = Assert.IsType<PreparedAiConfiguration>(result.Prepared);
        string actualId = prepared.DynamicDataReferenceMap["weather_london"];
        Assert.True(Guid.TryParseExact(actualId, "N", out _));
        Assert.Equal(actualId, Assert.Single(prepared.PreparedWallpaper!.TextElements).DataSourceId);
        Assert.Contains(prepared.CandidateState.DynamicDataSources, source => source.Id == actualId);
    }

    [Fact]
    public async Task PreparedWallpaper_PreviewEqualsApplied()
    {
        var backend = new FakeBackend(InitialState());
        PreparedAiConfiguration prepared = Assert.IsType<PreparedAiConfiguration>(
            Prepare(WeatherWallpaperPlan(), backend.CaptureState()).Prepared);
        string expected = JsonSerializer.Serialize(prepared.PreparedWallpaper);
        var service = Service(backend);

        AiConfigurationApplyResult result = await service.ApplyPreparedAsync(prepared, ApprovedAll(prepared));

        Assert.True(result.IsSuccess, result.Message);
        WallpaperState applied = Assert.Single(backend.State.Wallpapers, wallpaper => wallpaper.Name == "AI Weather");
        Assert.Equal(expected, JsonSerializer.Serialize(applied));
        Assert.Equal(
            prepared.DynamicDataReferenceMap["weather_london"],
            Assert.Single(applied.TextElements).DataSourceId);
    }

    [Fact]
    public async Task ApplyPrepared_StateChangedAfterPreview_IsRejected()
    {
        var backend = new FakeBackend(InitialState());
        PreparedAiConfiguration prepared = Assert.IsType<PreparedAiConfiguration>(
            Prepare(WeatherWallpaperPlan(), backend.CaptureState()).Prepared);
        backend.State.Settings.Theme = ThemeMode.Dark;
        var service = Service(backend);

        AiConfigurationApplyResult result = await service.ApplyPreparedAsync(prepared, ApprovedAll(prepared));

        Assert.False(result.IsSuccess);
        Assert.False(result.Applied);
        Assert.Equal(0, backend.ApplyCount);
        Assert.Contains("发生了变化", result.Message);
    }

    private static AiConfigurationPreparationResult Prepare(AiConfigurationPlan plan, AiConfigurationState state) =>
        new AiConfigurationPreparationService().Prepare(plan, state, AiSetupMode.SmartApply, []);

    private AiConfigurationApplyService Service(FakeBackend backend) => new(
        backend,
        new AiConfigurationCheckpointService(_checkpointRoot),
        new AiConfigurationPlanValidator());

    private static AiConfigurationApplyOptions ApprovedAll(PreparedAiConfiguration prepared) => new()
    {
        UserApproved = true,
        PrivacyChangesApproved = true,
        SelectedComponents = prepared.Diff.Select(item => item.SelectionKey).ToHashSet(StringComparer.Ordinal)
    };

    internal static AiConfigurationState InitialState() => new()
    {
        Settings = new AppSettings
        {
            Theme = ThemeMode.System,
            EnableWallpaper = false,
            EnableDynamicInfo = false,
            CurrentWallpaperName = "Original"
        },
        Wallpapers = [new WallpaperState { Name = "Original", DesignWidth = 1920, DesignHeight = 1080 }]
    };

    internal static AiConfigurationPlan WeatherWallpaperPlan() => new()
    {
        Title = "Weather desktop",
        Settings = new AppSettingsPatch { Theme = ThemeMode.Dark },
        DynamicDataDrafts =
        [
            new DynamicDataDraft
            {
                DraftRef = "weather_london",
                Kind = DynamicDataDraftKind.WeatherPreset,
                Name = "London weather",
                Preset = "Weather",
                City = "London",
                RefreshIntervalMinutes = 30
            }
        ],
        Wallpaper = new WallpaperDesignPlan
        {
            Name = "AI Weather",
            Background = new WallpaperBackgroundPlan { Mode = WallpaperPlanBackgroundMode.Solid },
            Elements =
            [
                new WallpaperElementPlan
                {
                    ElementType = "DataSource",
                    DataSourceRef = "weather_london",
                    Anchor = WallpaperAnchor.BottomRight,
                    Text = "London: 18°C"
                }
            ]
        }
    };

    internal sealed class FakeBackend : IAiConfigurationBackend
    {
        public FakeBackend(AiConfigurationState initial) => State = Clone(initial);
        public AiConfigurationState State { get; set; }
        public int ApplyCount { get; private set; }

        public AiConfigurationState CaptureState() => Clone(State);

        public Task ApplyStateAsync(AiConfigurationState state, CancellationToken cancellationToken)
        {
            ApplyCount++;
            State = Clone(state);
            return Task.CompletedTask;
        }

        private static AiConfigurationState Clone(AiConfigurationState state) =>
            JsonSerializer.Deserialize<AiConfigurationState>(JsonSerializer.Serialize(state))!;
    }
}
