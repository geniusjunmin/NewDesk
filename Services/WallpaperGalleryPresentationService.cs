using NewDesk.Models;

namespace NewDesk.Services;

public static class WallpaperGalleryPresentationService
{
    public static IReadOnlyList<WallpaperGalleryItem> CreateItems(
        IEnumerable<WallpaperState> wallpapers,
        string? currentWallpaperName)
    {
        List<WallpaperState> source = wallpapers.ToList();
        int currentIndex = string.IsNullOrWhiteSpace(currentWallpaperName)
            ? -1
            : source.FindIndex(wallpaper => string.Equals(
                wallpaper.Name,
                currentWallpaperName,
                StringComparison.Ordinal));

        return source.Select((wallpaper, index) => new WallpaperGalleryItem(
            wallpaper,
            WallpaperService.ResolveAssetPath(wallpaper.BackgroundImagePath, wallpaper.BackgroundAssetId),
            index == currentIndex)).ToList();
    }
}
