using NewDesk.Models;
using NewDesk.Models.Ai.Configuration;

namespace NewDesk.Services.Ai.Configuration;

public static class ConfigurationDiffService
{
    public static IReadOnlyList<ConfigurationDiffItem> Create(
        AppSettings current,
        bool currentWindowsAutoStart,
        AiConfigurationPlan plan)
    {
        var result = new List<ConfigurationDiffItem>();
        var patch = plan.Settings;

        Add(result, plan, current, nameof(patch.Theme), "主题", current.Theme, patch.Theme);
        Add(result, plan, current, nameof(patch.StartupBehavior), "启动行为", current.StartupBehavior, patch.StartupBehavior);
        Add(result, plan, current, nameof(patch.CloseBehavior), "关闭行为", current.CloseBehavior, patch.CloseBehavior);
        Add(result, plan, current, nameof(patch.AutoLockMinutes), "密码库自动锁定", current.AutoLockMinutes, patch.AutoLockMinutes);
        Add(result, plan, current, nameof(patch.EnablePasswords), "密码管理", current.EnablePasswords, patch.EnablePasswords);
        Add(result, plan, current, nameof(patch.EnableReminders), "提醒事项", current.EnableReminders, patch.EnableReminders);
        Add(result, plan, current, nameof(patch.EnableWallpaper), "桌面壁纸", current.EnableWallpaper, patch.EnableWallpaper);
        Add(result, plan, current, nameof(patch.EnableDynamicInfo), "动态信息", current.EnableDynamicInfo, patch.EnableDynamicInfo);
        Add(result, plan, current, nameof(patch.EnableNotifications), "通知", current.EnableNotifications, patch.EnableNotifications);
        Add(result, plan, current, nameof(patch.EnableAiAssistant), "AI 助手", current.EnableAiAssistant, patch.EnableAiAssistant);
        Add(result, plan, current, nameof(patch.IsWallpaperRotationEnabled), "壁纸轮换", current.IsWallpaperRotationEnabled, patch.IsWallpaperRotationEnabled);
        Add(result, plan, current, nameof(patch.WallpaperRotationIntervalMinutes), "壁纸轮换间隔", current.WallpaperRotationIntervalMinutes, patch.WallpaperRotationIntervalMinutes);
        Add(result, plan, current, nameof(patch.WallpaperRotationMode), "壁纸轮换模式", current.WallpaperRotationMode, patch.WallpaperRotationMode);
        Add(result, plan, current, nameof(patch.WindowsAutoStart), "Windows 开机启动", currentWindowsAutoStart, patch.WindowsAutoStart);
        Add(result, plan, current, nameof(patch.MainWindowHotkey), "主窗口快捷键", current.MainWindowHotkey, patch.MainWindowHotkey);
        Add(result, plan, current, nameof(patch.AiQuickHotkey), "AI 快捷窗口快捷键", current.AiQuickHotkey, patch.AiQuickHotkey);
        Add(result, plan, current, nameof(patch.CommandPaletteHotkey), "命令面板快捷键", current.CommandPaletteHotkey, patch.CommandPaletteHotkey);
        Add(result, plan, current, nameof(patch.ClipboardAiHotkey), "剪贴板 AI 快捷键", current.ClipboardAiHotkey, patch.ClipboardAiHotkey);
        Add(result, plan, current, nameof(patch.AiNetworkMode), "AI 网络模式", current.AiNetworkMode, patch.AiNetworkMode);
        Add(result, plan, current, nameof(patch.AllowAiClipboard), "允许 AI 使用剪贴板", current.AllowAiClipboard, patch.AllowAiClipboard);
        Add(result, plan, current, nameof(patch.AllowAiReminderContext), "允许 AI 使用提醒摘要", current.AllowAiReminderContext, patch.AllowAiReminderContext);
        Add(result, plan, current, nameof(patch.AllowAiWallpaperContext), "允许 AI 使用壁纸摘要", current.AllowAiWallpaperContext, patch.AllowAiWallpaperContext);
        Add(result, plan, current, nameof(patch.AllowAiDynamicDataContext), "允许 AI 使用动态数据摘要", current.AllowAiDynamicDataContext, patch.AllowAiDynamicDataContext);
        Add(result, plan, current, nameof(patch.AllowAiSystemInfo), "允许 AI 使用系统信息", current.AllowAiSystemInfo, patch.AllowAiSystemInfo);
        Add(result, plan, current, nameof(patch.AllowBackgroundCloudRequests), "允许后台云端 AI", current.AllowBackgroundCloudRequests, patch.AllowBackgroundCloudRequests);
        return result;
    }

    private static void Add<T>(
        ICollection<ConfigurationDiffItem> result,
        AiConfigurationPlan plan,
        AppSettings currentSettings,
        string propertyName,
        string displayName,
        T current,
        T? recommended)
    {
        if (recommended is null || EqualityComparer<T>.Default.Equals(current, recommended)) return;
        var risk = ConfigurationRiskModel.GetRisk(propertyName, currentSettings, recommended);
        result.Add(new ConfigurationDiffItem
        {
            PropertyName = propertyName,
            DisplayName = displayName,
            CurrentValue = current?.ToString() ?? string.Empty,
            RecommendedValue = recommended.ToString() ?? string.Empty,
            Reason = plan.Reasons.FirstOrDefault(reason => reason.PropertyName == propertyName)?.Reason
                ?? "根据你的描述调整此设置。",
            RiskLevel = risk,
            IsSelected = risk is ConfigurationRiskLevel.Low or ConfigurationRiskLevel.Medium
        });
    }
}
