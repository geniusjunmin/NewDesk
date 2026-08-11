using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using NewDesk.Models;
using NewDesk.Models.DynamicData;
using NewDesk.Services;
using Xunit;

namespace NewDesk.Tests;

public sealed class WallpaperDiagnosticsTests
{
    private static readonly IReadOnlySet<string> AvailableFonts = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        "Microsoft YaHei"
    };

    [Fact]
    public void ReviewDetectsOutOfBounds()
    {
        var wallpaper = new WallpaperState
        {
            BackgroundMode = WallpaperBackgroundMode.Solid,
            DesignWidth = 500,
            DesignHeight = 300,
            TextElements = [new TextElementState { Text = "Outside", X = 480, Y = 280, FontSize = 40 }]
        };

        WallpaperDiagnosticReport report = new WallpaperDesignDiagnosticsService().Analyze(
            wallpaper, installedFonts: AvailableFonts);

        Assert.Contains(report.Issues, issue => issue.Kind == WallpaperDiagnosticKind.OutOfBounds &&
                                                issue.Severity == WallpaperDiagnosticSeverity.Error);
        Assert.True(report.HasErrors);
    }

    [Fact]
    public void ReviewDoesNotOfferPositionAutoFixForLockedElement()
    {
        var wallpaper = new WallpaperState
        {
            BackgroundMode = WallpaperBackgroundMode.Solid,
            DesignWidth = 500,
            DesignHeight = 300,
            TextElements = [new TextElementState { Text = "Locked", X = 480, Y = 280, FontSize = 40, IsLocked = true }]
        };

        WallpaperDiagnosticIssue issue = Assert.Single(
            new WallpaperDesignDiagnosticsService().Analyze(wallpaper, installedFonts: AvailableFonts).Issues,
            item => item.Kind == WallpaperDiagnosticKind.OutOfBounds);

        Assert.False(issue.CanAutoFix);
    }

    [Fact]
    public void ReviewDetectsBrokenDataSource()
    {
        var source = new DynamicDataSource
        {
            Id = "weather", Name = "London Weather", Health = DynamicDataSourceHealth.Broken,
            LastError = "timeout"
        };
        var wallpaper = new WallpaperState
        {
            BackgroundMode = WallpaperBackgroundMode.Solid,
            TextElements = [new TextElementState { DynamicType = "DataSource", DataSourceId = source.Id, Text = "{API数据}", X = 100, Y = 100 }]
        };

        WallpaperDiagnosticReport report = new WallpaperDesignDiagnosticsService().Analyze(
            wallpaper, [source], installedFonts: AvailableFonts);

        WallpaperDiagnosticIssue issue = Assert.Single(
            report.Issues,
            item => item.Kind == WallpaperDiagnosticKind.BrokenDataSource);
        Assert.Equal(WallpaperDiagnosticSeverity.Error, issue.Severity);
        Assert.Contains("London Weather", issue.Message);
        Assert.True(issue.CanReconfigure);
    }

    [Fact]
    public void ReviewUsesRenderedDynamicValueWidth()
    {
        var source = new DynamicDataSource
        {
            Id = "gold", Name = "今日金价", Health = DynamicDataSourceHealth.Healthy,
            LastCachedValue = "1234567890123456"
        };
        var wallpaper = new WallpaperState
        {
            BackgroundMode = WallpaperBackgroundMode.Solid,
            DesignWidth = 500,
            DesignHeight = 300,
            TextElements =
            [
                new TextElementState
                {
                    DynamicType = "DataSource", DataSourceId = source.Id,
                    Text = "价格：{今日金价}", X = 200, Y = 100, FontSize = 30
                }
            ]
        };

        WallpaperDiagnosticReport report = new WallpaperDesignDiagnosticsService().Analyze(
            wallpaper, [source], installedFonts: AvailableFonts);

        Assert.Contains(report.Issues, issue => issue.Kind == WallpaperDiagnosticKind.OutOfBounds);
    }

    [Fact]
    public void AutoFixShrinksAndMovesOversizedElementIntoSafeArea()
    {
        var wallpaper = new WallpaperState { DesignWidth = 500, DesignHeight = 300 };
        var element = new TextElementState { Text = "Oversized", X = 480, Y = 280, FontSize = 80 };
        wallpaper.TextElements.Add(element);

        bool changed = WallpaperEditorWindow.FitDiagnosticElementInsideCanvas(
            wallpaper,
            element,
            item => (item.FontSize * 10, item.FontSize * 2));

        Assert.True(changed);
        Assert.True(element.FontSize < 80);
        (double width, double height) = (element.FontSize * 10, element.FontSize * 2);
        Assert.True(element.X >= 0 && element.X + width <= wallpaper.DesignWidth);
        Assert.True(element.Y >= 0 && element.Y + height <= wallpaper.DesignHeight);
    }

    [Fact]
    public void ReviewCompletionReflectsErrorLevelDiagnostics()
    {
        var session = new WallpaperEditorSession(new WallpaperState());
        session.SetReviewResult(hasErrors: true);
        Assert.False(session.IsStepComplete(WallpaperWizardStep.Review));

        session.SetReviewResult(hasErrors: false);
        Assert.True(session.IsStepComplete(WallpaperWizardStep.Review));

        session.MarkDirty();
        Assert.False(session.IsStepComplete(WallpaperWizardStep.Review));
    }

    [Fact]
    public void WizardPreviewUsesFinalRenderer()
    {
        var wallpaper = new WallpaperState
        {
            BackgroundMode = WallpaperBackgroundMode.Solid,
            BackgroundColor1 = "#102030",
            DesignWidth = 120,
            DesignHeight = 80,
            TextElements = [new TextElementState { Text = "Preview", X = 10, Y = 10, FontSize = 18 }]
        };
        RenderTargetBitmap wizard = WallpaperFinalPreviewService.Render(wallpaper, 120, 80);

        var visual = new DrawingVisual();
        using (DrawingContext context = visual.RenderOpen())
            WallpaperPreviewRenderer.DrawWallpaperPreview(context, wallpaper, new Size(120, 80));
        var final = new RenderTargetBitmap(120, 80, 96, 96, PixelFormats.Pbgra32);
        final.Render(visual);

        Assert.Equal(ReadPixels(final), ReadPixels(wizard));
    }

    private static byte[] ReadPixels(BitmapSource bitmap)
    {
        int stride = bitmap.PixelWidth * 4;
        byte[] pixels = new byte[stride * bitmap.PixelHeight];
        bitmap.CopyPixels(pixels, stride, 0);
        return pixels;
    }
}
