using System.Windows;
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
        var rects = measuredRects ?? state.TextElements.Select(element =>
        {
            Size size = WallpaperLayoutEngine.MeasureElement(element);
            return new Rect(element.X, element.Y, size.Width, size.Height);
        }).ToList();
        var bounds = new Rect(0, 0, state.DesignWidth, state.DesignHeight);
        for (int index = 0; index < rects.Count; index++)
        {
            if (!bounds.Contains(rects[index])) result.Errors.Add($"元素 {index + 1} 超出画布范围。");
            if (index < state.TextElements.Count)
            {
                var element = state.TextElements[index];
                if (!string.IsNullOrEmpty(element.DataSourceId) &&
                    (dataSourceIds == null || !dataSourceIds.Contains(element.DataSourceId)))
                    result.Errors.Add($"元素 {index + 1} 引用了不存在的数据源。");
            }
            for (int other = index + 1; other < rects.Count; other++)
            {
                if (GetOverlapRatio(rects[index], rects[other]) > 0.2)
                    result.Errors.Add($"元素 {index + 1} 与元素 {other + 1} 明显重叠。");
            }
        }
        return result;
    }

    internal static double GetOverlapRatio(Rect first, Rect second)
    {
        Rect intersection = Rect.Intersect(first, second);
        if (intersection.IsEmpty) return 0;
        double intersectionArea = intersection.Width * intersection.Height;
        double smallerArea = Math.Min(first.Width * first.Height, second.Width * second.Height);
        return smallerArea <= 0 ? 0 : intersectionArea / smallerArea;
    }
}
