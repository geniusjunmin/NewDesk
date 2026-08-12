using System.Windows;
using NewDesk.Models;
using NewDesk.Services;
using Xunit;

namespace NewDesk.Tests;

public sealed class WallpaperAutoLayoutTests
{
    [Theory]
    [InlineData(WallpaperAutoLayoutStyle.Minimal)]
    [InlineData(WallpaperAutoLayoutStyle.Dashboard)]
    [InlineData(WallpaperAutoLayoutStyle.Cinematic)]
    [InlineData(WallpaperAutoLayoutStyle.Editorial)]
    public void Apply_KeepsEveryEditableElementInsideCanvasWithoutOverlap(WallpaperAutoLayoutStyle style)
    {
        WallpaperState wallpaper = SampleWallpaper();

        WallpaperAutoLayoutResult result = new WallpaperAutoLayoutService().Apply(
            wallpaper, style, SplitBrightnessAnalysis());

        WallpaperLayoutValidationResult validation = WallpaperLayoutValidator.Validate(wallpaper);
        Assert.Equal(wallpaper.TextElements.Count, result.ArrangedCount);
        Assert.Empty(validation.Errors);
        Assert.All(wallpaper.TextElements, element => Assert.InRange(element.FontSize, 16, 180));
    }

    [Fact]
    public void Dashboard_UsesLocalBackgroundBrightnessForEachGroup()
    {
        WallpaperState wallpaper = SampleWallpaper();

        WallpaperAutoLayoutResult result = new WallpaperAutoLayoutService().Apply(
            wallpaper, WallpaperAutoLayoutStyle.Dashboard, SplitBrightnessAnalysis());

        TextElementState date = wallpaper.TextElements.Single(element => element.DynamicType == "GregorianDate");
        TextElementState data = wallpaper.TextElements.First(element => element.DynamicType == "Api");
        Assert.Equal("TopRight", result.PrimaryZone);
        Assert.Equal("#FFFFFF", date.Color);
        Assert.Equal("#111827", date.BackgroundColor);
        Assert.Equal("#111827", data.Color);
        Assert.Equal("#F9FAFB", data.BackgroundColor);
    }

    [Fact]
    public void Apply_AlsoKeepsPortraitWallpaperInsideCanvas()
    {
        WallpaperState wallpaper = SampleWallpaper();
        wallpaper.DesignWidth = 1080;
        wallpaper.DesignHeight = 1920;
        WallpaperImageAnalysisResult analysis = SplitBrightnessAnalysis();
        analysis.Width = 1080;
        analysis.Height = 1920;

        new WallpaperAutoLayoutService().Apply(
            wallpaper, WallpaperAutoLayoutStyle.Cinematic, analysis);

        Assert.Empty(WallpaperLayoutValidator.Validate(wallpaper).Errors);
    }

    [Fact]
    public void Apply_RespectsLockedElements()
    {
        WallpaperState wallpaper = SampleWallpaper();
        TextElementState locked = wallpaper.TextElements[0];
        locked.IsLocked = true;
        locked.X = 1180;
        locked.Y = 120;
        locked.FontSize = 47;
        locked.Color = "#123456";

        WallpaperAutoLayoutResult result = new WallpaperAutoLayoutService().Apply(
            wallpaper, WallpaperAutoLayoutStyle.Cinematic, SplitBrightnessAnalysis());

        Assert.Equal(1, result.SkippedLockedCount);
        Assert.Equal(1180, locked.X);
        Assert.Equal(120, locked.Y);
        Assert.Equal(47, locked.FontSize);
        Assert.Equal("#123456", locked.Color);
        Size lockedSize = WallpaperLayoutValidator.MeasureElement(locked);
        var lockedRect = new System.Windows.Rect(locked.X, locked.Y, lockedSize.Width, lockedSize.Height);
        Assert.All(wallpaper.TextElements.Where(element => !element.IsLocked), element =>
        {
            Size size = WallpaperLayoutValidator.MeasureElement(element);
            var rect = new System.Windows.Rect(element.X, element.Y, size.Width, size.Height);
            Assert.True(System.Windows.Rect.Intersect(lockedRect, rect).IsEmpty);
        });
    }

    [Fact]
    public void Styles_ProduceDistinctVisualTreatment()
    {
        WallpaperState minimal = SampleWallpaper();
        WallpaperState dashboard = WallpaperEditorSession.DeepClone(minimal);
        WallpaperState cinematic = WallpaperEditorSession.DeepClone(minimal);
        var service = new WallpaperAutoLayoutService();

        service.Apply(minimal, WallpaperAutoLayoutStyle.Minimal, SplitBrightnessAnalysis());
        service.Apply(dashboard, WallpaperAutoLayoutStyle.Dashboard, SplitBrightnessAnalysis());
        service.Apply(cinematic, WallpaperAutoLayoutStyle.Cinematic, SplitBrightnessAnalysis());

        Assert.All(minimal.TextElements, element => Assert.False(element.BackgroundEnabled));
        Assert.All(dashboard.TextElements, element => Assert.True(element.BackgroundEnabled));
        Assert.All(cinematic.TextElements, element => Assert.True(element.StrokeEnabled));
        Assert.True(cinematic.TextElements.Max(element => element.ShadowBlur) >
                    minimal.TextElements.Max(element => element.ShadowBlur));
    }

    [Theory]
    [InlineData("#FFFFFF", "#111827")]
    [InlineData("#05070A", "#FFFFFF")]
    public void Minimal_ChoosesReadableTextForSolidBackground(string background, string expectedText)
    {
        var wallpaper = new WallpaperState
        {
            DesignWidth = 1920,
            DesignHeight = 1080,
            BackgroundMode = WallpaperBackgroundMode.Solid,
            BackgroundColor1 = background,
            TextElements = [new TextElementState { Text = "桌面信息" }]
        };

        new WallpaperAutoLayoutService().Apply(wallpaper, WallpaperAutoLayoutStyle.Minimal);

        Assert.Equal(expectedText, wallpaper.TextElements[0].Color);
    }

    [Fact]
    public void AutomaticLayout_CanBeUndoneAsOneOperation()
    {
        WallpaperState wallpaper = SampleWallpaper();
        WallpaperState original = WallpaperEditorSession.DeepClone(wallpaper);
        var history = new WallpaperUndoManager();
        history.PushSnapshot(wallpaper);

        new WallpaperAutoLayoutService().Apply(
            wallpaper, WallpaperAutoLayoutStyle.Editorial, SplitBrightnessAnalysis());
        WallpaperState restored = history.Undo(wallpaper)!;

        Assert.Equal(original.TextElements.Select(element => element.X), restored.TextElements.Select(element => element.X));
        Assert.Equal(original.TextElements.Select(element => element.Y), restored.TextElements.Select(element => element.Y));
        Assert.Equal(original.TextElements.Select(element => element.FontSize), restored.TextElements.Select(element => element.FontSize));
        Assert.Equal(original.TextElements.Select(element => element.Color), restored.TextElements.Select(element => element.Color));
    }

    private static WallpaperState SampleWallpaper() => new()
    {
        DesignWidth = 1920,
        DesignHeight = 1080,
        BackgroundMode = WallpaperBackgroundMode.Image,
        TextElements =
        [
            new() { Text = "{公历日期}", DynamicType = "GregorianDate", X = 10, Y = 10 },
            new() { Text = "{农历日期}", DynamicType = "LunarDate", X = 10, Y = 10 },
            new() { Text = "{星期}", DynamicType = "DayOfWeek", X = 10, Y = 10 },
            new() { Text = "今日金价：{今日金价}", DynamicType = "Api", X = 10, Y = 10 },
            new() { Text = "比特币：{比特币}", DynamicType = "Api", X = 10, Y = 10 },
            new() { Text = "汇率：{汇率}", DynamicType = "Api", X = 10, Y = 10 },
            new() { Text = "可用内存：{可用内存}", DynamicType = "Api", X = 10, Y = 10 },
            new() { Text = "跟进驾照申请学习驾考英文", X = 10, Y = 10 }
        ]
    };

    private static WallpaperImageAnalysisResult SplitBrightnessAnalysis()
    {
        var cells = new List<WallpaperImageGridCell>();
        for (int row = 0; row < 4; row++)
        for (int column = 0; column < 6; column++)
        {
            cells.Add(new WallpaperImageGridCell
            {
                Column = column,
                Row = row,
                AverageLuminance = column >= 3 ? 0.82 : 0.12,
                EdgeDensity = 0.02,
                LuminanceVariance = 0.005
            });
        }

        return new WallpaperImageAnalysisResult
        {
            Width = 1920,
            Height = 1080,
            GlobalLuminance = 0.47,
            GridAnalysis = cells,
            SafeTextZones =
            [
                new() { Name = "TopRight", SafetyScore = 1, Brightness = 0.82, RecommendedTextColor = "#111111" },
                new() { Name = "BottomLeft", SafetyScore = 0.95, Brightness = 0.12, RecommendedTextColor = "#FFFFFF" },
                new() { Name = "TopLeft", SafetyScore = 0.6, Brightness = 0.12, RecommendedTextColor = "#FFFFFF" },
                new() { Name = "BottomRight", SafetyScore = 0.55, Brightness = 0.82, RecommendedTextColor = "#111111" }
            ]
        };
    }
}
