using NewDesk.Models;
using NewDesk.Services;
using Xunit;

namespace NewDesk.Tests;

public sealed class SettingsDiagnosticsTests
{
    [Fact]
    public void WallpaperReferenceRotationAndDynamicUsage_AreDiagnosed()
    {
        var settings = new AppSettings { CurrentWallpaperName = "missing", IsWallpaperRotationEnabled = true, EnableDynamicInfo = false };
        var wallpaper = new WallpaperState
        {
            Name = "present",
            TextElements = [new TextElementState { DynamicType = "DataSource", DataSourceId = "weather" }]
        };

        SettingsDiagnosticIssue[] issues = SettingsDiagnosticsService.Diagnose(settings, [wallpaper], []);

        Assert.Contains(issues, issue => issue.Code == "WallpaperRotationInsufficientItems");
        Assert.Contains(issues, issue => issue.Code == "CurrentWallpaperMissing" && issue.Severity == SettingsDiagnosticSeverity.Error);
        Assert.Contains(issues, issue => issue.Code == "DynamicInfoDisabledButUsed");
    }

    [Fact]
    public void PasswordWithoutAutoLock_IsDiagnosed()
    {
        var settings = new AppSettings { EnablePasswords = true, AutoLockMinutes = 0 };

        SettingsDiagnosticIssue[] issues = SettingsDiagnosticsService.Diagnose(settings, [], []);

        Assert.Contains(issues, issue => issue.Code == "PasswordVaultWithoutAutoLock");
    }

    [Fact]
    public void RecentUnrecoveredDynamicFailure_IsDiagnosed()
    {
        DateTime now = new(2026, 8, 8, 12, 0, 0, DateTimeKind.Local);
        var recent = new DynamicDataSource { Id = "recent", Name = "Recent", LastError = "timeout", LastErrorTime = now.AddHours(-1), LastSuccessfulTime = now.AddHours(-2) };
        var old = new DynamicDataSource { Id = "old", Name = "Old", LastError = "old timeout", LastErrorTime = now.AddDays(-2) };

        SettingsDiagnosticIssue[] issues = SettingsDiagnosticsService.Diagnose(new AppSettings(), [], [recent, old], now);

        Assert.Contains(issues, issue => issue.Code == "DynamicDataRecentFailure:recent");
        Assert.DoesNotContain(issues, issue => issue.Code == "DynamicDataRecentFailure:old");
    }
}
