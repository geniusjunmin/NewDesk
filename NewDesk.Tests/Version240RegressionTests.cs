using System.Reflection;
using NewDesk.Models;
using NewDesk.Services;
using Xunit;

namespace NewDesk.Tests;

public sealed class Version240RegressionTests
{
    [Fact]
    public void ProductAndAssemblyVersions_AreSynchronizedAt250()
    {
        string? assemblyVersion = typeof(AppVersionService).Assembly
            .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?
            .InformationalVersion.Split('+')[0];

        Assert.Equal("2.5.0", AppVersionService.Current);
        Assert.Equal("2.5.0", assemblyVersion);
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
