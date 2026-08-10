using NewDesk.Models;
using NewDesk.Models.Ai.Configuration;

namespace NewDesk.Services.Ai.Configuration;

public static class ConfigurationDiffService
{
    public static IReadOnlyList<ConfigurationDiffItem> Create(
        AppSettings current,
        bool currentWindowsAutoStart,
        AiConfigurationPlan plan,
        AiConfigurationSnapshot? snapshot = null)
    {
        var result = new List<ConfigurationDiffItem>();
        var patch = plan.Settings;

        AddSetting(result, plan, current, nameof(patch.Theme), "主题", current.Theme, patch.Theme);
        AddSetting(result, plan, current, nameof(patch.StartupBehavior), "启动行为", current.StartupBehavior, patch.StartupBehavior);
        AddSetting(result, plan, current, nameof(patch.CloseBehavior), "关闭行为", current.CloseBehavior, patch.CloseBehavior);
        AddSetting(result, plan, current, nameof(patch.AutoLockMinutes), "密码库自动锁定", current.AutoLockMinutes, patch.AutoLockMinutes);
        AddSetting(result, plan, current, nameof(patch.LockOnWindowsLock), "Windows 锁屏时锁定密码库", current.LockOnWindowsLock, patch.LockOnWindowsLock);
        AddSetting(result, plan, current, nameof(patch.EnablePasswords), "密码管理", current.EnablePasswords, patch.EnablePasswords);
        AddSetting(result, plan, current, nameof(patch.EnableReminders), "提醒事项", current.EnableReminders, patch.EnableReminders);
        AddSetting(result, plan, current, nameof(patch.EnableWallpaper), "桌面壁纸", current.EnableWallpaper, patch.EnableWallpaper);
        AddSetting(result, plan, current, nameof(patch.EnableDynamicInfo), "动态信息", current.EnableDynamicInfo, patch.EnableDynamicInfo);
        AddSetting(result, plan, current, nameof(patch.EnableNotifications), "通知", current.EnableNotifications, patch.EnableNotifications);
        AddSetting(result, plan, current, nameof(patch.AutoClearClipboard), "自动清理剪贴板", current.AutoClearClipboard, patch.AutoClearClipboard);
        AddSetting(result, plan, current, nameof(patch.AutoClearClipboardSeconds), "剪贴板清理等待时间", current.AutoClearClipboardSeconds, patch.AutoClearClipboardSeconds);
        AddSetting(result, plan, current, nameof(patch.EnableAiAssistant), "AI 助手", current.EnableAiAssistant, patch.EnableAiAssistant);
        AddSetting(result, plan, current, nameof(patch.IsWallpaperRotationEnabled), "壁纸轮换", current.IsWallpaperRotationEnabled, patch.IsWallpaperRotationEnabled);
        AddSetting(result, plan, current, nameof(patch.WallpaperRotationIntervalMinutes), "壁纸轮换间隔", current.WallpaperRotationIntervalMinutes, patch.WallpaperRotationIntervalMinutes);
        AddSetting(result, plan, current, nameof(patch.WallpaperRotationMode), "壁纸轮换模式", current.WallpaperRotationMode, patch.WallpaperRotationMode);
        AddSetting(result, plan, current, nameof(patch.WindowsAutoStart), "Windows 开机启动", currentWindowsAutoStart, patch.WindowsAutoStart);
        AddSetting(result, plan, current, nameof(patch.MainWindowHotkey), "主窗口快捷键", current.MainWindowHotkey, patch.MainWindowHotkey);
        AddSetting(result, plan, current, nameof(patch.AiQuickHotkey), "AI 快捷窗口快捷键", current.AiQuickHotkey, patch.AiQuickHotkey);
        AddSetting(result, plan, current, nameof(patch.CommandPaletteHotkey), "命令面板快捷键", current.CommandPaletteHotkey, patch.CommandPaletteHotkey);
        AddSetting(result, plan, current, nameof(patch.ClipboardAiHotkey), "剪贴板 AI 快捷键", current.ClipboardAiHotkey, patch.ClipboardAiHotkey);
        AddSetting(result, plan, current, nameof(patch.AiNetworkMode), "AI 网络模式", current.AiNetworkMode, patch.AiNetworkMode);
        AddSetting(result, plan, current, nameof(patch.AllowAiClipboard), "允许 AI 使用剪贴板", current.AllowAiClipboard, patch.AllowAiClipboard);
        AddSetting(result, plan, current, nameof(patch.AllowAiReminderContext), "允许 AI 使用提醒摘要", current.AllowAiReminderContext, patch.AllowAiReminderContext);
        AddSetting(result, plan, current, nameof(patch.AllowAiWallpaperContext), "允许 AI 使用壁纸摘要", current.AllowAiWallpaperContext, patch.AllowAiWallpaperContext);
        AddSetting(result, plan, current, nameof(patch.AllowAiDynamicDataContext), "允许 AI 使用动态数据摘要", current.AllowAiDynamicDataContext, patch.AllowAiDynamicDataContext);
        AddSetting(result, plan, current, nameof(patch.AllowAiSystemInfo), "允许 AI 使用系统信息", current.AllowAiSystemInfo, patch.AllowAiSystemInfo);
        AddSetting(result, plan, current, nameof(patch.AllowAiPasswordMetadata), "允许 AI 使用密码元数据", current.AllowAiPasswordMetadata, patch.AllowAiPasswordMetadata);
        AddSetting(result, plan, current, nameof(patch.AllowAiLogAnalysis), "允许 AI 分析日志", current.AllowAiLogAnalysis, patch.AllowAiLogAnalysis);
        AddSetting(result, plan, current, nameof(patch.AllowBackgroundCloudRequests), "允许后台云端 AI", current.AllowBackgroundCloudRequests, patch.AllowBackgroundCloudRequests);

        if (plan.Wallpaper != null)
        {
            result.Add(new ConfigurationDiffItem
            {
                ComponentType = ConfigurationComponentType.Wallpaper,
                ComponentId = "wallpaper",
                PropertyName = "wallpaper",
                DisplayName = "AI 桌面设计",
                CurrentValue = string.IsNullOrWhiteSpace(current.CurrentWallpaperName) ? "未启用" : current.CurrentWallpaperName,
                RecommendedValue = plan.Wallpaper.Name,
                Reason = string.IsNullOrWhiteSpace(plan.Wallpaper.ReasoningSummary)
                    ? "根据你的描述创建桌面布局。"
                    : plan.Wallpaper.ReasoningSummary,
                RiskLevel = ConfigurationRiskLevel.Low,
                IsSelected = true
            });
        }

        foreach (DynamicDataDraft draft in plan.DynamicDataDrafts.Where(item => item.Kind != DynamicDataDraftKind.Existing))
        {
            ConfigurationRiskLevel risk = GetDynamicDataRisk(draft, snapshot);
            result.Add(new ConfigurationDiffItem
            {
                ComponentType = ConfigurationComponentType.DynamicData,
                ComponentId = draft.DraftRef,
                PropertyName = draft.DraftRef ?? string.Empty,
                DisplayName = draft.Kind == DynamicDataDraftKind.WeatherPreset
                    ? $"新建动态数据：{draft.Name}"
                    : $"AI 动态文本：{draft.Name}",
                CurrentValue = "未创建",
                RecommendedValue = draft.Kind == DynamicDataDraftKind.WeatherPreset
                    ? $"内置天气（{draft.RefreshIntervalMinutes} 分钟）"
                    : $"AI 文本（{draft.RefreshIntervalMinutes} 分钟）",
                Reason = plan.Reasons.FirstOrDefault(reason => reason.PropertyName == draft.DraftRef)?.Reason
                    ?? "为桌面提供所需的动态内容。",
                RiskLevel = risk,
                IsSelected = risk is ConfigurationRiskLevel.Low or ConfigurationRiskLevel.Medium
            });
        }

        return result;
    }

    private static ConfigurationRiskLevel GetDynamicDataRisk(
        DynamicDataDraft draft,
        AiConfigurationSnapshot? snapshot)
    {
        if (draft.Kind == DynamicDataDraftKind.WeatherPreset) return ConfigurationRiskLevel.Low;
        if (draft.Kind != DynamicDataDraftKind.AiText) return ConfigurationRiskLevel.Low;
        bool isLocal = snapshot?.Providers.FirstOrDefault(provider =>
            string.Equals(provider.ProviderId, draft.ProviderId, StringComparison.Ordinal))?.IsLocal == true;
        return isLocal ? ConfigurationRiskLevel.Low : ConfigurationRiskLevel.Medium;
    }

    private static void AddSetting<T>(
        ICollection<ConfigurationDiffItem> result,
        AiConfigurationPlan plan,
        AppSettings currentSettings,
        string propertyName,
        string displayName,
        T current,
        T? recommended)
    {
        if (recommended is null || EqualityComparer<T>.Default.Equals(current, recommended)) return;
        ConfigurationRiskLevel risk = ConfigurationRiskModel.GetRisk(propertyName, currentSettings, recommended);
        result.Add(new ConfigurationDiffItem
        {
            ComponentType = ConfigurationComponentType.Setting,
            ComponentId = propertyName,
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
