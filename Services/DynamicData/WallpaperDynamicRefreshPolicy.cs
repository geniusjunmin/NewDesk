using NewDesk.Models;
using NewDesk.Models.DynamicData;

namespace NewDesk.Services.DynamicData;

public static class WallpaperDynamicRefreshPolicy
{
    public const int DefaultRefreshIntervalMinutes = 15;

    public static bool HasDynamicContent(WallpaperState wallpaper) =>
        wallpaper.TextElements.Any(element =>
            element.IsVisible &&
            (element.DynamicType is "Api" or "DataSource" || !string.IsNullOrWhiteSpace(element.DataSourceId)));

    public static int RecommendForSource(DynamicDataSource source)
    {
        if (source.Type == DynamicDataSourceType.AiText && !source.AllowBackgroundCloudRequests)
            return 0;

        int requested = source.RefreshIntervalMinutes > 0
            ? source.RefreshIntervalMinutes
            : DefaultRefreshIntervalMinutes;
        return DynamicDataRefreshPolicy.Normalize(source, requested);
    }

    public static int ApplySourceRecommendation(WallpaperState wallpaper, DynamicDataSource source)
    {
        int recommended = RecommendForSource(source);
        if (recommended > 0 &&
            (wallpaper.RefreshIntervalMinutes <= 0 || recommended < wallpaper.RefreshIntervalMinutes))
            wallpaper.RefreshIntervalMinutes = recommended;
        return wallpaper.RefreshIntervalMinutes;
    }

    public static bool SynchronizeBoundSources(
        WallpaperState wallpaper,
        IList<DynamicDataSource> sources,
        int requestedMinutes)
    {
        if (requestedMinutes <= 0) return false;
        HashSet<string> boundIds = wallpaper.TextElements
            .Where(element => element.IsVisible && !string.IsNullOrWhiteSpace(element.DataSourceId))
            .Select(element => element.DataSourceId!)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        bool changed = false;
        foreach (DynamicDataSource source in sources.Where(source => boundIds.Contains(source.Id)))
        {
            int normalized = source.Type == DynamicDataSourceType.AiText && !source.AllowBackgroundCloudRequests
                ? 0
                : DynamicDataRefreshPolicy.Normalize(source, requestedMinutes);
            if (normalized <= 0) continue;

            int refresh = source.RefreshIntervalMinutes > 0
                ? Math.Min(source.RefreshIntervalMinutes, normalized)
                : normalized;
            int cacheTtl = source.CacheTtlMinutes > 0
                ? Math.Min(source.CacheTtlMinutes, normalized)
                : normalized;
            if (source.RefreshIntervalMinutes == refresh && source.CacheTtlMinutes == cacheTtl) continue;
            source.RefreshIntervalMinutes = refresh;
            source.CacheTtlMinutes = cacheTtl;
            changed = true;
        }
        return changed;
    }
}
