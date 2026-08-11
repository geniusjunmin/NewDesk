using NewDesk.Models;
using NewDesk.Models.DynamicData;

namespace NewDesk.Services;

public sealed class WallpaperWizardSuggestionService
{
    public WallpaperWizardSuggestion GetSuggestion(
        WallpaperState wallpaper,
        WallpaperImageAnalysisResult? analysis,
        IReadOnlyCollection<DynamicDataSource>? sources = null)
    {
        sources ??= [];
        bool hasDate = wallpaper.TextElements.Any(element => element.IsVisible &&
            element.DynamicType is "GregorianDate" or "LunarDate" or "DayOfWeek");
        if (!hasDate)
            return new WallpaperWizardSuggestion(
                "添加日期可以让桌面更实用。",
                "添加日期",
                WallpaperWizardSuggestionAction.AddDate);

        DynamicDataSource? broken = sources.FirstOrDefault(source =>
            (source.Health is DynamicDataSourceHealth.Broken or DynamicDataSourceHealth.NeedsLogin) &&
            wallpaper.TextElements.Any(element => element.DataSourceId == source.Id));
        if (broken != null)
            return new WallpaperWizardSuggestion(
                $"“{broken.Name}”无法更新，建议重新配置。",
                "重新配置",
                WallpaperWizardSuggestionAction.RepairDynamicData);

        bool hasDynamic = wallpaper.TextElements.Any(element => element.IsVisible &&
            (element.DynamicType == "DataSource" || !string.IsNullOrWhiteSpace(element.DataSourceId)));
        if (!hasDynamic)
            return new WallpaperWizardSuggestion(
                "添加天气、价格或磁盘空间等动态信息，可以让桌面更有用。",
                "添加动态信息",
                WallpaperWizardSuggestionAction.AddDynamicData);

        if (analysis?.GlobalLuminance >= 0.55)
            return new WallpaperWizardSuggestion(
                "背景比较亮，建议使用深色文字。",
                "使用深色文字",
                WallpaperWizardSuggestionAction.UseDarkText);

        return new WallpaperWizardSuggestion(
            "内容已经齐全，可以继续调整位置和字体效果。",
            "调整样式",
            WallpaperWizardSuggestionAction.ReviewLayout);
    }
}
