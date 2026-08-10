using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using NewDesk.Models;

namespace NewDesk.Services.Ai.Configuration;

public static class WallpaperDesignFingerprint
{
    public static string Compute(WallpaperState wallpaper)
    {
        var design = new
        {
            wallpaper.Name,
            wallpaper.BackgroundMode,
            wallpaper.BackgroundColor1,
            wallpaper.BackgroundColor2,
            wallpaper.BackgroundGradientAngle,
            wallpaper.DesignWidth,
            wallpaper.DesignHeight,
            wallpaper.RefreshIntervalMinutes,
            Elements = wallpaper.TextElements.Select(element => new
            {
                element.Id,
                element.Text,
                element.DynamicType,
                element.DataSourceId,
                element.X,
                element.Y,
                element.FontSize,
                element.FontFamily,
                element.Color,
                element.Alignment,
                element.Bold,
                element.Italic,
                element.Underline,
                element.ZIndex,
                element.IsLocked,
                element.IsVisible,
                element.ShadowEnabled,
                element.ShadowColor,
                element.ShadowOpacity,
                element.ShadowBlur,
                element.ShadowOffsetX,
                element.ShadowOffsetY,
                element.StrokeEnabled,
                element.StrokeColor,
                element.StrokeThickness,
                element.BackgroundEnabled,
                element.BackgroundColor,
                element.BackgroundOpacity,
                element.BackgroundPadding,
                element.BackgroundCornerRadius
            }).ToArray()
        };
        string json = JsonSerializer.Serialize(design);
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(json)));
    }
}
