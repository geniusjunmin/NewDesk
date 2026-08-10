using NewDesk.Models;
using NewDesk.Models.Ai.Configuration;

namespace NewDesk.Services.Ai.Configuration;

public static class ConfigurationRiskModel
{
    private static readonly HashSet<string> PrivacyFlags = new(StringComparer.Ordinal)
    {
        nameof(AppSettingsPatch.AllowAiClipboard),
        nameof(AppSettingsPatch.AllowAiReminderContext),
        nameof(AppSettingsPatch.AllowAiWallpaperContext),
        nameof(AppSettingsPatch.AllowAiDynamicDataContext),
        nameof(AppSettingsPatch.AllowAiSystemInfo),
        nameof(AppSettingsPatch.AllowAiPasswordMetadata),
        nameof(AppSettingsPatch.AllowAiLogAnalysis),
        nameof(AppSettingsPatch.AllowBackgroundCloudRequests)
    };

    public static ConfigurationRiskLevel GetRisk(
        string propertyName,
        AppSettings current,
        object? recommended)
    {
        if (PrivacyFlags.Contains(propertyName))
        {
            bool currentValue = (bool)(typeof(AppSettings).GetProperty(propertyName)?.GetValue(current) ?? false);
            return !currentValue && recommended is true
                ? ConfigurationRiskLevel.High
                : ConfigurationRiskLevel.Low;
        }

        if (propertyName == nameof(AppSettingsPatch.AiNetworkMode) && recommended is AiNetworkMode mode)
        {
            return mode > current.AiNetworkMode
                ? ConfigurationRiskLevel.High
                : ConfigurationRiskLevel.Low;
        }

        return propertyName switch
        {
            nameof(AppSettingsPatch.WindowsAutoStart) or
            nameof(AppSettingsPatch.AutoLockMinutes) or
            nameof(AppSettingsPatch.AutoClearClipboard) or
            nameof(AppSettingsPatch.AutoClearClipboardSeconds) or
            nameof(AppSettingsPatch.MainWindowHotkey) or
            nameof(AppSettingsPatch.AiQuickHotkey) or
            nameof(AppSettingsPatch.CommandPaletteHotkey) or
            nameof(AppSettingsPatch.ClipboardAiHotkey) => ConfigurationRiskLevel.Medium,

            nameof(AppSettingsPatch.Theme) or
            nameof(AppSettingsPatch.LockOnWindowsLock) or
            nameof(AppSettingsPatch.StartupBehavior) or
            nameof(AppSettingsPatch.CloseBehavior) or
            nameof(AppSettingsPatch.EnablePasswords) or
            nameof(AppSettingsPatch.EnableReminders) or
            nameof(AppSettingsPatch.EnableWallpaper) or
            nameof(AppSettingsPatch.EnableDynamicInfo) or
            nameof(AppSettingsPatch.EnableNotifications) or
            nameof(AppSettingsPatch.EnableAiAssistant) or
            nameof(AppSettingsPatch.IsWallpaperRotationEnabled) or
            nameof(AppSettingsPatch.WallpaperRotationIntervalMinutes) or
            nameof(AppSettingsPatch.WallpaperRotationMode) => ConfigurationRiskLevel.Low,

            _ => ConfigurationRiskLevel.Forbidden
        };
    }
}
