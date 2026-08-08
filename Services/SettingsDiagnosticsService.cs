using NewDesk.Models;
using NewDesk.Models.Ai;
using NewDesk.Services.Security;

namespace NewDesk.Services;

public static class SettingsDiagnosticsService
{
    public static SettingsDiagnosticIssue[] Diagnose(
        AppSettings settings,
        IEnumerable<WallpaperState> wallpapers,
        IEnumerable<DynamicDataSource> dynamicDataSources,
        IEnumerable<AiProviderConfig> providers,
        DateTime? now = null)
    {
        ArgumentNullException.ThrowIfNull(settings);
        var wallpaperList = wallpapers?.ToList() ?? new List<WallpaperState>();
        var sourceList = dynamicDataSources?.ToList() ?? new List<DynamicDataSource>();
        var providerList = providers?.ToList() ?? new List<AiProviderConfig>();
        DateTime currentTime = now ?? DateTime.Now;
        var issues = new List<SettingsDiagnosticIssue>();

        if (providerList.Count == 0)
            Add(issues, "NoAiProvider", SettingsDiagnosticSeverity.Info, "尚未配置 AI 服务", "AI 功能可选；需要使用 AI 时再配置本地或云端 Provider。");
        else if (!providerList.Any(provider => provider.IsEnabled))
            Add(issues, "AiProviderDisabled", SettingsDiagnosticSeverity.Warning, "AI 服务均已禁用", "至少启用一个 Provider 才能使用 AI 功能。");

        if (settings.AiNetworkMode == AiNetworkMode.LocalOnly && settings.AllowBackgroundCloudRequests)
            Add(issues, "LocalOnlyBackgroundCloud", SettingsDiagnosticSeverity.Warning, "本地模式与后台云授权冲突", "当前是 LocalOnly，后台云端授权不会生效，建议关闭该授权。");

        if (settings.IsWallpaperRotationEnabled && wallpaperList.Count < 2)
            Add(issues, "WallpaperRotationInsufficientItems", SettingsDiagnosticSeverity.Warning, "壁纸轮播数量不足", "轮播至少需要两张壁纸。");

        if (!string.IsNullOrWhiteSpace(settings.CurrentWallpaperName) &&
            !wallpaperList.Any(wallpaper => string.Equals(wallpaper.Name, settings.CurrentWallpaperName, StringComparison.Ordinal)))
            Add(issues, "CurrentWallpaperMissing", SettingsDiagnosticSeverity.Error, "当前壁纸不存在", $"设置引用的壁纸“{settings.CurrentWallpaperName}”已不存在。");

        bool wallpaperUsesDataSource = wallpaperList
            .SelectMany(wallpaper => wallpaper.TextElements)
            .Any(element => string.Equals(element.DynamicType, "DataSource", StringComparison.OrdinalIgnoreCase) ||
                            !string.IsNullOrWhiteSpace(element.DataSourceId));
        if (!settings.EnableDynamicInfo && wallpaperUsesDataSource)
            Add(issues, "DynamicInfoDisabledButUsed", SettingsDiagnosticSeverity.Warning, "桌面使用了已禁用的动态信息", "启用动态信息，或从壁纸中移除数据源元素。");

        if (settings.EnablePasswords && settings.AutoLockMinutes == 0)
            Add(issues, "PasswordVaultWithoutAutoLock", SettingsDiagnosticSeverity.Warning, "密码库未自动锁定", "建议为已启用的密码库设置自动锁定时间。");

        foreach (var source in sourceList.Where(source =>
                     !string.IsNullOrWhiteSpace(source.LastError) &&
                     source.LastErrorTime >= currentTime.AddHours(-24) &&
                     (source.LastSuccessfulTime == null || source.LastErrorTime >= source.LastSuccessfulTime)))
        {
            Add(issues, $"DynamicDataRecentFailure:{source.Id}", SettingsDiagnosticSeverity.Warning,
                $"动态数据源“{source.Name}”最近失败", source.LastError!);
        }

        var providersById = providerList.ToDictionary(provider => provider.ProviderId, StringComparer.Ordinal);
        foreach (var source in sourceList.Where(source => source.Type == DynamicDataSourceType.AiText))
        {
            if (string.IsNullOrWhiteSpace(source.AiProviderId) ||
                !providersById.TryGetValue(source.AiProviderId, out var provider) ||
                NetworkEndpointClassifier.IsLocalEndpoint(provider.BaseUrl))
                continue;

            if (!source.AllowBackgroundCloudRequests || !settings.AllowBackgroundCloudRequests)
                Add(issues, $"AiTextCloudBackgroundUnauthorized:{source.Id}", SettingsDiagnosticSeverity.Warning,
                    $"AI Text“{source.Name}”不能后台更新", "该数据源使用 Cloud Provider，但数据源级或全局后台 Cloud 授权未开启。");
        }

        return issues.ToArray();
    }

    private static void Add(
        ICollection<SettingsDiagnosticIssue> issues,
        string code,
        SettingsDiagnosticSeverity severity,
        string title,
        string message) => issues.Add(new SettingsDiagnosticIssue
        {
            Code = code,
            Severity = severity,
            Title = title,
            Message = message
        });
}
