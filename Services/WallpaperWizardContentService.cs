using NewDesk.Models;
using NewDesk.Services.DynamicData;

namespace NewDesk.Services;

public sealed class WallpaperWizardContentService
{
    private readonly WallpaperElementPlacementService _placement;

    public WallpaperWizardContentService(WallpaperElementPlacementService? placement = null)
    {
        _placement = placement ?? new WallpaperElementPlacementService();
    }

    public TextElementState Add(
        WallpaperState wallpaper,
        WallpaperWizardContentKind kind,
        WallpaperImageAnalysisResult? analysis = null)
    {
        TextElementState element = Create(kind);
        _placement.Place(wallpaper, element, analysis);
        element.ZIndex = wallpaper.TextElements.Count == 0
            ? 0
            : wallpaper.TextElements.Max(existing => existing.ZIndex) + 1;
        wallpaper.TextElements.Add(element);
        return element;
    }

    public TextElementState AddDataSource(
        WallpaperState wallpaper,
        DynamicDataSource source,
        WallpaperImageAnalysisResult? analysis = null)
    {
        TextElementState element = WallpaperEditorElementFactory.CreateDataSourceElement(source, wallpaper)
            ?? throw new ArgumentException("Dynamic data source is required.", nameof(source));
        _placement.Place(wallpaper, element, analysis);
        wallpaper.TextElements.Add(element);
        WallpaperDynamicRefreshPolicy.ApplySourceRecommendation(wallpaper, source);
        return element;
    }

    private static TextElementState Create(WallpaperWizardContentKind kind) => kind switch
    {
        WallpaperWizardContentKind.GregorianDate => new TextElementState
        {
            Text = "{公历日期}", DynamicType = "GregorianDate", FontSize = 48,
            Color = "#FFFFFF", Bold = true
        },
        WallpaperWizardContentKind.LunarDate => new TextElementState
        {
            Text = "{农历日期}", DynamicType = "LunarDate", FontSize = 32, Color = "#FFFFFF"
        },
        WallpaperWizardContentKind.DayOfWeek => new TextElementState
        {
            Text = "{星期}", DynamicType = "DayOfWeek", FontSize = 36, Color = "#FFFFFF"
        },
        WallpaperWizardContentKind.CustomText => new TextElementState
        {
            Text = "双击编辑文字", FontSize = 36, Color = "#FFFFFF"
        },
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "Use AddDataSource for dynamic data.")
    };
}
