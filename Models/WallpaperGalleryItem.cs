namespace NewDesk.Models;

public sealed record WallpaperGalleryItem(
    WallpaperState Wallpaper,
    string PreviewImagePath,
    bool IsCurrent)
{
    public int TextElementCount => Wallpaper.TextElements.Count;
}
