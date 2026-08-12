using System.Windows;
using System.Windows.Media;
using NewDesk.Models;

namespace NewDesk.Services;

/// <summary>
/// Deterministic, offline wallpaper typography. It deliberately uses the same
/// image grid and text measurement rules as preview validation so the arranged
/// result remains stable when it is rendered to the desktop bitmap.
/// </summary>
public sealed class WallpaperAutoLayoutService
{
    private const double ReferenceWidth = 1920;
    private const double ReferenceHeight = 1080;

    private static readonly LayoutZone[] Zones =
    [
        new("TopLeft", 0.045, 0.065, 0.40, 0.38),
        new("TopRight", 0.555, 0.065, 0.40, 0.38),
        new("CenterLeft", 0.045, 0.29, 0.40, 0.43),
        new("Center", 0.25, 0.20, 0.50, 0.60),
        new("CenterRight", 0.555, 0.29, 0.40, 0.43),
        new("BottomLeft", 0.045, 0.555, 0.40, 0.38),
        new("BottomRight", 0.555, 0.555, 0.40, 0.38)
    ];

    public WallpaperAutoLayoutResult Apply(
        WallpaperState wallpaper,
        WallpaperAutoLayoutStyle style,
        WallpaperImageAnalysisResult? analysis = null,
        WallpaperRenderContext? renderContext = null)
    {
        ArgumentNullException.ThrowIfNull(wallpaper);
        double width = Math.Max(320, wallpaper.DesignWidth);
        double height = Math.Max(180, wallpaper.DesignHeight);
        List<TextElementState> visible = wallpaper.TextElements.Where(element => element.IsVisible).ToList();
        List<TextElementState> movable = visible.Where(element => !element.IsLocked).ToList();
        if (movable.Count == 0)
            return new WallpaperAutoLayoutResult(0, visible.Count, string.Empty, analysis != null);

        double scale = Math.Clamp(Math.Min(width / ReferenceWidth, height / ReferenceHeight), 0.55, 2.2);
        List<TextElementState> ordered = OrderElements(movable);
        TextElementState primary = ordered.FirstOrDefault(element => element.DynamicType == "GregorianDate") ?? ordered[0];
        foreach (TextElementState element in ordered)
            ApplyTypography(element, element == primary, style, scale);

        Size Measure(TextElementState element) => ElementSize(element, renderContext);

        List<Rect> lockedRects = visible.Where(element => element.IsLocked)
            .Select(element => ElementRect(element, Measure)).ToList();
        List<List<TextElementState>> groups = BuildGroups(ordered, style, height, scale, Measure);
        List<LayoutZone> ranked = RankZones(wallpaper, analysis, lockedRects, style);
        var usedZones = new List<LayoutZone>();

        for (int groupIndex = 0; groupIndex < groups.Count; groupIndex++)
        {
            LayoutZone zone = SelectZone(ranked, usedZones, groupIndex);
            usedZones.Add(zone);
            LayoutGroup(groups[groupIndex], zone.ToRect(width, height), zone.Name, style, scale, width, height, Measure);
        }

        for (int index = 0; index < ordered.Count; index++)
        {
            TextElementState element = ordered[index];
            element.ZIndex = 10 + index;
            ApplyLocalContrast(element, wallpaper, analysis, style, element == primary, index, Measure);
        }

        return new WallpaperAutoLayoutResult(
            ordered.Count,
            visible.Count - ordered.Count,
            usedZones.FirstOrDefault()?.Name ?? string.Empty,
            analysis != null);
    }

    private static List<TextElementState> OrderElements(IEnumerable<TextElementState> elements) => elements
        .OrderBy(RoleOrder)
        .ThenBy(element => element.Y)
        .ThenBy(element => element.X)
        .ToList();

    private static int RoleOrder(TextElementState element) => element.DynamicType switch
    {
        "GregorianDate" => 0,
        "LunarDate" => 1,
        "DayOfWeek" => 2,
        "DataSource" or "Api" => 4,
        _ when !string.IsNullOrWhiteSpace(element.DataSourceId) => 4,
        _ => 3
    };

    private static void ApplyTypography(
        TextElementState element,
        bool isPrimary,
        WallpaperAutoLayoutStyle style,
        double scale)
    {
        bool isDateDetail = element.DynamicType is "LunarDate" or "DayOfWeek";
        bool isDynamic = element.DynamicType is "DataSource" or "Api" ||
                         !string.IsNullOrWhiteSpace(element.DataSourceId);
        double baseSize = style switch
        {
            WallpaperAutoLayoutStyle.Minimal => isPrimary ? 68 : isDateDetail ? 34 : isDynamic ? 28 : 31,
            WallpaperAutoLayoutStyle.Dashboard => isPrimary ? 60 : isDateDetail ? 31 : isDynamic ? 27 : 29,
            WallpaperAutoLayoutStyle.Cinematic => isPrimary ? 78 : isDateDetail ? 39 : isDynamic ? 30 : 35,
            WallpaperAutoLayoutStyle.Editorial => isPrimary ? 72 : isDateDetail ? 29 : isDynamic ? 27 : 36,
            WallpaperAutoLayoutStyle.Balanced => isPrimary ? 64 : isDateDetail ? 32 : isDynamic ? 28 : 32,
            WallpaperAutoLayoutStyle.Compact => isPrimary ? 54 : isDateDetail ? 27 : isDynamic ? 23 : 25,
            WallpaperAutoLayoutStyle.Neon => isPrimary ? 76 : isDateDetail ? 36 : isDynamic ? 29 : 33,
            WallpaperAutoLayoutStyle.Glass => isPrimary ? 62 : isDateDetail ? 30 : isDynamic ? 26 : 29,
            _ => 30
        };

        element.FontSize = Math.Round(baseSize * scale, 1);
        element.LayoutWidth = 0;
        element.FontFamily = InstalledFontService.ResolveFont(element.FontFamily);
        element.Bold = isPrimary ||
                       ((style is WallpaperAutoLayoutStyle.Dashboard or WallpaperAutoLayoutStyle.Compact or WallpaperAutoLayoutStyle.Neon) && isDynamic);
        element.Italic = false;
        element.Underline = false;
        bool card = style is WallpaperAutoLayoutStyle.Dashboard or WallpaperAutoLayoutStyle.Glass;
        bool outlined = style is WallpaperAutoLayoutStyle.Cinematic or WallpaperAutoLayoutStyle.Neon;
        element.BackgroundEnabled = card;
        element.BackgroundPadding = Math.Round((style == WallpaperAutoLayoutStyle.Glass ? 14 : card ? 12 : 8) * scale, 1);
        element.BackgroundCornerRadius = Math.Round((style == WallpaperAutoLayoutStyle.Glass ? 18 : card ? 12 : 6) * scale, 1);
        element.BackgroundOpacity = style == WallpaperAutoLayoutStyle.Glass ? 0.52 : card ? 0.72 : 0;
        element.StrokeEnabled = outlined;
        element.StrokeThickness = outlined ? Math.Max(1, (style == WallpaperAutoLayoutStyle.Neon ? 1.6 : 1.3) * scale) : 0;
        element.ShadowEnabled = style != WallpaperAutoLayoutStyle.Dashboard;
        element.ShadowOpacity = style switch
        {
            WallpaperAutoLayoutStyle.Neon => 0.88,
            WallpaperAutoLayoutStyle.Cinematic => 0.78,
            WallpaperAutoLayoutStyle.Glass => 0.38,
            WallpaperAutoLayoutStyle.Compact => 0.34,
            _ => 0.48
        };
        element.ShadowBlur = Math.Round((style switch
        {
            WallpaperAutoLayoutStyle.Neon => 18,
            WallpaperAutoLayoutStyle.Cinematic => 13,
            WallpaperAutoLayoutStyle.Glass => 12,
            WallpaperAutoLayoutStyle.Compact => 5,
            _ => 8
        }) * scale, 1);
        element.ShadowOffsetX = Math.Round((style is WallpaperAutoLayoutStyle.Cinematic or WallpaperAutoLayoutStyle.Neon ? 3 : 2) * scale, 1);
        element.ShadowOffsetY = element.ShadowOffsetX;
    }

    private static List<List<TextElementState>> BuildGroups(
        List<TextElementState> ordered,
        WallpaperAutoLayoutStyle style,
        double height,
        double scale,
        Func<TextElementState, Size> measure)
    {
        bool semanticColumns = style is WallpaperAutoLayoutStyle.Dashboard or
            WallpaperAutoLayoutStyle.Balanced or WallpaperAutoLayoutStyle.Glass;
        if (semanticColumns && ordered.Count > 1)
        {
            List<TextElementState> date = ordered.Where(element => RoleOrder(element) <= 2).ToList();
            List<TextElementState> information = ordered.Except(date).ToList();
            if (date.Count > 0 && information.Count > 0) return [date, information];
            if (ordered.Count >= 4)
            {
                int middle = (int)Math.Ceiling(ordered.Count / 2d);
                return [ordered.Take(middle).ToList(), ordered.Skip(middle).ToList()];
            }
        }

        double estimatedHeight = ordered.Sum(element => measure(element).Height) +
                                 Math.Max(0, ordered.Count - 1) * 16 * scale;
        int splitCount = style == WallpaperAutoLayoutStyle.Compact ? 11 : 9;
        double heightLimit = style == WallpaperAutoLayoutStyle.Compact ? 0.82 : 0.72;
        if (ordered.Count >= splitCount || estimatedHeight > height * heightLimit)
        {
            int split = (int)Math.Ceiling(ordered.Count / 2d);
            return [ordered.Take(split).ToList(), ordered.Skip(split).ToList()];
        }
        return [ordered];
    }

    private static List<LayoutZone> RankZones(
        WallpaperState wallpaper,
        WallpaperImageAnalysisResult? analysis,
        IReadOnlyList<Rect> lockedRects,
        WallpaperAutoLayoutStyle style)
    {
        double width = Math.Max(1, wallpaper.DesignWidth);
        double height = Math.Max(1, wallpaper.DesignHeight);
        Dictionary<string, WallpaperSafeTextZone> analyzed = analysis?.SafeTextZones
            .ToDictionary(zone => zone.Name, StringComparer.OrdinalIgnoreCase) ??
            new Dictionary<string, WallpaperSafeTextZone>(StringComparer.OrdinalIgnoreCase);

        return Zones.Select(zone =>
        {
            Rect rect = zone.ToRect(width, height);
            double safety = analyzed.TryGetValue(zone.Name, out WallpaperSafeTextZone? safe)
                ? safe.SafetyScore
                : analysis == null ? 0.52 : 0.18;
            bool touchesLockedElement = lockedRects.Any(locked => rect.IntersectsWith(locked));
            double lockedPenalty = (touchesLockedElement ? 1.2 : 0) +
                                   lockedRects.Sum(locked => IntersectionRatio(rect, locked)) * 1.7;
            double preference = StylePreference(style, zone.Name);
            return zone with { Score = safety + preference - lockedPenalty };
        }).OrderByDescending(zone => zone.Score).ToList();
    }

    private static double StylePreference(WallpaperAutoLayoutStyle style, string zone) => style switch
    {
        WallpaperAutoLayoutStyle.Minimal when zone is "TopLeft" or "TopRight" => 0.12,
        WallpaperAutoLayoutStyle.Dashboard when zone != "Center" => 0.10,
        WallpaperAutoLayoutStyle.Cinematic when zone is "CenterLeft" or "CenterRight" => 0.12,
        WallpaperAutoLayoutStyle.Editorial when zone.Contains("Left", StringComparison.Ordinal) => 0.12,
        WallpaperAutoLayoutStyle.Balanced when zone != "Center" => 0.10,
        WallpaperAutoLayoutStyle.Compact when zone is "TopLeft" or "TopRight" => 0.14,
        WallpaperAutoLayoutStyle.Neon when zone is "CenterLeft" or "CenterRight" or "Center" => 0.14,
        WallpaperAutoLayoutStyle.Glass when zone is "BottomLeft" or "BottomRight" or "CenterRight" => 0.12,
        _ => 0
    };

    private static LayoutZone SelectZone(
        IReadOnlyList<LayoutZone> ranked,
        IReadOnlyList<LayoutZone> used,
        int groupIndex)
    {
        if (groupIndex == 0 || used.Count == 0) return ranked[0];
        List<LayoutZone> nonOverlapping = ranked.Where(candidate =>
            !used.Contains(candidate) && used.All(existing =>
                IntersectionRatio(existing.NormalizedRect, candidate.NormalizedRect) < 0.2)).ToList();
        if (nonOverlapping.Count == 0) return ranked.First(candidate => !used.Contains(candidate));
        return nonOverlapping.OrderByDescending(candidate => candidate.Score -
            (used.Any(existing => SameSide(existing.Name, candidate.Name)) ? 0.08 : 0)).First();
    }

    private static bool SameSide(string first, string second) =>
        (first.Contains("Left", StringComparison.Ordinal) && second.Contains("Left", StringComparison.Ordinal)) ||
        (first.Contains("Right", StringComparison.Ordinal) && second.Contains("Right", StringComparison.Ordinal));

    private static void LayoutGroup(
        List<TextElementState> elements,
        Rect region,
        string zoneName,
        WallpaperAutoLayoutStyle style,
        double scale,
        double canvasWidth,
        double canvasHeight,
        Func<TextElementState, Size> measure)
    {
        double gap = (style switch
        {
            WallpaperAutoLayoutStyle.Cinematic => 18,
            WallpaperAutoLayoutStyle.Neon => 16,
            WallpaperAutoLayoutStyle.Editorial => 15,
            WallpaperAutoLayoutStyle.Balanced => 14,
            WallpaperAutoLayoutStyle.Minimal => 13,
            WallpaperAutoLayoutStyle.Glass => 12,
            WallpaperAutoLayoutStyle.Dashboard => 10,
            WallpaperAutoLayoutStyle.Compact => 8,
            _ => 13
        }) * scale;
        List<Size> sizes = elements.Select(measure).ToList();
        double requiredWidth = sizes.Max(size => size.Width);
        double textHeight = sizes.Sum(size => size.Height);
        double totalGap = gap * Math.Max(0, sizes.Count - 1);
        double requiredHeight = textHeight + totalGap;
        double availableTextHeight = Math.Max(1, region.Height - totalGap);
        double factor = Math.Min(1, Math.Min(
            region.Width / Math.Max(1, requiredWidth),
            availableTextHeight / Math.Max(1, textHeight)));
        if (factor < 0.995)
        {
            foreach (TextElementState element in elements)
                element.FontSize = Math.Max(16 * scale, Math.Round(element.FontSize * factor, 1));
            sizes = elements.Select(measure).ToList();
            requiredHeight = sizes.Sum(size => size.Height) + gap * Math.Max(0, sizes.Count - 1);
        }

        bool right = zoneName.Contains("Right", StringComparison.Ordinal);
        bool center = zoneName == "Center" || style is WallpaperAutoLayoutStyle.Cinematic or WallpaperAutoLayoutStyle.Neon;
        if (style == WallpaperAutoLayoutStyle.Editorial)
        {
            right = false;
            center = false;
        }
        double y = zoneName.StartsWith("Bottom", StringComparison.Ordinal)
            ? region.Bottom - requiredHeight
            : zoneName.StartsWith("Center", StringComparison.Ordinal)
                ? region.Top + Math.Max(0, (region.Height - requiredHeight) / 2)
                : region.Top;

        double columnWidth = Math.Round(region.Width, 1);
        double columnX = Math.Round(Math.Clamp(region.Left, 0, Math.Max(0, canvasWidth - columnWidth)), 1);
        for (int index = 0; index < elements.Count; index++)
        {
            TextElementState element = elements[index];
            Size size = sizes[index];
            element.Alignment = center ? "Center" : right ? "Right" : "Left";
            element.LayoutWidth = columnWidth;
            element.X = columnX;
            element.Y = Math.Round(Math.Clamp(y, 0, Math.Max(0, canvasHeight - size.Height)), 1);
            y += size.Height + gap;
        }
    }

    private static void ApplyLocalContrast(
        TextElementState element,
        WallpaperState wallpaper,
        WallpaperImageAnalysisResult? analysis,
        WallpaperAutoLayoutStyle style,
        bool isPrimary,
        int orderIndex,
        Func<TextElementState, Size> measure)
    {
        Rect rect = ElementRect(element, measure);
        double luminance = LocalLuminance(wallpaper, analysis, rect);
        bool bright = luminance >= 0.43;
        string highContrast = bright ? "#111827" : "#FFFFFF";

        if (style is WallpaperAutoLayoutStyle.Dashboard or WallpaperAutoLayoutStyle.Glass)
        {
            element.BackgroundColor = bright ? "#111827" : "#F9FAFB";
            element.Color = bright ? "#FFFFFF" : "#111827";
            element.BackgroundOpacity = style == WallpaperAutoLayoutStyle.Glass ? 0.52 : 0.72;
            element.ShadowEnabled = style == WallpaperAutoLayoutStyle.Glass;
            element.StrokeEnabled = false;
            return;
        }

        string? accent = style switch
        {
            WallpaperAutoLayoutStyle.Cinematic when isPrimary => bright ? "#1D4ED8" : "#67E8F9",
            WallpaperAutoLayoutStyle.Editorial when isPrimary => bright ? "#7C2D12" : "#FDE68A",
            WallpaperAutoLayoutStyle.Balanced when isPrimary => bright ? "#1D4ED8" : "#93C5FD",
            WallpaperAutoLayoutStyle.Neon when bright && (isPrimary || orderIndex % 2 == 0) => "#6D28D9",
            WallpaperAutoLayoutStyle.Neon when bright => "#0F766E",
            WallpaperAutoLayoutStyle.Neon when isPrimary || orderIndex % 2 == 0 => "#22D3EE",
            WallpaperAutoLayoutStyle.Neon => "#F472B6",
            _ => null
        };
        element.Color = accent != null && WallpaperLayoutValidator.ContrastRatio(accent, luminance) >= 4.5
            ? accent
            : highContrast;
        element.ShadowColor = bright ? "#FFFFFF" : "#000000";
        element.StrokeColor = bright ? "#FFFFFF" : "#000000";

        WallpaperImageGridCell? cell = analysis == null
            ? null
            : WallpaperLayoutValidator.FindCell(rect, wallpaper, analysis);
        if (cell != null && (cell.EdgeDensity >= 0.28 || cell.LuminanceVariance >= 0.045))
        {
            element.StrokeEnabled = true;
            element.StrokeThickness = Math.Max(element.StrokeThickness, Math.Max(1, element.FontSize * 0.035));
        }
    }

    private static double LocalLuminance(
        WallpaperState wallpaper,
        WallpaperImageAnalysisResult? analysis,
        Rect rect)
    {
        if (analysis != null)
        {
            WallpaperImageGridCell? cell = WallpaperLayoutValidator.FindCell(rect, wallpaper, analysis);
            if (cell != null) return cell.AverageLuminance;
            return analysis.GlobalLuminance;
        }

        double first = Luminance(ParseColor(wallpaper.BackgroundColor1, Color.FromRgb(15, 23, 42)));
        if (wallpaper.BackgroundMode != WallpaperBackgroundMode.LinearGradient) return first;
        double second = Luminance(ParseColor(wallpaper.BackgroundColor2, Color.FromRgb(30, 41, 59)));
        double centerX = rect.X + rect.Width / 2;
        double centerY = rect.Y + rect.Height / 2;
        double t = Math.Clamp(((centerX / Math.Max(1, wallpaper.DesignWidth)) +
                               (centerY / Math.Max(1, wallpaper.DesignHeight))) / 2, 0, 1);
        return first + (second - first) * t;
    }

    private static Size ElementSize(TextElementState element, WallpaperRenderContext? renderContext)
    {
        string text = WallpaperTextRenderer.ResolveElementText(element, renderContext);
        bool dynamic = element.DynamicType is "Api" or "DataSource" || !string.IsNullOrWhiteSpace(element.DataSourceId);
        if (dynamic && string.Equals(text, element.Text, StringComparison.Ordinal))
            text = WallpaperTextRenderer.ApplyDynamicValueTemplate(element.Text, "888,888,888.88");
        return WallpaperLayoutValidator.MeasureElement(element, text);
    }

    private static Rect ElementRect(TextElementState element, Func<TextElementState, Size> measure)
    {
        Size size = measure(element);
        return new Rect(element.X, element.Y, size.Width, size.Height);
    }

    private static double IntersectionRatio(Rect first, Rect second)
    {
        Rect intersection = Rect.Intersect(first, second);
        if (intersection.IsEmpty) return 0;
        double denominator = Math.Max(1, Math.Min(first.Width * first.Height, second.Width * second.Height));
        return intersection.Width * intersection.Height / denominator;
    }

    private static Color ParseColor(string? value, Color fallback)
    {
        try { return (Color)ColorConverter.ConvertFromString(value ?? string.Empty); }
        catch { return fallback; }
    }

    private static double Luminance(Color color) =>
        0.2126 * Linear(color.R / 255d) + 0.7152 * Linear(color.G / 255d) + 0.0722 * Linear(color.B / 255d);

    private static double Linear(double channel) => channel <= 0.04045
        ? channel / 12.92
        : Math.Pow((channel + 0.055) / 1.055, 2.4);

    private sealed record LayoutZone(
        string Name,
        double X,
        double Y,
        double Width,
        double Height,
        double Score = 0)
    {
        public Rect NormalizedRect => new(X, Y, Width, Height);
        public Rect ToRect(double canvasWidth, double canvasHeight) =>
            new(X * canvasWidth, Y * canvasHeight, Width * canvasWidth, Height * canvasHeight);
    }
}
