using System.IO;
using NewDesk.Models;
using NewDesk.Models.Ai.Configuration;
using NewDesk.Services.Ai.Configuration;
using Xunit;

namespace NewDesk.Tests;

public sealed class AiConfigurationTransactionTests : IDisposable
{
    private readonly string _checkpointRoot = Path.Combine(Path.GetTempPath(), $"NewDeskAiConfig_{Guid.NewGuid():N}");

    public void Dispose()
    {
        if (Directory.Exists(_checkpointRoot)) Directory.Delete(_checkpointRoot, recursive: true);
    }

    [Fact]
    public async Task SuggestOnly_NeverWritesSettings()
    {
        var backend = new FakeBackend();
        var service = CreateService(backend);

        var result = await service.ApplyAsync(DarkPlan(), AiSetupMode.SuggestOnly, Approved());

        Assert.True(result.IsSuccess);
        Assert.False(result.Applied);
        Assert.Equal(0, backend.ApplyCount);
    }

    [Fact]
    public async Task SmartApply_Cancel_DoesNotWrite()
    {
        var backend = new FakeBackend();
        var service = CreateService(backend);

        var result = await service.ApplyAsync(
            DarkPlan(),
            AiSetupMode.SmartApply,
            new AiConfigurationApplyOptions { UserApproved = false });

        Assert.True(result.IsSuccess);
        Assert.False(result.Applied);
        Assert.Equal(0, backend.ApplyCount);
    }

    [Fact]
    public async Task LowRiskPlan_Applies()
    {
        var backend = new FakeBackend();
        var service = CreateService(backend);

        var result = await service.ApplyAsync(DarkPlan(), AiSetupMode.SmartApply, Approved());

        Assert.True(result.IsSuccess);
        Assert.True(result.Applied);
        Assert.Equal(ThemeMode.Dark, backend.State.Settings.Theme);
    }

    [Fact]
    public async Task HighRiskPrivacy_NotAutoApplied()
    {
        var backend = new FakeBackend();
        var service = CreateService(backend);
        var plan = new AiConfigurationPlan
        {
            Title = "Cloud",
            Settings = new AppSettingsPatch
            {
                AiNetworkMode = AiNetworkMode.AllowCloud,
                AllowAiClipboard = true
            }
        };

        var result = await service.ApplyAsync(plan, AiSetupMode.FullSafeAuto, Approved());

        Assert.True(result.IsSuccess);
        Assert.Equal(AiNetworkMode.AskBeforeCloud, backend.State.Settings.AiNetworkMode);
        Assert.False(backend.State.Settings.AllowAiClipboard);
        Assert.Contains(nameof(AppSettingsPatch.AllowAiClipboard), result.SkippedHighRiskProperties);
    }

    [Fact]
    public async Task ApplyFailure_RollsBackAll()
    {
        var backend = new FakeBackend { FailApplyNumber = 1 };
        var service = CreateService(backend);

        var result = await service.ApplyAsync(DarkPlan(), AiSetupMode.SmartApply, Approved());

        Assert.False(result.IsSuccess);
        Assert.True(result.RolledBack);
        Assert.Equal(ThemeMode.System, backend.State.Settings.Theme);
        Assert.Equal(2, backend.ApplyCount);
    }

    [Fact]
    public async Task Undo_RestoresPreviousSettings()
    {
        var backend = new FakeBackend();
        var service = CreateService(backend);
        Assert.True((await service.ApplyAsync(DarkPlan(), AiSetupMode.SmartApply, Approved())).IsSuccess);

        var undo = await service.UndoLatestAsync();

        Assert.True(undo.IsSuccess);
        Assert.Equal(ThemeMode.System, backend.State.Settings.Theme);
    }

    [Fact]
    public async Task ApplyDraft_CreatesUndoCheckpoint()
    {
        var backend = new FakeBackend();
        var checkpointService = new AiConfigurationCheckpointService(_checkpointRoot);
        var service = new AiConfigurationApplyService(backend, checkpointService, new AiConfigurationPlanValidator());
        var plan = new AiConfigurationPlan
        {
            Title = "Wallpaper",
            Wallpaper = new WallpaperDesignPlan
            {
                Name = "AI Wallpaper",
                Background = new WallpaperBackgroundPlan { Mode = WallpaperPlanBackgroundMode.Solid },
                Elements = [new WallpaperElementPlan { ElementType = "GregorianDate", Anchor = WallpaperAnchor.TopLeft }]
            }
        };

        var result = await service.ApplyAsync(plan, AiSetupMode.WallpaperOnly, Approved());

        Assert.True(result.IsSuccess);
        Assert.Single(checkpointService.GetCheckpointFiles());
        Assert.Contains(backend.State.Wallpapers, wallpaper => wallpaper.Name == "AI Wallpaper");
    }

    private AiConfigurationApplyService CreateService(FakeBackend backend) => new(
        backend,
        new AiConfigurationCheckpointService(_checkpointRoot),
        new AiConfigurationPlanValidator());

    private static AiConfigurationPlan DarkPlan() => new()
    {
        Title = "Dark",
        Settings = new AppSettingsPatch { Theme = ThemeMode.Dark }
    };

    private static AiConfigurationApplyOptions Approved() => new() { UserApproved = true };

    private sealed class FakeBackend : IAiConfigurationBackend
    {
        public AiConfigurationState State { get; private set; } = new()
        {
            Settings = new AppSettings { Theme = ThemeMode.System },
            Wallpapers = [new WallpaperState { Name = "Original" }],
            DynamicDataSources = [new DynamicDataSource { Id = "source" }]
        };

        public int ApplyCount { get; private set; }
        public int? FailApplyNumber { get; set; }

        public AiConfigurationState CaptureState() => Clone(State);

        public Task ApplyStateAsync(AiConfigurationState state, CancellationToken cancellationToken)
        {
            ApplyCount++;
            if (FailApplyNumber == ApplyCount) throw new IOException("simulated write failure");
            State = Clone(state);
            return Task.CompletedTask;
        }

        private static AiConfigurationState Clone(AiConfigurationState state)
        {
            string json = System.Text.Json.JsonSerializer.Serialize(state);
            return System.Text.Json.JsonSerializer.Deserialize<AiConfigurationState>(json)!;
        }
    }
}
