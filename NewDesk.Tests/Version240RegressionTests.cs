using System.Reflection;
using NewDesk.Models;
using NewDesk.Models.Ai.Configuration;
using NewDesk.Services;
using NewDesk.Services.Ai.Configuration;
using Xunit;

namespace NewDesk.Tests;

public sealed class Version240RegressionTests
{
    [Fact]
    public void ProductAndAssemblyVersions_AreSynchronizedAt240()
    {
        string? assemblyVersion = typeof(AppVersionService).Assembly
            .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?
            .InformationalVersion.Split('+')[0];

        Assert.Equal("2.4.0", AppVersionService.Current);
        Assert.Equal("2.4.0", assemblyVersion);
    }

    [Fact]
    public void AiWallpaper_CannotInventVisualDynamicDataSource()
    {
        var plan = new AiConfigurationPlan
        {
            Version = 1,
            Title = "test",
            Wallpaper = new WallpaperDesignPlan
            {
                Elements =
                [
                    new WallpaperElementPlan
                    {
                        ElementType = "DataSource",
                        DataSourceRef = "invented-id",
                        Color = "#FFFFFF",
                        FontSize = 36
                    }
                ]
            }
        };

        AiConfigurationValidationResult result = new AiConfigurationPlanValidator().Validate(
            plan,
            new AiConfigurationSnapshot
            {
                DynamicDataSources = [new AiDynamicDataMetadata { Id = "existing-id" }]
            },
            AiSetupMode.SuggestOnly);

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, error => error.Contains("invented-id", StringComparison.Ordinal));
    }

    [Fact]
    public void LegacyWallpaperApiElement_RemainsCompatible()
    {
        var legacy = new TextElementState
        {
            DynamicType = "Api",
            ApiUrl = "https://example.test/value",
            ApiRegex = "value=(.*)",
            ApiPrefix = "Value: "
        };

        Assert.Equal("Api", legacy.DynamicType);
        Assert.Null(legacy.DataSourceId);
        Assert.Equal("https://example.test/value", legacy.ApiUrl);
    }
}
