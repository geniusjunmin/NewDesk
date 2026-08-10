using NewDesk.Models;
using NewDesk.Models.Ai.Configuration;
using NewDesk.Services.Ai.Configuration;
using Xunit;

namespace NewDesk.Tests;

public sealed class AiConfigurationValidatorTests
{
    private readonly AiConfigurationPlanValidator _validator = new();

    [Fact]
    public void InvalidAutoLockAndWallpaperInterval_Rejected()
    {
        var plan = ValidPlan();
        plan.Settings.AutoLockMinutes = 7;
        plan.Settings.WallpaperRotationIntervalMinutes = 1;

        var result = _validator.Validate(plan, new AiConfigurationSnapshot(), AiSetupMode.SmartApply);

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, error => error.Contains("AutoLockMinutes"));
        Assert.Contains(result.Errors, error => error.Contains("5 分钟"));
    }

    [Fact]
    public void WallpaperOnly_NonWallpaperSettingRejected()
    {
        var plan = ValidPlan();
        plan.Settings.Theme = ThemeMode.Dark;

        var result = _validator.Validate(plan, new AiConfigurationSnapshot(), AiSetupMode.WallpaperOnly);

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, error => error.Contains("WallpaperOnly"));
    }

    [Fact]
    public void UnknownDataSource_Rejected()
    {
        var plan = ValidPlan();
        plan.Wallpaper = new WallpaperDesignPlan
        {
            Elements = [new WallpaperElementPlan { ElementType = "DataSource", DataSourceRef = "missing" }]
        };

        var result = _validator.Validate(plan, new AiConfigurationSnapshot(), AiSetupMode.SmartApply);

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, error => error.Contains("不存在"));
    }

    [Fact]
    public void LocalFilePath_Rejected()
    {
        var plan = ValidPlan();
        plan.Summary = @"Use C:\Users\Alice\Pictures\private.jpg";

        var result = _validator.Validate(plan, new AiConfigurationSnapshot(), AiSetupMode.SmartApply);

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, error => error.Contains("本地文件路径"));
    }

    private static AiConfigurationPlan ValidPlan() => new()
    {
        Title = "Safe plan",
        Settings = new AppSettingsPatch()
    };
}
