using NewDesk.Models;
using NewDesk.Models.DynamicData;
using NewDesk.Services;
using NewDesk.Services.DynamicData;
using Xunit;

namespace NewDesk.Tests;

public sealed class DynamicDataPhase7CoreTests
{
    [Fact]
    public void RefreshPolicy_EnforcesOrdinaryBrowserWeatherAndAdvancedFloors()
    {
        var ordinary = NewSource(DynamicDataAcquisitionKind.StaticHtml);
        var browser = NewSource(DynamicDataAcquisitionKind.BrowserDom);
        var weather = BuiltInDynamicDataPresetFactory.CreateWeather("London");

        Assert.Equal(5, DynamicDataRefreshPolicy.Normalize(ordinary, 1));
        Assert.Equal(15, DynamicDataRefreshPolicy.Normalize(browser, 1));
        Assert.Equal(30, DynamicDataRefreshPolicy.Normalize(weather, 5));
        Assert.Equal(1, DynamicDataRefreshPolicy.Normalize(ordinary, 1, advancedMode: true));
        Assert.Equal(0, DynamicDataRefreshPolicy.Normalize(browser, 0));
    }

    [Fact]
    public void Presentation_NumberBuildsValidatedTypedTransform()
    {
        var result = DynamicValuePresentationService.Build(" £1,234.567 ", new DynamicValuePresentation
        {
            Kind = DynamicValuePresentationKind.Number,
            DecimalPlaces = 2,
            Prefix = "BTC: "
        });

        Assert.True(result.IsValid, result.Error);
        Assert.Equal("BTC: 1234.57", result.Preview);
        Assert.Equal(DynamicDataTransformMode.Script, result.TransformMode);
        Assert.DoesNotContain("javascript", result.TransformScript, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Presentation_CurrencyPreservesOriginalValue()
    {
        var result = DynamicValuePresentationService.Build("£123.45", new DynamicValuePresentation
        {
            Kind = DynamicValuePresentationKind.Currency,
            DecimalPlaces = 0
        });

        Assert.True(result.IsValid, result.Error);
        Assert.Equal("£123.45", result.Preview);
        Assert.Equal(DynamicDataTransformMode.None, result.TransformMode);
    }

    [Fact]
    public void SourceFactory_UsesNearbyLabelAndVerifiedRecipe()
    {
        var selection = new WebElementSelection
        {
            PageUrl = "https://example.test/weather",
            PageTitle = "Weather dashboard",
            SelectedText = "18°C",
            NearbyText = "London temperature"
        };
        var candidate = new DynamicDataDiscoveryCandidate
        {
            DisplayValue = "18°C",
            Recipe = new DynamicExtractionRecipe
            {
                AcquisitionKind = DynamicDataAcquisitionKind.StaticHtml,
                ExtractionKind = DynamicDataExtractionKind.CssText,
                RequestUrl = selection.PageUrl,
                CssSelectors = ["#temperature"]
            },
            ValidationResult = new DynamicDataCandidateValidation { IsValid = true }
        };

        DynamicDataSource source = DynamicDataSourceFactory.FromSelection(selection, candidate);

        Assert.Equal("London temperature", source.Name);
        Assert.Equal("18°C", source.LastCachedValue);
        Assert.Same(candidate.Recipe, source.Recipe);
        Assert.Equal(DynamicDataSourceHealth.Healthy, source.Health);
    }

    [Fact]
    public void WallpaperIntegration_AddsNewDataSourceAtSafeBottomRight()
    {
        var wallpaper = new WallpaperState
        {
            Name = "Current",
            DesignWidth = 1920,
            DesignHeight = 1080,
            TextElements = [new TextElementState { ZIndex = 4 }]
        };
        var source = NewSource(DynamicDataAcquisitionKind.StaticHtml);
        source.Id = "london";
        source.Name = "London Temperature";
        source.RefreshIntervalMinutes = 10;

        WallpaperDynamicDataIntegrationResult result = WallpaperDynamicDataIntegrationService.Add(
            [wallpaper], "Current", source);

        Assert.True(result.IsSuccess, result.Error);
        Assert.Equal("DataSource", result.Element!.DynamicType);
        Assert.Equal("london", result.Element.DataSourceId);
        Assert.InRange(result.Element.X, 1200, 1900);
        Assert.InRange(result.Element.Y, 800, 1050);
        Assert.Equal(5, result.Element.ZIndex);
        Assert.Equal(10, wallpaper.RefreshIntervalMinutes);
    }

    private static DynamicDataSource NewSource(DynamicDataAcquisitionKind kind) => new()
    {
        Recipe = new DynamicExtractionRecipe { AcquisitionKind = kind }
    };
}
