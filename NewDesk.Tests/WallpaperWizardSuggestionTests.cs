using NewDesk.Models;
using NewDesk.Models.DynamicData;
using NewDesk.Services;
using Xunit;

namespace NewDesk.Tests;

public sealed class WallpaperWizardSuggestionTests
{
    [Fact]
    public void MissingDateSuggestsAddingDate()
    {
        WallpaperWizardSuggestion suggestion = new WallpaperWizardSuggestionService()
            .GetSuggestion(new WallpaperState(), analysis: null);

        Assert.Equal(WallpaperWizardSuggestionAction.AddDate, suggestion.Action);
    }

    [Fact]
    public void BrightBackgroundSuggestsDarkTextAfterCoreContentExists()
    {
        var wallpaper = new WallpaperState
        {
            TextElements =
            [
                new TextElementState { DynamicType = "GregorianDate" },
                new TextElementState { DynamicType = "DataSource", DataSourceId = "weather" }
            ]
        };
        var analysis = new WallpaperImageAnalysisResult { GlobalLuminance = 0.8 };

        WallpaperWizardSuggestion suggestion = new WallpaperWizardSuggestionService()
            .GetSuggestion(wallpaper, analysis, [new DynamicDataSource { Id = "weather", Health = DynamicDataSourceHealth.Healthy }]);

        Assert.Equal(WallpaperWizardSuggestionAction.UseDarkText, suggestion.Action);
    }

    [Fact]
    public void BrokenBoundSourceSuggestsRepair()
    {
        var wallpaper = new WallpaperState
        {
            TextElements =
            [
                new TextElementState { DynamicType = "GregorianDate" },
                new TextElementState { DynamicType = "DataSource", DataSourceId = "gold" }
            ]
        };
        var source = new DynamicDataSource { Id = "gold", Name = "今日金价", Health = DynamicDataSourceHealth.Broken };

        WallpaperWizardSuggestion suggestion = new WallpaperWizardSuggestionService()
            .GetSuggestion(wallpaper, analysis: null, [source]);

        Assert.Equal(WallpaperWizardSuggestionAction.RepairDynamicData, suggestion.Action);
        Assert.Contains("今日金价", suggestion.Message);
    }

    [Fact]
    public void UndoWorksAfterAutomaticLayout()
    {
        var original = new WallpaperState
        {
            BackgroundMode = WallpaperBackgroundMode.Solid,
            BackgroundColor1 = "#000000",
            TextElements = [new TextElementState { Text = "Date", X = 10, Y = 20 }]
        };
        var history = new WallpaperUndoManager();
        history.PushSnapshot(original);
        WallpaperState optimized = WallpaperEditorSession.DeepClone(original);
        optimized.BackgroundColor1 = "#FFFFFF";
        optimized.TextElements[0].X = 900;

        WallpaperState restored = history.Undo(optimized)!;

        Assert.Equal("#000000", restored.BackgroundColor1);
        Assert.Equal(10, restored.TextElements[0].X);
    }

    [Fact]
    public void UndoWorksAfterQuickTemplate()
    {
        var wallpaper = new WallpaperState { DesignWidth = 1920, DesignHeight = 1080 };
        var history = new WallpaperUndoManager();
        history.PushSnapshot(wallpaper);
        new WallpaperQuickTemplateService().Apply(wallpaper, WallpaperQuickTemplate.Minimal);
        Assert.NotEmpty(wallpaper.TextElements);

        WallpaperState restored = history.Undo(wallpaper)!;

        Assert.Empty(restored.TextElements);
    }
}
