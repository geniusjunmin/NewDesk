using System.IO;
using NewDesk.Models;
using NewDesk.Services;
using Xunit;

namespace NewDesk.Tests;

public sealed class WallpaperRotationResultTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), $"NewDeskRotation_{Guid.NewGuid():N}");

    public WallpaperRotationResultTests()
    {
        AppEnvironment.SetTestEnvironment(_root);
        WallpaperService.StopRotation();
    }

    public void Dispose()
    {
        WallpaperService.StopRotation();
        WallpaperService.StopAutoRefresh();
        AppEnvironment.ResetToNormalEnvironment();
        if (Directory.Exists(_root)) Directory.Delete(_root, recursive: true);
    }

    [Fact]
    public async Task RotateNext_EmptyListReturnsFailure()
    {
        OperationResult<WallpaperState> result = await WallpaperService.RotateNextCoreAsync(
            _ => Task.FromResult(OperationResult.Success()),
            () => new AppSettings(),
            _ => { });

        Assert.False(result.IsSuccess);
        Assert.Contains("没有可切换", result.Message);
    }

    [Fact]
    public async Task RotateNext_ApplyFailurePropagates()
    {
        ConfigureRotation("A", [new WallpaperState { Name = "A" }]);

        OperationResult<WallpaperState> result = await WallpaperService.RotateNextCoreAsync(
            _ => Task.FromResult(OperationResult.Fail("setter failed")),
            () => new AppSettings(),
            _ => throw new InvalidOperationException("must not save"));

        Assert.False(result.IsSuccess);
        Assert.Contains("setter failed", result.Message);
    }

    [Fact]
    public async Task RotateNext_SuccessUpdatesCurrentWallpaperName()
    {
        var wallpapers = new[]
        {
            new WallpaperState { Name = "A" },
            new WallpaperState { Name = "B" },
            new WallpaperState { Name = "C" }
        };
        ConfigureRotation("B", wallpapers);
        var settings = new AppSettings { CurrentWallpaperName = "B" };
        string? savedName = null;

        OperationResult<WallpaperState> result = await WallpaperService.RotateNextCoreAsync(
            _ => Task.FromResult(OperationResult.Success()),
            () => settings,
            updated => savedName = updated.CurrentWallpaperName);

        Assert.True(result.IsSuccess, result.Message);
        Assert.Equal("C", result.Value!.Name);
        Assert.Equal("C", savedName);
    }

    [Fact]
    public async Task RemoveWallpaperFromRuntime_ExcludesDeletedWallpaperFromRotation()
    {
        var first = new WallpaperState { Name = "A" };
        var deleted = new WallpaperState { Name = "B" };
        var last = new WallpaperState { Name = "C" };
        ConfigureRotation(first.Name, [first, deleted, last]);

        WallpaperService.RemoveWallpaperFromRuntime(deleted);
        WallpaperState? applied = null;
        OperationResult<WallpaperState> result = await WallpaperService.RotateNextCoreAsync(
            state =>
            {
                applied = state;
                return Task.FromResult(OperationResult.Success());
            },
            SettingsService.LoadSettings,
            SettingsService.SaveSettings);

        Assert.True(result.IsSuccess, result.Message);
        Assert.Same(last, applied);
        Assert.NotSame(deleted, applied);
    }

    [Fact]
    public void WallpaperDeletion_UpdatesTheRuntimeRotationSnapshot()
    {
        string viewPath = Path.Combine(FindRepositoryRoot(), "Views", "WallpapersView.xaml.cs");
        string view = File.ReadAllText(viewPath);

        Assert.Contains("WallpaperService.RemoveWallpaperFromRuntime(state);", view, StringComparison.Ordinal);
    }

    private static void ConfigureRotation(string currentName, IEnumerable<WallpaperState> wallpapers)
    {
        SettingsService.SaveSettings(new AppSettings { CurrentWallpaperName = currentName });
        WallpaperService.StartRotation(wallpapers.ToList(), 60, WallpaperRotationMode.Sequential);
    }

    private static string FindRepositoryRoot()
    {
        DirectoryInfo? directory = new(AppContext.BaseDirectory);
        while (directory != null && !File.Exists(Path.Combine(directory.FullName, "NewDesk.csproj")))
            directory = directory.Parent;
        return directory?.FullName ?? throw new DirectoryNotFoundException("NewDesk repository root was not found.");
    }
}
