using NewDesk.Models;
using NewDesk.Models.Ai;
using NewDesk.Services;
using Xunit;

namespace NewDesk.Tests;

public sealed class SettingsDiagnosticsTests
{
    [Fact]
    public void MissingOrDisabledProvider_IsDiagnosedDeterministically()
    {
        var noProvider = Diagnose(providers: []);
        Assert.Contains(noProvider, issue => issue.Code == "NoAiProvider");

        var disabled = Diagnose(providers: [Provider("p", "http://localhost:11434/v1", enabled: false)]);
        Assert.Contains(disabled, issue => issue.Code == "AiProviderDisabled");
    }

    [Fact]
    public void ConflictingPrivacyAndPasswordSettings_AreDiagnosed()
    {
        var settings = new AppSettings
        {
            AiNetworkMode = AiNetworkMode.LocalOnly,
            AllowBackgroundCloudRequests = true,
            EnablePasswords = true,
            AutoLockMinutes = 0
        };

        var issues = Diagnose(settings: settings);

        Assert.Contains(issues, issue => issue.Code == "LocalOnlyBackgroundCloud");
        Assert.Contains(issues, issue => issue.Code == "PasswordVaultWithoutAutoLock");
    }

    [Fact]
    public void WallpaperReferenceRotationAndDynamicUsage_AreDiagnosed()
    {
        var settings = new AppSettings
        {
            CurrentWallpaperName = "missing",
            IsWallpaperRotationEnabled = true,
            EnableDynamicInfo = false
        };
        var wallpaper = new WallpaperState
        {
            Name = "present",
            TextElements = [new TextElementState { DynamicType = "DataSource", DataSourceId = "weather" }]
        };

        var issues = Diagnose(settings, [wallpaper]);

        Assert.Contains(issues, issue => issue.Code == "WallpaperRotationInsufficientItems");
        Assert.Contains(issues, issue => issue.Code == "CurrentWallpaperMissing" && issue.Severity == SettingsDiagnosticSeverity.Error);
        Assert.Contains(issues, issue => issue.Code == "DynamicInfoDisabledButUsed");
    }

    [Fact]
    public void RecentUnrecoveredDynamicFailure_IsDiagnosed()
    {
        DateTime now = new(2026, 8, 8, 12, 0, 0, DateTimeKind.Local);
        var recent = new DynamicDataSource
        {
            Id = "recent",
            Name = "Recent",
            LastError = "timeout",
            LastErrorTime = now.AddHours(-1),
            LastSuccessfulTime = now.AddHours(-2)
        };
        var old = new DynamicDataSource
        {
            Id = "old",
            Name = "Old",
            LastError = "old timeout",
            LastErrorTime = now.AddDays(-2)
        };

        var issues = SettingsDiagnosticsService.Diagnose(new AppSettings(), [], [recent, old], [], now);

        Assert.Contains(issues, issue => issue.Code == "DynamicDataRecentFailure:recent");
        Assert.DoesNotContain(issues, issue => issue.Code == "DynamicDataRecentFailure:old");
    }

    [Fact]
    public void CloudAiTextWithoutBothBackgroundGrants_IsDiagnosed()
    {
        var settings = new AppSettings { AllowBackgroundCloudRequests = true };
        var provider = Provider("cloud", "https://api.example.test/v1", enabled: true);
        var source = new DynamicDataSource
        {
            Id = "brief",
            Name = "Daily brief",
            Type = DynamicDataSourceType.AiText,
            AiProviderId = provider.ProviderId,
            AllowBackgroundCloudRequests = false
        };

        var issues = Diagnose(settings, sources: [source], providers: [provider]);

        Assert.Contains(issues, issue => issue.Code == "AiTextCloudBackgroundUnauthorized:brief");
    }

    private static SettingsDiagnosticIssue[] Diagnose(
        AppSettings? settings = null,
        IEnumerable<WallpaperState>? wallpapers = null,
        IEnumerable<DynamicDataSource>? sources = null,
        IEnumerable<AiProviderConfig>? providers = null) => SettingsDiagnosticsService.Diagnose(
            settings ?? new AppSettings(),
            wallpapers ?? [],
            sources ?? [],
            providers ?? []);

    private static AiProviderConfig Provider(string id, string endpoint, bool enabled) => new()
    {
        ProviderId = id,
        BaseUrl = endpoint,
        IsEnabled = enabled
    };
}
