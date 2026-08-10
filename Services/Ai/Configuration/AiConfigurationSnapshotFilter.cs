using System.Text.Json;
using NewDesk.Models.Ai.Configuration;

namespace NewDesk.Services.Ai.Configuration;

public static class AiConfigurationSnapshotFilter
{
    public static AiConfigurationSnapshot ForRequest(
        AiConfigurationSnapshot snapshot,
        bool includeWallpaper,
        bool includeDynamicData)
    {
        AiConfigurationSnapshot filtered = JsonSerializer.Deserialize<AiConfigurationSnapshot>(
            JsonSerializer.Serialize(snapshot)) ?? new AiConfigurationSnapshot();
        if (!includeWallpaper)
        {
            filtered.Wallpapers.Clear();
            filtered.WallpaperCount = 0;
            filtered.CurrentWallpaperName = null;
            filtered.Display = new SanitizedDisplaySnapshot();
        }
        if (!includeDynamicData) filtered.DynamicDataSources.Clear();
        return filtered;
    }
}
