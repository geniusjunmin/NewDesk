using NewDesk.Services.Tutorials;
using Xunit;

namespace NewDesk.Tests;

public sealed class TutorialFeatureCoverageTests
{
    [Fact]
    public void ProductionCatalogOnlyAdvertisesCompletedPhaseDTutorial()
    {
        var tutorials = new TutorialCatalogService().Load();

        var bitcoin = Assert.Single(tutorials);
        Assert.Equal("dynamic.web.bitcoin", bitcoin.Id);
        Assert.Equal("DynamicInfo", bitcoin.Category);
        Assert.Equal("DynamicInfo,Wallpaper", bitcoin.RequiredFeature);
        Assert.Contains(bitcoin.Steps, step => step.CompletionEvent == TutorialEvents.WebDiscoveryCompleted);
        Assert.Contains(bitcoin.Steps, step => step.CompletionEvent == TutorialEvents.WallpaperApplied);
    }
}
