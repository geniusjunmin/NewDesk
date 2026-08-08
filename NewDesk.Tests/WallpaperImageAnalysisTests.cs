using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using NewDesk.Services;
using Xunit;

namespace NewDesk.Tests;

public sealed class WallpaperImageAnalysisTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), $"NewDeskImageAnalysis_{Guid.NewGuid():N}");

    public WallpaperImageAnalysisTests() => Directory.CreateDirectory(_root);

    public void Dispose()
    {
        if (Directory.Exists(_root)) Directory.Delete(_root, recursive: true);
    }

    [Fact]
    public async Task ImageAnalyzer_PerformsNoNetwork()
    {
        string path = CreateSolidImage("network.png", 12, 8, 40);
        var service = new WallpaperImageAnalysisService();
        await service.AnalyzeAsync(path);
        Assert.Equal(0, service.NetworkRequestCount);
    }

    [Fact]
    public async Task ImageAnalyzer_ReturnsDimensions()
    {
        string path = CreateSolidImage("dimensions.png", 24, 12, 80);
        var result = await new WallpaperImageAnalysisService().AnalyzeAsync(path);
        Assert.Equal(24, result.Width);
        Assert.Equal(12, result.Height);
        Assert.Equal(2, result.AspectRatio, 3);
    }

    [Fact]
    public async Task ImageAnalyzer_ReturnsSafeZones()
    {
        string path = CreateSolidImage("zones.png", 24, 16, 100);
        var result = await new WallpaperImageAnalysisService().AnalyzeAsync(path);
        Assert.Equal(24, result.GridAnalysis.Count);
        Assert.Equal(5, result.SafeTextZones.Count);
    }

    [Fact]
    public async Task DarkZone_RecommendsLightText()
    {
        string path = CreateSolidImage("dark.png", 12, 8, 10);
        var result = await new WallpaperImageAnalysisService().AnalyzeAsync(path);
        Assert.All(result.SafeTextZones, zone => Assert.Equal("#FFFFFF", zone.RecommendedTextColor));
    }

    [Fact]
    public async Task LightZone_RecommendsDarkText()
    {
        string path = CreateSolidImage("light.png", 12, 8, 245);
        var result = await new WallpaperImageAnalysisService().AnalyzeAsync(path);
        Assert.All(result.SafeTextZones, zone => Assert.Equal("#111111", zone.RecommendedTextColor));
    }

    private string CreateSolidImage(string name, int width, int height, byte value)
    {
        string path = Path.Combine(_root, name);
        RunSta(() =>
        {
            int stride = width * 4;
            byte[] pixels = new byte[stride * height];
            for (int index = 0; index < pixels.Length; index += 4)
            {
                pixels[index] = value;
                pixels[index + 1] = value;
                pixels[index + 2] = value;
                pixels[index + 3] = 255;
            }
            var bitmap = BitmapSource.Create(width, height, 96, 96, PixelFormats.Bgra32, null, pixels, stride);
            var encoder = new PngBitmapEncoder { Frames = { BitmapFrame.Create(bitmap) } };
            using var stream = File.Create(path);
            encoder.Save(stream);
        });
        return path;
    }

    internal static void RunSta(Action action)
    {
        Exception? error = null;
        var thread = new Thread(() =>
        {
            try { action(); }
            catch (Exception ex) { error = ex; }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        if (error != null) throw error;
    }
}
