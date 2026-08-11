using NewDesk.Models;

namespace NewDesk.Services;

public static class SettingsDiagnosticsService
{
    public static SettingsDiagnosticIssue[] Diagnose(
        AppSettings settings,
        IEnumerable<WallpaperState> wallpapers,
        IEnumerable<DynamicDataSource> dynamicDataSources,
        DateTime? now = null)
    {
        ArgumentNullException.ThrowIfNull(settings);
        var wallpaperList = wallpapers?.ToList() ?? [];
        var sourceList = dynamicDataSources?.ToList() ?? [];
        DateTime currentTime = now ?? DateTime.Now;
        var issues = new List<SettingsDiagnosticIssue>();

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

        foreach (DynamicDataSource source in sourceList.Where(source =>
                     !string.IsNullOrWhiteSpace(source.LastError) &&
                     source.LastErrorTime >= currentTime.AddHours(-24) &&
                     (source.LastSuccessfulTime == null || source.LastErrorTime >= source.LastSuccessfulTime)))
        {
            Add(issues, $"DynamicDataRecentFailure:{source.Id}", SettingsDiagnosticSeverity.Warning,
                $"动态数据源“{source.Name}”最近失败", source.LastError!);
        }

        return issues.ToArray();
    }

    private static void Add(ICollection<SettingsDiagnosticIssue> issues, string code,
        SettingsDiagnosticSeverity severity, string title, string message) => issues.Add(new SettingsDiagnosticIssue
        {
            Code = code,
            Severity = severity,
            Title = title,
            Message = message
        });
}
