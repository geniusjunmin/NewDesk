using NewDesk.Models;

namespace NewDesk.Services;

public sealed class WallpaperQuickTemplateService
{
    private readonly WallpaperWizardContentService _contentService = new();

    public IReadOnlyList<TextElementState> Apply(
        WallpaperState wallpaper,
        WallpaperQuickTemplate template,
        IReadOnlyList<DynamicDataSource>? sources = null,
        WallpaperImageAnalysisResult? analysis = null)
    {
        var added = new List<TextElementState>();
        AddIfMissing(WallpaperWizardContentKind.GregorianDate, "GregorianDate");
        AddIfMissing(WallpaperWizardContentKind.DayOfWeek, "DayOfWeek");

        if (template == WallpaperQuickTemplate.Office)
        {
            TextElementState reminder = _contentService.Add(wallpaper, WallpaperWizardContentKind.CustomText, analysis);
            reminder.Text = "今日待办";
            added.Add(reminder);
            if (sources?.FirstOrDefault() is DynamicDataSource source)
                AddSourceIfMissing(source);
        }
        else if (template == WallpaperQuickTemplate.Information)
        {
            AddIfMissing(WallpaperWizardContentKind.LunarDate, "LunarDate");
            foreach (DynamicDataSource source in sources?.Take(3) ?? []) AddSourceIfMissing(source);
        }
        return added;

        void AddIfMissing(WallpaperWizardContentKind kind, string dynamicType)
        {
            if (wallpaper.TextElements.Any(element => element.DynamicType == dynamicType)) return;
            added.Add(_contentService.Add(wallpaper, kind, analysis));
        }

        void AddSourceIfMissing(DynamicDataSource source)
        {
            if (wallpaper.TextElements.Any(element => element.DataSourceId == source.Id)) return;
            added.Add(_contentService.AddDataSource(wallpaper, source, analysis));
        }
    }
}
