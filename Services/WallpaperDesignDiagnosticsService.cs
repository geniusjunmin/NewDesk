using System.IO;
using System.Windows.Media;
using NewDesk.Models;
using NewDesk.Models.DynamicData;

namespace NewDesk.Services;

public sealed class WallpaperDesignDiagnosticsService
{
    private const double EdgeMargin = 24;

    public WallpaperDiagnosticReport Analyze(
        WallpaperState wallpaper,
        IReadOnlyCollection<DynamicDataSource>? sources = null,
        string? resolvedBackgroundPath = null,
        IReadOnlySet<string>? installedFonts = null)
    {
        ArgumentNullException.ThrowIfNull(wallpaper);
        sources ??= [];
        installedFonts ??= Fonts.SystemFontFamilies.Select(font => font.Source)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        var issues = new List<WallpaperDiagnosticIssue>();
        double width = Math.Max(1, wallpaper.DesignWidth);
        double height = Math.Max(1, wallpaper.DesignHeight);

        bool expectsImage = wallpaper.BackgroundMode == WallpaperBackgroundMode.Image ||
                            !string.IsNullOrWhiteSpace(wallpaper.BackgroundAssetId) ||
                            !string.IsNullOrWhiteSpace(wallpaper.BackgroundImagePath);
        if (expectsImage && (string.IsNullOrWhiteSpace(resolvedBackgroundPath) || !File.Exists(resolvedBackgroundPath)))
            issues.Add(Issue(WallpaperDiagnosticKind.MissingBackground, WallpaperDiagnosticSeverity.Error,
                "背景图片找不到了，请重新选择。", "The resolved background image path does not exist.", canReconfigure: true));

        WallpaperRenderContext renderContext = WallpaperTextRenderer.CreateCachedRenderContext(sources.ToList());
        List<ElementBox> boxes = wallpaper.TextElements.Where(element => element.IsVisible)
            .Select(element => new ElementBox(
                element,
                EstimateWidth(element, DiagnosticText(element, renderContext)),
                EstimateHeight(element)))
            .ToList();
        foreach (ElementBox box in boxes)
        {
            TextElementState element = box.Element;
            string name = ElementName(element);
            if (box.X < 0 || box.Y < 0 || box.Right > width || box.Bottom > height)
                issues.Add(Issue(WallpaperDiagnosticKind.OutOfBounds, WallpaperDiagnosticSeverity.Error,
                    $"“{name}”有一部分超出了屏幕。", $"Bounds {box.X:0},{box.Y:0},{box.Width:0},{box.Height:0} exceed {width:0}x{height:0}.", element.Id, canAutoFix: !element.IsLocked));
            else if (box.X < EdgeMargin || box.Y < EdgeMargin || width - box.Right < EdgeMargin || height - box.Bottom < EdgeMargin)
                issues.Add(Issue(WallpaperDiagnosticKind.NearEdge, WallpaperDiagnosticSeverity.Warning,
                    $"“{name}”离屏幕边缘有点近。", $"Safe edge margin is {EdgeMargin:0} logical pixels.", element.Id, canAutoFix: !element.IsLocked));

            if (!installedFonts.Contains(element.FontFamily))
                issues.Add(Issue(WallpaperDiagnosticKind.MissingFont, WallpaperDiagnosticSeverity.Warning,
                    $"“{name}”使用的字体在此电脑上不存在。", $"Missing font family: {element.FontFamily}.", element.Id, canAutoFix: true));

            if (wallpaper.BackgroundMode is WallpaperBackgroundMode.Solid or WallpaperBackgroundMode.LinearGradient &&
                ContrastRatio(element.Color, wallpaper.BackgroundColor1) < 3)
                issues.Add(Issue(WallpaperDiagnosticKind.LowContrast, WallpaperDiagnosticSeverity.Warning,
                    $"“{name}”文字有点难看清。", "Estimated text/background contrast is below 3:1.", element.Id, canAutoFix: true));

            if (element.DynamicType == "DataSource" || !string.IsNullOrWhiteSpace(element.DataSourceId))
            {
                DynamicDataSource? source = sources.FirstOrDefault(item => item.Id == element.DataSourceId);
                if (source == null || source.Health is DynamicDataSourceHealth.Broken or DynamicDataSourceHealth.NeedsLogin)
                    issues.Add(Issue(WallpaperDiagnosticKind.BrokenDataSource, WallpaperDiagnosticSeverity.Error,
                        source == null ? $"“{name}”引用的动态信息不存在。" : $"“{source.Name}”目前无法获取数据。",
                        source?.LastError ?? "The referenced dynamic data source was not found.", element.Id, canReconfigure: true));
            }
        }

        for (int first = 0; first < boxes.Count; first++)
        for (int second = first + 1; second < boxes.Count; second++)
        {
            double overlap = boxes[first].OverlapRatio(boxes[second]);
            if (overlap < 0.35) continue;
            issues.Add(Issue(WallpaperDiagnosticKind.Overlap, WallpaperDiagnosticSeverity.Warning,
                $"“{ElementName(boxes[first].Element)}”和“{ElementName(boxes[second].Element)}”重叠较多。",
                $"Estimated overlap ratio: {overlap:0.00}.", boxes[second].Element.Id, canAutoFix: !boxes[second].Element.IsLocked));
        }

        return new WallpaperDiagnosticReport { Issues = issues };
    }

    private static WallpaperDiagnosticIssue Issue(
        WallpaperDiagnosticKind kind,
        WallpaperDiagnosticSeverity severity,
        string message,
        string details,
        Guid? elementId = null,
        bool canAutoFix = false,
        bool canReconfigure = false) => new()
    {
        Kind = kind, Severity = severity, Message = message, Details = details,
        ElementId = elementId, CanAutoFix = canAutoFix, CanReconfigure = canReconfigure
    };

    private static string ElementName(TextElementState element) => element.DynamicType switch
    {
        "GregorianDate" => "日期", "LunarDate" => "农历", "DayOfWeek" => "星期",
        "DataSource" => "动态信息", _ => string.IsNullOrWhiteSpace(element.Text) ? "文字" : element.Text
    };

    internal static double EstimateWidth(TextElementState element) => EstimateWidth(element, element.Text);

    internal static double EstimateWidth(TextElementState element, string? text) =>
        element.LayoutWidth > 0
            ? element.LayoutWidth
            : Math.Clamp(Math.Max(4, text?.Length ?? 4) * element.FontSize * 0.62 +
                         (element.BackgroundEnabled ? element.BackgroundPadding * 2 : 0), 60, 900);

    internal static double EstimateHeight(TextElementState element) =>
        Math.Max(24, element.FontSize * 1.35 + (element.BackgroundEnabled ? element.BackgroundPadding * 2 : 0));

    private static string DiagnosticText(TextElementState element, WallpaperRenderContext renderContext)
    {
        string resolved = WallpaperTextRenderer.ResolveElementText(element, renderContext);
        bool dynamic = element.DynamicType is "Api" or "DataSource" || !string.IsNullOrWhiteSpace(element.DataSourceId);
        if (dynamic && string.Equals(resolved, element.Text, StringComparison.Ordinal))
            return WallpaperTextRenderer.ApplyDynamicValueTemplate(element.Text, "8888888888888888");
        return resolved;
    }

    private static double ContrastRatio(string foreground, string background)
    {
        double first = Luminance(ParseColor(foreground, Colors.White));
        double second = Luminance(ParseColor(background, Color.FromRgb(15, 23, 42)));
        return (Math.Max(first, second) + 0.05) / (Math.Min(first, second) + 0.05);
    }

    private static Color ParseColor(string value, Color fallback)
    {
        try { return (Color)ColorConverter.ConvertFromString(value); }
        catch { return fallback; }
    }

    private static double Luminance(Color color) =>
        0.2126 * Linear(color.R / 255d) + 0.7152 * Linear(color.G / 255d) + 0.0722 * Linear(color.B / 255d);

    private static double Linear(double channel) => channel <= 0.04045
        ? channel / 12.92
        : Math.Pow((channel + 0.055) / 1.055, 2.4);

    private sealed record ElementBox(TextElementState Element, double Width, double Height)
    {
        public double X => Element.X;
        public double Y => Element.Y;
        public double Right => X + Width;
        public double Bottom => Y + Height;

        public double OverlapRatio(ElementBox other)
        {
            double overlapWidth = Math.Max(0, Math.Min(Right, other.Right) - Math.Max(X, other.X));
            double overlapHeight = Math.Max(0, Math.Min(Bottom, other.Bottom) - Math.Max(Y, other.Y));
            double overlapArea = overlapWidth * overlapHeight;
            double smallerArea = Math.Min(Width * Height, other.Width * other.Height);
            return smallerArea <= 0 ? 0 : overlapArea / smallerArea;
        }
    }
}
