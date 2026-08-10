using NewDesk.Models;
using NewDesk.Models.Ai;
using NewDesk.Models.Ai.Configuration;
using NewDesk.Services.Security;

namespace NewDesk.Services.Ai.Configuration;

public static class AiConfigurationSnapshotBuilder
{
    public static AiConfigurationSnapshot Build()
    {
        return Build(
            SettingsService.LoadSettings(),
            WallpaperService.LoadWallpapers(),
            DynamicDataService.LoadSources(),
            AiProviderRegistry.GetAllProviders());
    }

    public static AiConfigurationSnapshot Build(
        AppSettings settings,
        IEnumerable<WallpaperState> wallpapers,
        IEnumerable<DynamicDataSource> dynamicDataSources,
        IEnumerable<AiProviderConfig> providers)
    {
        var wallpaperList = wallpapers.ToList();
        return new AiConfigurationSnapshot
        {
            Display = SanitizedDisplaySnapshotService.Capture(),
            Settings = new AiAppSettingsSnapshot
            {
                Theme = settings.Theme,
                StartupBehavior = settings.StartupBehavior,
                CloseBehavior = settings.CloseBehavior,
                AutoLockMinutes = settings.AutoLockMinutes,
                LockOnWindowsLock = settings.LockOnWindowsLock,
                EnablePasswords = settings.EnablePasswords,
                EnableReminders = settings.EnableReminders,
                EnableWallpaper = settings.EnableWallpaper,
                EnableDynamicInfo = settings.EnableDynamicInfo,
                EnableNotifications = settings.EnableNotifications,
                AutoClearClipboard = settings.AutoClearClipboard,
                AutoClearClipboardSeconds = settings.AutoClearClipboardSeconds,
                AiNetworkMode = settings.AiNetworkMode,
                AllowAiPasswordMetadata = settings.AllowAiPasswordMetadata,
                AllowAiLogAnalysis = settings.AllowAiLogAnalysis
            },
            WallpaperRotation = new AiWallpaperRotationSnapshot
            {
                IsEnabled = settings.IsWallpaperRotationEnabled,
                IntervalMinutes = settings.WallpaperRotationIntervalMinutes,
                Mode = settings.WallpaperRotationMode
            },
            WallpaperCount = wallpaperList.Count,
            CurrentWallpaperName = settings.CurrentWallpaperName,
            Providers = providers.Select(provider => new AiProviderMetadata
            {
                ProviderId = provider.ProviderId,
                Name = provider.Name,
                Kind = provider.Kind,
                SelectedModel = provider.SelectedModel,
                IsLocal = NetworkEndpointClassifier.IsLocalEndpoint(provider.BaseUrl),
                IsEnabled = provider.IsEnabled
            }).ToList(),
            DynamicDataSources = dynamicDataSources.Select(source => new AiDynamicDataMetadata
            {
                Id = source.Id,
                Name = source.Name,
                Type = source.Type
            }).ToList(),
            Wallpapers = wallpaperList.Select(wallpaper => new AiWallpaperMetadata
            {
                Name = wallpaper.Name,
                DesignWidth = wallpaper.DesignWidth,
                DesignHeight = wallpaper.DesignHeight,
                ElementCount = wallpaper.TextElements.Count
            }).ToList()
        };
    }
}
