using NewDesk.Models;

namespace NewDesk.Services;

public sealed record LegacyWallpaperApiReference(
    WallpaperState Wallpaper,
    TextElementState Element,
    string DisplayText,
    string EndpointHost);

public static class LegacyWallpaperApiService
{
    public static bool IsLegacyApi(TextElementState element) =>
        string.Equals(element.DynamicType, "Api", StringComparison.OrdinalIgnoreCase) ||
        element.Text.Contains("{API数据}", StringComparison.Ordinal) &&
        string.IsNullOrWhiteSpace(element.DataSourceId);

    public static IReadOnlyList<LegacyWallpaperApiReference> Find(IEnumerable<WallpaperState> wallpapers) =>
        wallpapers.SelectMany(wallpaper => wallpaper.TextElements
                .Where(IsLegacyApi)
                .Select(element => new LegacyWallpaperApiReference(
                    wallpaper,
                    element,
                    FriendlyText(element),
                    EndpointHost(element.ApiUrl))))
            .ToList();

    public static bool Remove(List<WallpaperState> wallpapers, string wallpaperName, Guid elementId)
    {
        WallpaperState? wallpaper = wallpapers.FirstOrDefault(item =>
            string.Equals(item.Name, wallpaperName, StringComparison.Ordinal));
        TextElementState? element = wallpaper?.TextElements.FirstOrDefault(item => item.Id == elementId);
        return element != null && IsLegacyApi(element) && wallpaper!.TextElements.Remove(element);
    }

    private static string FriendlyText(TextElementState element)
    {
        string text = string.IsNullOrWhiteSpace(element.Text) ? "旧版 API" : element.Text;
        return text.Replace("{API数据}", "API 数据", StringComparison.Ordinal);
    }

    private static string EndpointHost(string? url)
    {
        if (Uri.TryCreate(url, UriKind.Absolute, out Uri? uri)) return uri.Host;
        return "地址未配置";
    }
}
