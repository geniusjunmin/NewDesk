using NewDesk.Models;
using NewDesk.Services;
using Xunit;

namespace NewDesk.Tests;

public sealed class WallpaperPlacementTests
{
    [Fact]
    public void QuickAddDateCreatesElement()
    {
        var wallpaper = new WallpaperState { DesignWidth = 1920, DesignHeight = 1080 };

        TextElementState element = new WallpaperWizardContentService().Add(
            wallpaper,
            WallpaperWizardContentKind.GregorianDate);

        Assert.Same(element, Assert.Single(wallpaper.TextElements));
        Assert.Equal("GregorianDate", element.DynamicType);
        Assert.Equal("{公历日期}", element.Text);
    }

    [Fact]
    public void QuickAddUsesAutomaticPlacement()
    {
        var wallpaper = new WallpaperState { DesignWidth = 1920, DesignHeight = 1080 };
        var service = new WallpaperWizardContentService();

        TextElementState date = service.Add(wallpaper, WallpaperWizardContentKind.GregorianDate);
        TextElementState custom = service.Add(wallpaper, WallpaperWizardContentKind.CustomText);

        Assert.NotEqual((100d, 100d), (date.X, date.Y));
        Assert.NotEqual((date.X, date.Y), (custom.X, custom.Y));
    }

    [Fact]
    public void DateElementsFormAVisualGroup()
    {
        var wallpaper = new WallpaperState { DesignWidth = 1920, DesignHeight = 1080 };
        var service = new WallpaperWizardContentService();

        TextElementState date = service.Add(wallpaper, WallpaperWizardContentKind.GregorianDate);
        TextElementState lunar = service.Add(wallpaper, WallpaperWizardContentKind.LunarDate);
        TextElementState weekday = service.Add(wallpaper, WallpaperWizardContentKind.DayOfWeek);

        Assert.Equal(date.X, lunar.X);
        Assert.Equal(date.X, weekday.X);
        Assert.True(date.Y < lunar.Y);
        Assert.True(lunar.Y < weekday.Y);
    }

    [Fact]
    public void PlacementPrefersAnalyzedSafeZone()
    {
        var wallpaper = new WallpaperState { DesignWidth = 1000, DesignHeight = 600 };
        var analysis = new WallpaperImageAnalysisResult
        {
            SafeTextZones = [new WallpaperSafeTextZone { Name = "TopLeft", SafetyScore = 1 }]
        };

        TextElementState element = new WallpaperWizardContentService().Add(
            wallpaper,
            WallpaperWizardContentKind.CustomText,
            analysis);

        Assert.Equal(72, element.X);
        Assert.Equal(72, element.Y);
    }
}
