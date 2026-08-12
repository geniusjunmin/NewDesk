using System.Windows;
using NewDesk.Models;

namespace NewDesk.Services;

public sealed class WallpaperElementPlacementService
{
    private const double Margin = 72;
    private const double Gap = 22;

    public void Place(
        WallpaperState wallpaper,
        TextElementState element,
        WallpaperImageAnalysisResult? analysis = null)
    {
        ArgumentNullException.ThrowIfNull(wallpaper);
        ArgumentNullException.ThrowIfNull(element);

        double width = wallpaper.DesignWidth > 0 ? wallpaper.DesignWidth : 1920;
        double height = wallpaper.DesignHeight > 0 ? wallpaper.DesignHeight : 1080;
        List<TextElementState> group = wallpaper.TextElements
            .Where(existing => existing.IsVisible && SameVisualGroup(existing, element))
            .OrderBy(existing => existing.Y)
            .ToList();

        if (group.Count > 0)
        {
            TextElementState last = group[^1];
            element.X = last.X;
            element.Y = Math.Min(height - Margin - EstimateHeight(element),
                last.Y + EstimateHeight(last) + Gap);
            return;
        }

        string preferred = PreferredZone(element);
        List<string> zones = [];
        WallpaperSafeTextZone? analyzed = analysis?.SafeTextZones.FirstOrDefault();
        if (analyzed != null) zones.Add(analyzed.Name);
        zones.Add(preferred);
        zones.AddRange(["TopRight", "BottomRight", "TopLeft", "BottomLeft", "CenterRight", "CenterLeft", "Center"]);

        foreach (string zone in zones.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            Point candidate = ZonePosition(zone, width, height, element);
            if (!Overlaps(wallpaper.TextElements, element, candidate.X, candidate.Y))
            {
                element.X = candidate.X;
                element.Y = candidate.Y;
                return;
            }
        }

        // Deterministic final fallback: scan a coarse safe grid instead of piling
        // every newly added element at the same hard-coded coordinate.
        for (double y = Margin; y < height - Margin; y += 72)
        for (double x = Margin; x < width - Margin; x += 120)
        {
            if (Overlaps(wallpaper.TextElements, element, x, y)) continue;
            element.X = x;
            element.Y = y;
            return;
        }

        element.X = Margin;
        element.Y = Margin;
    }

    private static bool SameVisualGroup(TextElementState left, TextElementState right)
    {
        bool leftDate = left.DynamicType is "GregorianDate" or "LunarDate" or "DayOfWeek";
        bool rightDate = right.DynamicType is "GregorianDate" or "LunarDate" or "DayOfWeek";
        if (leftDate || rightDate) return leftDate && rightDate;
        bool leftDynamic = left.DynamicType == "DataSource" || !string.IsNullOrWhiteSpace(left.DataSourceId);
        bool rightDynamic = right.DynamicType == "DataSource" || !string.IsNullOrWhiteSpace(right.DataSourceId);
        return leftDynamic && rightDynamic;
    }

    private static string PreferredZone(TextElementState element) => element.DynamicType switch
    {
        "GregorianDate" or "LunarDate" or "DayOfWeek" => "TopRight",
        "DataSource" => "BottomRight",
        _ when !string.IsNullOrWhiteSpace(element.DataSourceId) => "BottomRight",
        _ => "BottomLeft"
    };

    private static Point ZonePosition(
        string zone,
        double width,
        double height,
        TextElementState element)
    {
        double elementWidth = EstimateWidth(element);
        double elementHeight = EstimateHeight(element);
        double left = Margin;
        double centerX = Math.Max(Margin, (width - elementWidth) / 2);
        double right = Math.Max(Margin, width - Margin - elementWidth);
        double top = Margin;
        double centerY = Math.Max(Margin, (height - elementHeight) / 2);
        double bottom = Math.Max(Margin, height - Margin - elementHeight);
        return zone switch
        {
            "TopLeft" => new Point(left, top),
            "TopRight" => new Point(right, top),
            "CenterLeft" => new Point(left, centerY),
            "CenterRight" => new Point(right, centerY),
            "BottomLeft" => new Point(left, bottom),
            "BottomRight" => new Point(right, bottom),
            _ => new Point(centerX, centerY)
        };
    }

    private static bool Overlaps(
        IEnumerable<TextElementState> elements,
        TextElementState candidate,
        double x,
        double y)
    {
        var candidateRect = new Rect(x, y, EstimateWidth(candidate), EstimateHeight(candidate));
        return elements.Where(element => element.IsVisible).Any(element =>
        {
            var existing = new Rect(element.X, element.Y, EstimateWidth(element), EstimateHeight(element));
            existing.Inflate(Gap / 2, Gap / 2);
            return existing.IntersectsWith(candidateRect);
        });
    }

    private static double EstimateWidth(TextElementState element) =>
        element.LayoutWidth > 0
            ? element.LayoutWidth
            : Math.Clamp(Math.Max(4, element.Text?.Length ?? 4) * element.FontSize * 0.62, 120, 680);

    private static double EstimateHeight(TextElementState element) => Math.Max(36, element.FontSize * 1.35);
}
