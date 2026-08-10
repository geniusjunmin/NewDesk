using System.IO;
using System.Text.Json;
using NewDesk.Models;
using NewDesk.Models.Ai.Configuration;
using NewDesk.Services;
using NewDesk.Services.Ai.Configuration;
using Xunit;

namespace NewDesk.Tests;

public sealed class AiWallpaperAssetTests : IDisposable
{
    private readonly string _testRoot = Path.Combine(Path.GetTempPath(), $"NewDeskAiAsset_{Guid.NewGuid():N}");
    private readonly string _checkpointRoot;

    public AiWallpaperAssetTests()
    {
        _checkpointRoot = Path.Combine(_testRoot, "checkpoints");
        Directory.CreateDirectory(_testRoot);
        AppEnvironment.SetTestEnvironment(_testRoot);
    }

    public void Dispose()
    {
        AppEnvironment.ResetToNormalEnvironment();
        if (Directory.Exists(_testRoot)) Directory.Delete(_testRoot, recursive: true);
    }

    [Fact]
    public async Task Wallpaper_NewImage_ReplacesOldAssetId()
    {
        string oldSource = WriteImage("old.jpg", [1, 2, 3]);
        string newSource = WriteImage("new.jpg", [9, 8, 7, 6]);
        string oldAssetId = AssertSuccess(WallpaperService.SaveWallpaperAsset(oldSource));
        var backend = new FakeBackend(StateWithAsset(oldAssetId));
        PreparedAiConfiguration prepared = PrepareNewImage(backend.CaptureState(), newSource);

        AiConfigurationApplyResult result = await Service(backend).ApplyPreparedAsync(prepared, SelectWallpaper(prepared));

        Assert.True(result.IsSuccess, result.Message);
        WallpaperState applied = Assert.Single(backend.State.Wallpapers);
        Assert.NotEqual(oldAssetId, applied.BackgroundAssetId);
        Assert.Null(applied.BackgroundImagePath);
        Assert.True(File.Exists(WallpaperService.ResolveAssetPath(applied.BackgroundImagePath, applied.BackgroundAssetId)));
        Assert.Equal(File.ReadAllBytes(newSource), File.ReadAllBytes(WallpaperService.GetAssetPath(applied.BackgroundAssetId!)));
    }

    [Fact]
    public async Task Wallpaper_DeleteOriginalAfterApply_StillWorks()
    {
        string newSource = WriteImage("external.png", [11, 22, 33, 44]);
        var backend = new FakeBackend(EmptyState());
        PreparedAiConfiguration prepared = PrepareNewImage(backend.CaptureState(), newSource);

        AiConfigurationApplyResult result = await Service(backend).ApplyPreparedAsync(prepared, SelectWallpaper(prepared));
        Assert.True(result.IsSuccess, result.Message);
        string managedPath = WallpaperService.ResolveAssetPath(
            Assert.Single(backend.State.Wallpapers).BackgroundImagePath,
            Assert.Single(backend.State.Wallpapers).BackgroundAssetId);
        File.Delete(newSource);

        Assert.True(File.Exists(managedPath));
        Assert.Equal(new byte[] { 11, 22, 33, 44 }, File.ReadAllBytes(managedPath));
    }

    [Fact]
    public void Wallpaper_Cancel_DoesNotPersistAsset()
    {
        string newSource = WriteImage("cancel.jpg", [4, 5, 6]);
        int before = AssetCount();

        PreparedAiConfiguration prepared = PrepareNewImage(EmptyState(), newSource);

        Assert.Equal(newSource, prepared.PendingLocalBackgroundPath);
        Assert.Equal(before, AssetCount());
    }

    [Fact]
    public async Task Wallpaper_ApplyFailure_RemovesOrphanAsset()
    {
        string newSource = WriteImage("rollback.jpg", [7, 7, 7]);
        var backend = new FakeBackend(EmptyState()) { FailFirstApply = true };
        PreparedAiConfiguration prepared = PrepareNewImage(backend.CaptureState(), newSource);
        int before = AssetCount();

        AiConfigurationApplyResult result = await Service(backend).ApplyPreparedAsync(prepared, SelectWallpaper(prepared));

        Assert.False(result.IsSuccess);
        Assert.True(result.RolledBack);
        Assert.Equal(before, AssetCount());
    }

    private PreparedAiConfiguration PrepareNewImage(AiConfigurationState state, string sourcePath)
    {
        var draft = new WallpaperState
        {
            Name = "AI Image",
            DesignWidth = 1920,
            DesignHeight = 1080,
            BackgroundMode = WallpaperBackgroundMode.Image,
            BackgroundImagePath = sourcePath,
            BackgroundAssetId = null,
            TextElements = [new TextElementState { Text = "Preview", X = 100, Y = 100 }]
        };
        AiConfigurationPreparationResult result = new AiConfigurationPreparationService().PrepareExactWallpaper(
            draft,
            state,
            AiSetupMode.WallpaperOnly,
            sourcePath);
        return Assert.IsType<PreparedAiConfiguration>(result.Prepared);
    }

    private AiConfigurationApplyService Service(FakeBackend backend) => new(
        backend,
        new AiConfigurationCheckpointService(_checkpointRoot),
        new AiConfigurationPlanValidator());

    private static AiConfigurationApplyOptions SelectWallpaper(PreparedAiConfiguration prepared) => new()
    {
        UserApproved = true,
        SelectedComponents = prepared.Diff.Select(item => item.SelectionKey).ToHashSet(StringComparer.Ordinal)
    };

    private static AiConfigurationState EmptyState() => new()
    {
        Settings = new AppSettings { EnableWallpaper = false }
    };

    private static AiConfigurationState StateWithAsset(string assetId) => new()
    {
        Settings = new AppSettings
        {
            EnableWallpaper = true,
            CurrentWallpaperName = "AI Image"
        },
        Wallpapers =
        [
            new WallpaperState
            {
                Name = "AI Image",
                BackgroundMode = WallpaperBackgroundMode.Image,
                BackgroundAssetId = assetId
            }
        ]
    };

    private string WriteImage(string name, byte[] bytes)
    {
        string path = Path.Combine(_testRoot, name);
        File.WriteAllBytes(path, bytes);
        return path;
    }

    private static string AssertSuccess(OperationResult<string> result)
    {
        Assert.True(result.IsSuccess, result.Message);
        return Assert.IsType<string>(result.Value);
    }

    private static int AssetCount()
    {
        string directory = Path.Combine(AppDataPath.DataFolder, "Wallpapers", "Assets");
        return Directory.Exists(directory) ? Directory.GetFiles(directory).Length : 0;
    }

    private sealed class FakeBackend : IAiConfigurationBackend
    {
        public FakeBackend(AiConfigurationState state) => State = Clone(state);
        public AiConfigurationState State { get; private set; }
        public bool FailFirstApply { get; init; }
        private int _applyCount;

        public AiConfigurationState CaptureState() => Clone(State);

        public Task ApplyStateAsync(AiConfigurationState state, CancellationToken cancellationToken)
        {
            _applyCount++;
            if (FailFirstApply && _applyCount == 1) throw new IOException("simulated apply failure");
            State = Clone(state);
            return Task.CompletedTask;
        }

        private static AiConfigurationState Clone(AiConfigurationState state) =>
            JsonSerializer.Deserialize<AiConfigurationState>(JsonSerializer.Serialize(state))!;
    }
}
