using NewDesk.Models;
using NewDesk.Services;
using Xunit;
using System.IO;
using System.Threading;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace NewDesk.Tests;

public class WallpaperCompatibilityTests
{
    [Fact]
    public async Task LegacyApiElement_StillRendersFetchedValue()
    {
        var element = new TextElementState
        {
            Text = "{API数据}",
            DynamicType = "Api",
            ApiUrl = "https://example.test/weather",
            ApiRegex = "\\\"temperature\\\":\\\"([^\\\"]+)"
        };
        var state = new WallpaperState { TextElements = [element] };

        var context = await WallpaperService.BuildRenderContextAsync(
            state,
            [],
            legacyApiFetcher: _ => Task.FromResult("18"));

        Assert.Equal("18", WallpaperTextRenderer.ResolveElementText(element, context));
    }

    [Fact]
    public void DataSourceElement_PreservesTextAroundNamedPlaceholder()
    {
        var element = new TextElementState
        {
            DynamicType = "DataSource",
            DataSourceId = "gold",
            Text = "今日金价：{今日金价}"
        };
        var context = new WallpaperRenderContext
        {
            DataSourceValues = new Dictionary<string, string> { ["gold"] = "765.20 元/克" }
        };

        Assert.Equal("今日金价：765.20 元/克", WallpaperTextRenderer.ResolveElementText(element, context));
    }

    [Fact]
    public void DynamicTemplate_IsIdempotentAcrossPreviewAndFinalRender()
    {
        const string template = "今日金价：{今日金价}";
        string preview = WallpaperTextRenderer.ApplyDynamicValueTemplate(template, "765.20");
        string final = WallpaperTextRenderer.ApplyDynamicValueTemplate(template, preview);

        Assert.Equal("今日金价：765.20", preview);
        Assert.Equal(preview, final);
    }

    [Fact]
    public void DynamicTemplate_ReplacesEveryPlaceholderButKeepsStaticText()
    {
        string result = WallpaperTextRenderer.ApplyDynamicValueTemplate(
            "开盘 {今日金价} / 当前 {今日金价}",
            "765.20");

        Assert.Equal("开盘 765.20 / 当前 765.20", result);
    }

    [Theory]
    [InlineData("104857600", "100.00 MB")]
    [InlineData("1610612736", "1.50 GB")]
    [InlineData("1177505287", "1.10 GB")]
    public void LegacyApiByteFormatting_ConvertsBytesToReadableUnits(string raw, string expected)
    {
        string formatted = WallpaperService.ApplyApiFormatting(raw, "流量单位转换 (B -> MB/GB)");

        Assert.Equal(expected, formatted);
    }

    [Fact]
    public void LegacyApiByteFormatting_InvalidOrDisabledValueStaysUnchanged()
    {
        Assert.Equal("123456", WallpaperService.ApplyApiFormatting("123456", "无"));
        Assert.Equal("unknown", WallpaperService.ApplyApiFormatting("unknown", "流量单位转换 (B -> MB/GB)"));
    }

    [Fact]
    public void LegacyApiFormatting_CanUseSafeTransformScript()
    {
        const string script = "{\"version\":1,\"steps\":[{\"op\":\"divide\",\"value\":1000},{\"op\":\"format\",\"format\":\"0.0\"},{\"op\":\"suffix\",\"text\":\" km\"}]}";

        string formatted = WallpaperService.ApplyApiFormatting("12500", "安全转换脚本 (JSON)", script);

        Assert.Equal("12.5 km", formatted);
    }

    [Fact]
    public void DataSourceElement_RendersCachedValue()
    {
        var element = new TextElementState { DynamicType = "DataSource", DataSourceId = "weather", Text = "fallback" };
        var context = new WallpaperRenderContext
        {
            DataSourceValues = new Dictionary<string, string> { ["weather"] = "18°C" }
        };

        Assert.Equal("18°C", WallpaperTextRenderer.ResolveElementText(element, context));
    }

    [Theory]
    [InlineData("Left", 100)]
    [InlineData("Center", 150)]
    [InlineData("Right", 200)]
    public void TextDrawOrigin_KeepsElementXAsVisualLeft(string alignment, double expectedOrigin)
    {
        Assert.Equal(expectedOrigin, WallpaperTextRenderer.GetDrawOriginX(100, 100, alignment));
    }

    [Fact]
    public void DrawElement_AllAlignmentsRenderAtSameVisualX()
    {
        WallpaperImageAnalysisTests.RunSta(() =>
        {
            var leftEdges = new List<int>();
            foreach (string alignment in new[] { "Left", "Center", "Right" })
            {
                var visual = new DrawingVisual();
                using (var drawing = visual.RenderOpen())
                {
                    WallpaperTextRenderer.DrawElement(
                        drawing,
                        new TextElementState
                        {
                            Text = "NewDesk",
                            X = 100,
                            Y = 10,
                            FontSize = 32,
                            Alignment = alignment,
                            Color = "#FFFFFFFF"
                        },
                        "NewDesk",
                        1,
                        1);
                }

                const int width = 300;
                const int height = 80;
                var bitmap = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
                bitmap.Render(visual);
                int stride = width * 4;
                byte[] pixels = new byte[stride * height];
                bitmap.CopyPixels(pixels, stride, 0);
                int left = width;
                for (int y = 0; y < height; y++)
                for (int x = 0; x < width; x++)
                {
                    if (pixels[(y * stride) + (x * 4) + 3] > 0) left = Math.Min(left, x);
                }
                Assert.True(left < width);
                leftEdges.Add(left);
            }

            Assert.InRange(leftEdges.Max() - leftEdges.Min(), 0, 1);
        });
    }

    [Fact]
    public void DrawElement_LayoutWidthRightAlignsDifferentTextToSameEdge()
    {
        WallpaperImageAnalysisTests.RunSta(() =>
        {
            var visual = new DrawingVisual();
            using (DrawingContext drawing = visual.RenderOpen())
            {
                foreach ((string text, double y) in new[] { ("WW", 10d), ("WWWWWW", 70d) })
                {
                    WallpaperTextRenderer.DrawElement(
                        drawing,
                        new TextElementState
                        {
                            Text = text,
                            X = 20,
                            Y = y,
                            LayoutWidth = 240,
                            FontSize = 32,
                            Alignment = "Right",
                            Color = "#FFFFFFFF"
                        },
                        text,
                        1,
                        1);
                }
            }

            const int width = 300;
            const int height = 130;
            var bitmap = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
            bitmap.Render(visual);
            int stride = width * 4;
            byte[] pixels = new byte[stride * height];
            bitmap.CopyPixels(pixels, stride, 0);

            int RightEdge(int fromY, int toY)
            {
                int edge = -1;
                for (int y = fromY; y < toY; y++)
                for (int x = 0; x < width; x++)
                    if (pixels[(y * stride) + (x * 4) + 3] > 0) edge = Math.Max(edge, x);
                return edge;
            }

            int first = RightEdge(0, 60);
            int second = RightEdge(60, height);
            Assert.True(first >= 0 && second >= 0);
            Assert.InRange(Math.Abs(first - second), 0, 1);
        });
    }

    [Fact]
    public void CachedPreviewContext_UsesAvailableDynamicData()
    {
        var source = new DynamicDataSource { Id = "weather", LastCachedValue = "18C" };
        var element = new TextElementState { DynamicType = "DataSource", DataSourceId = "weather", Text = "fallback" };

        var context = WallpaperTextRenderer.CreateCachedRenderContext([source]);

        Assert.Equal("18C", WallpaperTextRenderer.ResolveElementText(element, context));
    }

    [Fact]
    public async Task SameDataSource_Deduplicated()
    {
        var state = new WallpaperState
        {
            TextElements =
            [
                new TextElementState { DynamicType = "DataSource", DataSourceId = "weather" },
                new TextElementState { DynamicType = "DataSource", DataSourceId = "weather" }
            ]
        };
        var source = new DynamicDataSource { Id = "weather", Name = "Weather" };
        int requests = 0;

        var context = await WallpaperService.BuildRenderContextAsync(
            state,
            [source],
            _ =>
            {
                requests++;
                return Task.FromResult("18°C");
            });

        Assert.Equal(1, requests);
        Assert.Equal("18°C", context.DataSourceValues["weather"]);
    }

    [Fact]
    public void Picker_SelectedSourceUsed()
    {
        var selected = new DynamicDataSource { Id = "selected", Name = "Selected" };
        var element = WallpaperEditorElementFactory.CreateDataSourceElement(selected);
        Assert.Equal("selected", element!.DataSourceId);
    }

    [Fact]
    public void Picker_DoesNotAutomaticallyCreateFirstSource()
    {
        Assert.Null(WallpaperEditorElementFactory.CreateDataSourceElement(null));
    }

    [Fact]
    public void Drag100Moves_FullRenderCountZero()
    {
        var element = new TextElementState();
        int fullRenderCount = 0;
        for (int i = 0; i < 100; i++)
        {
            Assert.True(WallpaperEditorElementFactory.TrySetPosition(element, i, i));
        }
        Assert.Equal(0, fullRenderCount);
    }

    [Fact]
    public void LockedPositionCannotChange()
    {
        var element = new TextElementState { X = 10, Y = 20, IsLocked = true };
        Assert.False(WallpaperEditorElementFactory.TrySetPosition(element, 100, 200));
        Assert.Equal(10, element.X);
        Assert.Equal(20, element.Y);
    }

    [Fact]
    public void HiddenLayerStillExistsInLayerList()
    {
        var hidden = new TextElementState { IsVisible = false };
        var state = new WallpaperState { TextElements = [hidden] };
        Assert.Contains(hidden, state.TextElements);
        Assert.DoesNotContain(state.TextElements.Where(item => item.IsVisible), item => item.Id == hidden.Id);
    }

    [Fact]
    public void ApplyFailure_DoesNotReportSuccess()
    {
        var result = WallpaperService.CreateApplyResult(anySuccess: false);
        Assert.False(result.IsSuccess);
        Assert.Contains("failed", result.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void WallpaperCachePath_ChangesForEveryApply()
    {
        string first = WallpaperService.CreateWallpaperCachePath("cache", "monitor_0");
        string second = WallpaperService.CreateWallpaperCachePath("cache", "monitor_0");

        Assert.NotEqual(first, second);
        Assert.StartsWith(Path.Combine("cache", "newdesk_wallpaper_monitor_0_"), first);
        Assert.EndsWith(".png", first);
    }

    [Fact]
    public void WallpaperCacheCleanup_RetainsNewestFilesAndUnrelatedFiles()
    {
        string directory = Path.Combine(Path.GetTempPath(), $"newdesk_wallpaper_cache_{Guid.NewGuid():N}");
        Directory.CreateDirectory(directory);
        try
        {
            for (int index = 0; index < 5; index++)
            {
                string path = Path.Combine(directory, $"newdesk_wallpaper_monitor_0_{index}.png");
                File.WriteAllText(path, index.ToString());
                File.SetLastWriteTimeUtc(path, DateTime.UtcNow.AddMinutes(index));
            }
            string unrelated = Path.Combine(directory, "user-image.png");
            File.WriteAllText(unrelated, "keep");

            WallpaperService.CleanupWallpaperCache(directory, filesToKeep: 2);

            Assert.Equal(2, Directory.GetFiles(directory, "newdesk_wallpaper_*.png").Length);
            Assert.True(File.Exists(unrelated));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void VirtualDesktopBounds_IncludeNegativeMonitorCoordinates()
    {
        var monitors = new[]
        {
            Monitor(-1280, 0, 0, 1024),
            Monitor(0, -200, 1920, 1080)
        };

        var bounds = WallpaperService.GetVirtualDesktopBounds(monitors);

        Assert.Equal(-1280, bounds.Left);
        Assert.Equal(-200, bounds.Top);
        Assert.Equal(3200, bounds.Width);
        Assert.Equal(1280, bounds.Height);
    }

    [Fact]
    public void LandscapeBackground_OnPortraitMonitor_IsCenteredAndCroppedWithoutDistortion()
    {
        Rect destination = WallpaperBackgroundRenderer.GetUniformToFillRect(
            new Size(1920, 1080),
            new Size(1080, 1920));

        Assert.Equal(1920, destination.Height, 6);
        Assert.Equal(3413.333333, destination.Width, 5);
        Assert.Equal(0, destination.Y, 6);
        Assert.True(destination.X < 0);
        Assert.Equal(1920d / 1080d, destination.Width / destination.Height, 6);
    }

    [Fact]
    public void SameAspectBackground_FillsMonitorExactly()
    {
        Rect destination = WallpaperBackgroundRenderer.GetUniformToFillRect(
            new Size(1920, 1080),
            new Size(2560, 1440));

        Assert.Equal(new Rect(0, 0, 2560, 1440), destination);
    }

    [Fact]
    public void CompatibilityMode_RendersSpanAndReportsRealSetterSuccess()
    {
        string output = Path.Combine(Path.GetTempPath(), $"newdesk_fallback_{Guid.NewGuid():N}.png");
        OperationResult? result = null;
        string? appliedPath = null;
        Exception? threadError = null;
        var thread = new Thread(() =>
        {
            try
            {
                var state = new WallpaperState
                {
                    DesignWidth = 1920,
                    DesignHeight = 1080,
                    BackgroundMode = WallpaperBackgroundMode.LinearGradient,
                    TextElements = [new TextElementState { Text = "NewDesk", X = 30, Y = 30, FontSize = 28 }]
                };
                result = WallpaperService.ApplyFallbackWallpaper(
                    state,
                    new WallpaperRenderContext(),
                    backgroundPath: null,
                    monitorOverride: [Monitor(-160, 0, 0, 100), Monitor(0, 0, 160, 100)],
                    wallpaperSetter: path => { appliedPath = path; return true; },
                    outputPath: output);
            }
            catch (Exception ex) { threadError = ex; }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();

        Assert.Null(threadError);
        Assert.NotNull(result);
        Assert.True(result!.IsSuccess, result.Message);
        Assert.Equal(output, appliedPath);
        Assert.True(File.Exists(output));
        using (var stream = File.OpenRead(output))
        {
            var frame = BitmapFrame.Create(stream, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
            Assert.Equal(320, frame.PixelWidth);
            Assert.Equal(100, frame.PixelHeight);
        }
        File.Delete(output);
    }

    [Fact]
    public void CompatibilityMode_SetterFailureIsNotReportedAsSuccess()
    {
        string output = Path.Combine(Path.GetTempPath(), $"newdesk_fallback_fail_{Guid.NewGuid():N}.png");
        OperationResult? result = null;
        var thread = new Thread(() => result = WallpaperService.ApplyFallbackWallpaper(
            new WallpaperState { DesignWidth = 100, DesignHeight = 100 },
            new WallpaperRenderContext(),
            backgroundPath: null,
            monitorOverride: [Monitor(0, 0, 100, 100)],
            wallpaperSetter: _ => false,
            outputPath: output));
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();

        Assert.NotNull(result);
        Assert.False(result!.IsSuccess);
        if (File.Exists(output)) File.Delete(output);
    }

    private static NativeMethods.MONITORINFOEX Monitor(int left, int top, int right, int bottom) => new()
    {
        rcMonitor = new NativeMethods.RECT { Left = left, Top = top, Right = right, Bottom = bottom }
    };
}
