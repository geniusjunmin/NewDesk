using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using NewDesk.Models;
using NewDesk.Models.Ai.Configuration;
using NewDesk.Services;
using Xunit;

namespace NewDesk.Tests;

public sealed class WallpaperTargetAspectTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), $"NewDeskTargetAspect_{Guid.NewGuid():N}");

    public WallpaperTargetAspectTests() => Directory.CreateDirectory(_root);

    public void Dispose()
    {
        if (Directory.Exists(_root)) Directory.Delete(_root, recursive: true);
    }

    [Fact]
    public async Task ImageAnalysis_TargetAspectUsesVisibleCrop()
    {
        string path = CreateStripedLandscapeImage();

        WallpaperImageAnalysisResult result = await new WallpaperImageAnalysisService()
            .AnalyzeForTargetAsync(path, 90, 160);

        Assert.Equal(90, result.Width);
        Assert.Equal(160, result.Height);
        Assert.True(result.SourceCropX > 0);
        Assert.True(result.SourceCropWidth < 160);
        Assert.Equal(0, result.SourceCropY);
        Assert.Equal(90, result.SourceCropHeight);
        Assert.StartsWith("#00", result.TopDominantColors.First());
    }

    [Fact]
    public void PortraitWallpaper_PreviewUsesPortraitAspect()
    {
        Size size = WallpaperPreviewSizeCalculator.Fit(1080, 1920, 960, 540);

        Assert.True(size.Height > size.Width);
        Assert.Equal(1080d / 1920d, size.Width / size.Height, 2);
        Assert.True(size.Width <= 960 && size.Height <= 540);
    }

    [Fact]
    public void ImageFitModes_CoverCropsAndContainPreservesWholeImage()
    {
        var landscape = new Size(1920, 1080);
        var portrait = new Size(1080, 1920);

        Rect cover = WallpaperBackgroundRenderer.GetUniformToFillRect(landscape, portrait);
        Rect contain = WallpaperBackgroundRenderer.GetUniformToFitRect(landscape, portrait);

        Assert.Equal(1920, cover.Height);
        Assert.True(cover.Width > portrait.Width);
        Assert.Equal(1080, contain.Width);
        Assert.True(contain.Height < portrait.Height);
        Assert.True(contain.Y > 0);
    }

    [Fact]
    public void SafeZone_ValidatorActuallyUsesImageAnalysis()
    {
        WallpaperImageAnalysisResult analysis = AnalysisWithCell(0, 0, brightness: 0.4, edgeDensity: 0.9, variance: 0.1);
        var state = new WallpaperState
        {
            DesignWidth = 600,
            DesignHeight = 400,
            TextElements = [new TextElementState { Text = "Busy zone", X = 20, Y = 20, FontSize = 30 }]
        };

        WallpaperLayoutValidationResult result = WallpaperLayoutValidator.Validate(
            state,
            [new Rect(20, 20, 120, 40)],
            analysis,
            []);

        Assert.Contains(result.Warnings, warning => warning.Contains("高细节区域"));
        Assert.Contains(result.Warnings, warning => warning.Contains("安全分"));
    }

    [Fact]
    public void LowContrastText_AutoCorrectsOrWarns()
    {
        WallpaperImageAnalysisResult analysis = AnalysisWithAllCells(brightness: 0.95);
        var plan = new WallpaperDesignPlan
        {
            Name = "Contrast",
            DesignWidth = 600,
            DesignHeight = 400,
            Elements =
            [
                new WallpaperElementPlan
                {
                    ElementType = "Text",
                    Text = "White on white",
                    Color = "#FFFFFF",
                    Anchor = WallpaperAnchor.TopLeft
                }
            ]
        };

        WallpaperLayoutResult result = WallpaperLayoutEngine.CreateDraft(plan, imageAnalysis: analysis);

        Assert.True(result.IsValid);
        TextElementState element = Assert.Single(result.Draft.TextElements);
        Assert.True(
            string.Equals(element.Color, "#111111", StringComparison.OrdinalIgnoreCase) ||
            result.Warnings.Any(warning => warning.Contains("对比度不足")));
    }

    [Fact]
    public void DataSourceLayout_UsesRepresentativeValue()
    {
        var plan = new WallpaperDesignPlan
        {
            Name = "Data",
            DesignWidth = 1200,
            DesignHeight = 600,
            Elements =
            [
                new WallpaperElementPlan
                {
                    ElementType = "DataSource",
                    DataSourceRef = "source",
                    Text = string.Empty,
                    FontSize = 36
                }
            ]
        };

        WallpaperLayoutResult generic = WallpaperLayoutEngine.CreateDraft(plan, dataSourceIds: ["source"]);
        WallpaperLayoutResult representative = WallpaperLayoutEngine.CreateDraft(
            plan,
            dataSourceIds: ["source"],
            representativeValues: new Dictionary<string, string>
            {
                ["source"] = "Bitcoin: $123,456.78 USD"
            });

        Assert.True(Assert.Single(representative.ElementRects).Width > Assert.Single(generic.ElementRects).Width);
    }

    [Fact]
    public void DisplaySnapshot_ContainsOnlySanitizedGeometry()
    {
        SanitizedDisplaySnapshot snapshot = SanitizedDisplaySnapshotService.Capture();
        string json = JsonSerializer.Serialize(snapshot);

        Assert.True(snapshot.MonitorCount >= 1);
        Assert.True(snapshot.PrimaryWidth > 0);
        Assert.True(snapshot.PrimaryHeight > 0);
        Assert.DoesNotContain("Device", json, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("Serial", json, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("MachineName", json, StringComparison.OrdinalIgnoreCase);
    }

    private string CreateStripedLandscapeImage()
    {
        string path = Path.Combine(_root, "striped.png");
        WallpaperImageAnalysisTests.RunSta(() =>
        {
            const int width = 160;
            const int height = 90;
            const int stride = width * 4;
            byte[] pixels = new byte[stride * height];
            for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++)
            {
                int index = (y * stride) + (x * 4);
                if (x < 54) pixels[index + 2] = 255;
                else if (x < 106) pixels[index + 1] = 255;
                else pixels[index] = 255;
                pixels[index + 3] = 255;
            }
            var bitmap = BitmapSource.Create(width, height, 96, 96, PixelFormats.Bgra32, null, pixels, stride);
            var encoder = new PngBitmapEncoder { Frames = { BitmapFrame.Create(bitmap) } };
            using FileStream stream = File.Create(path);
            encoder.Save(stream);
        });
        return path;
    }

    private static WallpaperImageAnalysisResult AnalysisWithAllCells(double brightness)
    {
        var result = new WallpaperImageAnalysisResult();
        for (int row = 0; row < 4; row++)
        for (int column = 0; column < 6; column++)
            result.GridAnalysis.Add(new WallpaperImageGridCell { Column = column, Row = row, AverageLuminance = brightness });
        return result;
    }

    private static WallpaperImageAnalysisResult AnalysisWithCell(
        int column,
        int row,
        double brightness,
        double edgeDensity,
        double variance)
    {
        WallpaperImageAnalysisResult result = AnalysisWithAllCells(0.2);
        WallpaperImageGridCell cell = result.GridAnalysis.Single(item => item.Column == column && item.Row == row);
        cell.AverageLuminance = brightness;
        cell.EdgeDensity = edgeDensity;
        cell.LuminanceVariance = variance;
        return result;
    }
}
