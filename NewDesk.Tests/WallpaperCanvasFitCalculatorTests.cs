using NewDesk.Services;
using Xunit;

namespace NewDesk.Tests;

public sealed class WallpaperCanvasFitCalculatorTests
{
    [Fact]
    public void LandscapeWallpaper_FitsLandscapeViewport()
    {
        double scale = WallpaperCanvasFitCalculator.CalculateScale(1920, 1080, 960, 540);

        Assert.InRange(scale, 0.45, 0.5);
    }

    [Fact]
    public void LargeWallpaper_CanFitBelowTwentyFivePercent()
    {
        double scale = WallpaperCanvasFitCalculator.CalculateScale(3840, 2160, 800, 500);

        Assert.InRange(scale, 0.05, 0.249999);
    }

    [Fact]
    public void PortraitWallpaper_FitsLandscapeViewport()
    {
        double scale = WallpaperCanvasFitCalculator.CalculateScale(1080, 1920, 960, 540);

        Assert.InRange(scale, 0.25, 0.3);
        Assert.True((1920 * scale) <= 540 - 48 + 0.001);
    }

    [Theory]
    [InlineData(0, 1080, 960, 540)]
    [InlineData(1920, 0, 960, 540)]
    [InlineData(1920, 1080, 0, 540)]
    [InlineData(1920, 1080, 960, 0)]
    public void InvalidDimensions_ReturnSafeScaleWithoutThrowing(
        double designWidth,
        double designHeight,
        double viewportWidth,
        double viewportHeight)
    {
        double scale = WallpaperCanvasFitCalculator.CalculateScale(
            designWidth, designHeight, viewportWidth, viewportHeight);

        Assert.Equal(1, scale);
    }
}
