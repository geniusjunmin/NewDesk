using System.Globalization;
using System.Threading;
using System.Windows;
using System.Windows.Media;
using NewDesk.Models;
using NewDesk.Models.Ai.Configuration;

namespace NewDesk.Services;

public sealed class WallpaperLayoutResult
{
    public WallpaperState Draft { get; init; } = new();
    public IReadOnlyList<Rect> ElementRects { get; init; } = [];
    public IReadOnlyList<string> Errors { get; init; } = [];
    public IReadOnlyList<string> Warnings { get; init; } = [];
    public bool IsValid => Errors.Count == 0;
}

public static class WallpaperLayoutEngine
{
    public static WallpaperLayoutResult CreateDraft(
        WallpaperDesignPlan plan,
        WallpaperState? baseWallpaper = null,
        WallpaperImageAnalysisResult? imageAnalysis = null,
        IReadOnlyCollection<string>? dataSourceIds = null,
        IReadOnlyDictionary<string, string>? representativeValues = null)
    {
        double width = plan.DesignWidth > 0 ? plan.DesignWidth : baseWallpaper?.DesignWidth ?? 1920;
        double height = plan.DesignHeight > 0 ? plan.DesignHeight : baseWallpaper?.DesignHeight ?? 1080;
        var draft = new WallpaperState
        {
            Name = string.IsNullOrWhiteSpace(plan.Name) ? baseWallpaper?.Name ?? "AI 桌面" : plan.Name,
            DesignWidth = width,
            DesignHeight = height,
            RefreshIntervalMinutes = Math.Max(0, plan.RefreshIntervalMinutes),
            BackgroundMode = ConvertBackgroundMode(plan.Background.Mode),
            BackgroundColor1 = plan.Background.Color1,
            BackgroundColor2 = plan.Background.Color2,
            BackgroundGradientAngle = plan.Background.GradientAngle,
            BackgroundImagePath = plan.PendingLocalBackgroundPath ?? baseWallpaper?.BackgroundImagePath,
            BackgroundAssetId = string.IsNullOrWhiteSpace(plan.PendingLocalBackgroundPath)
                ? baseWallpaper?.BackgroundAssetId
                : null
        };

        double marginX = width * 0.03;
        double marginY = height * 0.03;
        var rects = new List<Rect>();
        foreach (var elementPlan in plan.Elements.OrderBy(element => element.ZIndex))
        {
            var element = CreateElement(elementPlan);
            string? representativeValue = !string.IsNullOrWhiteSpace(element.DataSourceId) &&
                                          representativeValues?.TryGetValue(element.DataSourceId, out string? value) == true
                ? value
                : null;
            Size measured = MeasureElement(element, representativeValue);
            Point anchored = GetAnchorPosition(elementPlan.Anchor, width, height, measured, marginX, marginY);
            double x = anchored.X + (elementPlan.OffsetXPercent / 100d * width);
            double y = anchored.Y + (elementPlan.OffsetYPercent / 100d * height);
            x = Math.Clamp(x, marginX, Math.Max(marginX, width - marginX - measured.Width));
            y = Math.Clamp(y, marginY, Math.Max(marginY, height - marginY - measured.Height));
            var rect = new Rect(x, y, measured.Width, measured.Height);
            rect = RepositionToAvoidOverlap(rect, rects, width, height, marginX, marginY);
            element.X = rect.X;
            element.Y = rect.Y;
            draft.TextElements.Add(element);
            rects.Add(rect);
        }

        if (imageAnalysis != null)
        {
            for (int index = 0; index < draft.TextElements.Count && index < rects.Count; index++)
                WallpaperLayoutValidator.AutoCorrectContrast(draft.TextElements[index], rects[index], draft, imageAnalysis);
        }

        var validation = WallpaperLayoutValidator.Validate(draft, rects, imageAnalysis, dataSourceIds ?? []);
        return new WallpaperLayoutResult
        {
            Draft = draft,
            ElementRects = rects,
            Errors = validation.Errors,
            Warnings = validation.Warnings
        };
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
        return new Size(formatted.Width + padding, formatted.Height + padding);
    }

    private static TextElementState CreateElement(WallpaperElementPlan plan)
    {
        string? dynamicType = plan.ElementType.Equals("Text", StringComparison.OrdinalIgnoreCase)
            ? null
            : plan.ElementType;
        return new TextElementState
        {
            Text = plan.Text,
            DynamicType = dynamicType,
            DataSourceId = plan.DataSourceRef,
            FontSize = plan.FontSize,
            FontFamily = InstalledFontService.ResolveFont(plan.FontFamily),
            Color = plan.Color,
            Bold = plan.Bold,
            Italic = plan.Italic,
            Underline = plan.Underline,
            ShadowEnabled = plan.Shadow,
            StrokeEnabled = plan.Stroke,
            BackgroundEnabled = plan.Background,
            ZIndex = plan.ZIndex
        };
    }

    private static WallpaperBackgroundMode ConvertBackgroundMode(WallpaperPlanBackgroundMode mode) => mode switch
    {
        WallpaperPlanBackgroundMode.Image => WallpaperBackgroundMode.Image,
        WallpaperPlanBackgroundMode.Solid => WallpaperBackgroundMode.Solid,
        WallpaperPlanBackgroundMode.LinearGradient => WallpaperBackgroundMode.LinearGradient,
        _ => WallpaperBackgroundMode.Auto
    };

    private static Point GetAnchorPosition(
        WallpaperAnchor anchor,
        double width,
        double height,
        Size size,
        double marginX,
        double marginY)
    {
        double left = marginX;
        double centerX = (width - size.Width) / 2;
        double right = width - marginX - size.Width;
        double top = marginY;
        double centerY = (height - size.Height) / 2;
        double bottom = height - marginY - size.Height;
        return anchor switch
        {
            WallpaperAnchor.TopLeft => new Point(left, top),
            WallpaperAnchor.TopCenter => new Point(centerX, top),
            WallpaperAnchor.TopRight => new Point(right, top),
            WallpaperAnchor.CenterLeft => new Point(left, centerY),
            WallpaperAnchor.Center => new Point(centerX, centerY),
            WallpaperAnchor.CenterRight => new Point(right, centerY),
            WallpaperAnchor.BottomLeft => new Point(left, bottom),
            WallpaperAnchor.BottomCenter => new Point(centerX, bottom),
            WallpaperAnchor.BottomRight => new Point(right, bottom),
            _ => new Point(left, top)
        };
    }

    private static Rect RepositionToAvoidOverlap(
        Rect candidate,
        IReadOnlyList<Rect> existing,
        double width,
        double height,
        double marginX,
        double marginY)
    {
        if (!existing.Any(rect => WallpaperLayoutValidator.GetOverlapRatio(candidate, rect) > 0.2)) return candidate;
        double step = Math.Max(12, candidate.Height + (height * 0.02));
        for (int attempt = 1; attempt <= 12; attempt++)
        {
            double downY = candidate.Y + (attempt * step);
            if (downY + candidate.Height <= height - marginY)
            {
                var moved = new Rect(candidate.X, downY, candidate.Width, candidate.Height);
                if (!existing.Any(rect => WallpaperLayoutValidator.GetOverlapRatio(moved, rect) > 0.2)) return moved;
            }
            double upY = candidate.Y - (attempt * step);
            if (upY >= marginY)
            {
                var moved = new Rect(candidate.X, upY, candidate.Width, candidate.Height);
                if (!existing.Any(rect => WallpaperLayoutValidator.GetOverlapRatio(moved, rect) > 0.2)) return moved;
            }
        }
        return new Rect(
            Math.Clamp(candidate.X, marginX, Math.Max(marginX, width - marginX - candidate.Width)),
            Math.Clamp(candidate.Y, marginY, Math.Max(marginY, height - marginY - candidate.Height)),
            candidate.Width,
            candidate.Height);
    }
}
