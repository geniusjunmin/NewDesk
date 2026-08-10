using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using NewDesk.Models;
using NewDesk.Models.Ai.Configuration;
using NewDesk.Services;
using NewDesk.Services.Ai.Configuration;
using Xunit;

namespace NewDesk.Tests;

public sealed class WallpaperDesignPlanTests : IDisposable
{
    private readonly string _testRoot = Path.Combine(Path.GetTempPath(), $"NewDeskWallpaperPlan_{Guid.NewGuid():N}");

    public WallpaperDesignPlanTests() => AppEnvironment.SetTestEnvironment(_testRoot);

    public void Dispose()
    {
        AppEnvironment.ResetToNormalEnvironment();
        if (Directory.Exists(_testRoot)) Directory.Delete(_testRoot, recursive: true);
    }

    [Fact]
    public void DesignPlan_UnknownFont_FallsBack()
    {
        var plan = GradientPlan();
        plan.Elements[0].FontFamily = "Definitely Missing NewDesk Font";
        var draft = WallpaperLayoutEngine.CreateDraft(plan).Draft;
        Assert.NotEqual("Definitely Missing NewDesk Font", draft.TextElements[0].FontFamily);
    }

    [Fact]
    public void DesignPlan_UnknownDataSource_Rejected()
    {
        var plan = GradientPlan();
        plan.Elements[0].ElementType = "DataSource";
        plan.Elements[0].DataSourceRef = "missing";
        var result = WallpaperLayoutEngine.CreateDraft(plan, dataSourceIds: []);
        Assert.False(result.IsValid);
    }

    [Fact]
    public void DraftGeneration_DoesNotMutateOriginal()
    {
        var plan = GradientPlan();
        string before = JsonSerializer.Serialize(plan);
        WallpaperLayoutEngine.CreateDraft(plan);
        Assert.Equal(before, JsonSerializer.Serialize(plan));
    }

    [Fact]
    public async Task Cancel_DoesNotSaveWallpaper()
    {
        WallpaperService.SaveWallpapers([new WallpaperState { Name = "Original" }]);
        byte[] before = File.ReadAllBytes(AppDataPath.WallpapersFile);
        var planner = new AiConfigurationPlanner(new FakeWallpaperClient());
        var service = new AiWallpaperDesignService(planner);

        var draft = await service.CreateDraftAsync("Create a dark desktop", null);

        Assert.True(draft.IsSuccess);
        Assert.Equal(before, File.ReadAllBytes(AppDataPath.WallpapersFile));
    }

    [Fact]
    public void GradientBackground_Renders()
    {
        WallpaperImageAnalysisTests.RunSta(() =>
        {
            var state = WallpaperLayoutEngine.CreateDraft(GradientPlan()).Draft;
            var visual = new DrawingVisual();
            using (var context = visual.RenderOpen())
                WallpaperPreviewRenderer.DrawWallpaperPreview(context, state, new Size(100, 100));
            var bitmap = new RenderTargetBitmap(100, 100, 96, 96, PixelFormats.Pbgra32);
            bitmap.Render(visual);
            byte[] topRight = new byte[4];
            byte[] bottomLeft = new byte[4];
            bitmap.CopyPixels(new Int32Rect(99, 0, 1, 1), topRight, 4, 0);
            bitmap.CopyPixels(new Int32Rect(0, 99, 1, 1), bottomLeft, 4, 0);
            Assert.NotEqual(topRight, bottomLeft);
        });
    }

    [Fact]
    public void LegacyWallpaper_NoBackgroundMode_Loads()
    {
        var state = JsonSerializer.Deserialize<WallpaperState>("{\"Name\":\"Legacy\",\"TextElements\":[]}");
        Assert.NotNull(state);
        Assert.Equal(WallpaperBackgroundMode.Auto, state!.BackgroundMode);
    }

    private static WallpaperDesignPlan GradientPlan() => new()
    {
        Name = "AI Gradient",
        DesignWidth = 1000,
        DesignHeight = 600,
        Background = new WallpaperBackgroundPlan
        {
            Mode = WallpaperPlanBackgroundMode.LinearGradient,
            Color1 = "#001122",
            Color2 = "#446688",
            GradientAngle = 135
        },
        Elements = [new WallpaperElementPlan { ElementType = "GregorianDate", Anchor = WallpaperAnchor.TopLeft, FontSize = 40 }]
    };

    private sealed class FakeWallpaperClient : IAiConfigurationModelClient
    {
        public Task<string> CompleteAsync(Services.Ai.AiTurnRequest request, CancellationToken cancellationToken)
        {
            return Task.FromResult("""
                {"version":1,"title":"AI Wallpaper","summary":"safe","needsClarification":false,"questions":[],
                 "settings":{"enableWallpaper":true},
                 "wallpaper":{"name":"AI Gradient","designWidth":1000,"designHeight":600,
                   "background":{"mode":"linearGradient","color1":"#001122","color2":"#446688","gradientAngle":135},
                   "elements":[{"elementType":"gregorianDate","text":"","anchor":"topLeft","offsetXPercent":0,"offsetYPercent":0,"fontSize":40,"fontFamily":"Segoe UI","color":"#FFFFFF","bold":false,"italic":false,"underline":false,"shadow":false,"stroke":false,"background":false,"zIndex":0}],
                   "refreshIntervalMinutes":0,"reasoningSummary":"safe"},
                 "dynamicDataDrafts":[],"reasons":[],"warnings":[]}
                """);
        }
    }
}
