using NewDesk.Models;

namespace NewDesk.Services;

public static class WallpaperEditorElementFactory
{
    public static TextElementState? CreateDataSourceElement(DynamicDataSource? selectedSource)
        => CreateDataSourceElement(selectedSource, null);

    public static TextElementState? CreateDataSourceElement(
        DynamicDataSource? selectedSource,
        WallpaperState? wallpaper)
    {
        if (selectedSource == null) return null;
        double width = wallpaper?.DesignWidth > 0 ? wallpaper.DesignWidth : 1920;
        double height = wallpaper?.DesignHeight > 0 ? wallpaper.DesignHeight : 1080;
        return new TextElementState
        {
            Text = $"{{{selectedSource.Name}}}",
            DynamicType = "DataSource",
            DataSourceId = selectedSource.Id,
            X = Math.Max(40, width - Math.Min(640, width * 0.36)),
            Y = Math.Max(40, height - 160),
            FontSize = Math.Clamp(height * 0.044, 28, 52),
            Color = "#FFFFFF",
            ShadowEnabled = true,
            ShadowOpacity = 0.65,
            ShadowBlur = 5,
            ZIndex = wallpaper?.TextElements.Count > 0
                ? wallpaper.TextElements.Max(element => element.ZIndex) + 1
                : 0
        };
    }

    public static bool TrySetPosition(TextElementState element, double x, double y)
    {
        if (element.IsLocked) return false;
        element.X = System.Math.Max(0, x);
        element.Y = System.Math.Max(0, y);
        return true;
    }
}
