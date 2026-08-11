using NewDesk.Models;

namespace NewDesk.Services.DynamicData;

public sealed class WallpaperDynamicDataIntegrationResult
{
    public bool IsSuccess { get; init; }
    public WallpaperState? Wallpaper { get; init; }
    public TextElementState? Element { get; init; }
    public string Error { get; init; } = string.Empty;
}

public static class WallpaperDynamicDataIntegrationService
{
    public static WallpaperDynamicDataIntegrationResult Add(
        IList<WallpaperState> wallpapers,
        string? currentWallpaperName,
        DynamicDataSource source)
    {
        WallpaperState? wallpaper = wallpapers.FirstOrDefault(item =>
            string.Equals(item.Name, currentWallpaperName, StringComparison.Ordinal));
        wallpaper ??= wallpapers.FirstOrDefault();
        if (wallpaper == null)
            return new WallpaperDynamicDataIntegrationResult { Error = "没有可编辑的壁纸。" };

        TextElementState? element = WallpaperEditorElementFactory.CreateDataSourceElement(source, wallpaper);
        if (element == null)
            return new WallpaperDynamicDataIntegrationResult { Error = "动态信息不存在。" };
        wallpaper.TextElements.Add(element);
        int requested = source.RefreshIntervalMinutes;
        if (requested > 0 && (wallpaper.RefreshIntervalMinutes <= 0 || requested < wallpaper.RefreshIntervalMinutes))
            wallpaper.RefreshIntervalMinutes = requested;

        return new WallpaperDynamicDataIntegrationResult
        {
            IsSuccess = true,
            Wallpaper = wallpaper,
            Element = element
        };
    }
}
