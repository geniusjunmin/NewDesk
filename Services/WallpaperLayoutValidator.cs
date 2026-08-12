using System.Globalization;
using System.Threading;
using System.Windows;
using System.Windows.Media;
using NewDesk.Models;

namespace NewDesk.Services;

public sealed class WallpaperLayoutValidationResult
{
    public List<string> Errors { get; } = new();
    public List<string> Warnings { get; } = new();
    public bool IsValid => Errors.Count == 0;
}

public static class WallpaperLayoutValidator
{
    public static WallpaperLayoutValidationResult Validate(
        WallpaperState state,
        IReadOnlyList<Rect>? measuredRects = null,
        WallpaperImageAnalysisResult? imageAnalysis = null,
        IReadOnlyCollection<string>? dataSourceIds = null)
    {
        var result = new WallpaperLayoutValidationResult();
        IReadOnlyList<Rect> rects = measuredRects ?? state.TextElements.Select(element =>
        {
            Size size = MeasureElement(element);
            return new Rect(element.X, element.Y, size.Width, size.Height);
        }).ToList();
        var bounds = new Rect(0, 0, state.DesignWidth, state.DesignHeight);
        for (int index = 0; index < rects.Count; index++)
        {
            if (!bounds.Contains(rects[index])) result.Errors.Add($"元素 {index + 1} 超出画布范围。");
            if (index < state.TextElements.Count)
            {
                TextElementState element = state.TextElements[index];
                if (!string.IsNullOrEmpty(element.DataSourceId) &&
                    (dataSourceIds == null || !dataSourceIds.Contains(element.DataSourceId)))
                    result.Errors.Add($"元素 {index + 1} 引用了不存在的数据源。");
                if (imageAnalysis != null)
                    ValidateImageZone(index, element, rects[index], state, imageAnalysis, result);
            }
            for (int other = index + 1; other < rects.Count; other++)
            {
                if (GetOverlapRatio(rects[index], rects[other]) > 0.2)
                    result.Errors.Add($"元素 {index + 1} 与元素 {other + 1} 明显重叠。");
            }
        }
        return result;
    }

    internal static Size MeasureElement(TextElementState element, string? representativeValue = null)
    {
        string text = element.DynamicType switch
        {
            "GregorianDate" => "2026-08-08",
            "LunarDate" => "农历 六月廿六",
            "DayOfWeek" => "星期六",
            "DataSource" or "Api" when !string.IsNullOrWhiteSpace(representativeValue) => representativeValue,
            _ => string.IsNullOrWhiteSpace(element.Text) ? "示例文本" : element.Text
        };
        string font = InstalledFontService.ResolveFont(element.FontFamily);
        element.FontFamily = font;
        if (Thread.CurrentThread.GetApartmentState() == ApartmentState.STA)
        {
            var visual = WallpaperElementVisualFactory.CreateTextBlock(element, text);
            visual.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            return new Size(Math.Max(1, visual.DesiredSize.Width), Math.Max(1, visual.DesiredSize.Height));
        }

        var formatted = new FormattedText(
            text,
            CultureInfo.CurrentCulture,
            FlowDirection.LeftToRight,
            new Typeface(new FontFamily(font), element.Italic ? FontStyles.Italic : FontStyles.Normal,
                element.Bold ? FontWeights.Bold : FontWeights.Normal, FontStretches.Normal),
            element.FontSize,
            Brushes.White,
            96);
        double padding = element.BackgroundEnabled ? Math.Max(0, element.BackgroundPadding) * 2 : 0;
        double width = element.LayoutWidth > 0 ? element.LayoutWidth : formatted.Width + padding;
        return new Size(width, formatted.Height + padding);
    }

    internal static bool AutoCorrectContrast(
        TextElementState element,
        Rect rect,
        WallpaperState state,
        WallpaperImageAnalysisResult analysis)
    {
        WallpaperImageGridCell? cell = FindCell(rect, state, analysis);
        if (cell == null || ContrastRatio(element.Color, cell.AverageLuminance) >= 3.0) return false;
        element.Color = cell.AverageLuminance >= 0.45 ? "#111111" : "#FFFFFF";
        return true;
    }

    private static void ValidateImageZone(
        int index,
        TextElementState element,
        Rect rect,
        WallpaperState state,
        WallpaperImageAnalysisResult analysis,
        WallpaperLayoutValidationResult result)
    {
        WallpaperImageGridCell? cell = FindCell(rect, state, analysis);
        if (cell == null) return;
        double safety = WallpaperImageAnalysisService.SafetyScore(cell.EdgeDensity, cell.LuminanceVariance);
        if (cell.EdgeDensity >= 0.35)
            result.Warnings.Add($"元素 {index + 1} 位于高细节区域，文字可能不易阅读。");
        if (safety < 0.4)
            result.Warnings.Add($"元素 {index + 1} 所在图片区域安全分较低（{safety:F2}）。");
        double contrast = ContrastRatio(element.Color, cell.AverageLuminance);
        if (contrast < 3.0)
            result.Warnings.Add($"元素 {index + 1} 与背景对比度不足（{contrast:F2}:1）。");
    }

    internal static WallpaperImageGridCell? FindCell(
        Rect rect,
        WallpaperState state,
        WallpaperImageAnalysisResult analysis)
    {
        if (state.DesignWidth <= 0 || state.DesignHeight <= 0) return null;
        double centerX = Math.Clamp(rect.X + (rect.Width / 2), 0, Math.Max(0, state.DesignWidth - double.Epsilon));
        double centerY = Math.Clamp(rect.Y + (rect.Height / 2), 0, Math.Max(0, state.DesignHeight - double.Epsilon));
        int column = Math.Clamp((int)(centerX / state.DesignWidth * 6), 0, 5);
        int row = Math.Clamp((int)(centerY / state.DesignHeight * 4), 0, 3);
        return analysis.GridAnalysis.FirstOrDefault(cell => cell.Column == column && cell.Row == row);
    }

    internal static double ContrastRatio(string colorText, double backgroundLuminance)
    {
        Color color;
        try { color = (Color)ColorConverter.ConvertFromString(colorText); }
        catch { color = Colors.White; }
        double foreground = RelativeLuminance(color);
        double lighter = Math.Max(foreground, backgroundLuminance);
        double darker = Math.Min(foreground, backgroundLuminance);
        return (lighter + 0.05) / (darker + 0.05);
    }

    private static double RelativeLuminance(Color color) =>
        (0.2126 * Linear(color.R / 255d)) + (0.7152 * Linear(color.G / 255d)) + (0.0722 * Linear(color.B / 255d));

    private static double Linear(double channel) => channel <= 0.04045
        ? channel / 12.92
        : Math.Pow((channel + 0.055) / 1.055, 2.4);

    internal static double GetOverlapRatio(Rect first, Rect second)
    {
        Rect intersection = Rect.Intersect(first, second);
        if (intersection.IsEmpty) return 0;
        double intersectionArea = intersection.Width * intersection.Height;
        double smallerArea = Math.Min(first.Width * first.Height, second.Width * second.Height);
        return smallerArea <= 0 ? 0 : intersectionArea / smallerArea;
    }
}
