using NewDesk.Dialogs;
using NewDesk.Models;
using NewDesk.Models.DynamicData;
using NewDesk.Services;
using Xunit;

namespace NewDesk.Tests;

public sealed class WallpaperWizardTests
{
    [Fact]
    public void WizardNavigation_AllowsJumpingWithoutBackground()
    {
        var session = new WallpaperEditorSession(new WallpaperState());

        session.GoToStep(WallpaperWizardStep.Content);

        Assert.Equal(WallpaperWizardStep.Content, session.WizardStep);
        Assert.False(session.IsStepComplete(WallpaperWizardStep.Background));
    }

    [Fact]
    public void DataSourcePickerDoesNotExposeId()
    {
        var source = new DynamicDataSource
        {
            Id = "private-technical-id",
            Name = "今日金价",
            Url = "https://example.test/private-api",
            LastCachedValue = "948.42",
            Health = DynamicDataSourceHealth.Healthy
        };

        DynamicDataSourcePickerItem item = DynamicDataSourcePickerItem.Create(source);
        string[] visibleProperties = typeof(DynamicDataSourcePickerItem).GetProperties()
            .Select(property => property.Name).ToArray();

        Assert.DoesNotContain("Id", visibleProperties);
        Assert.DoesNotContain("Url", visibleProperties);
        Assert.Equal("今日金价", item.Name);
        Assert.Equal("948.42", item.LastCachedValue);
        Assert.Equal("正常", item.HealthText);
    }

    [Fact]
    public void WizardAndAdvancedUseSameElementCollection()
    {
        var session = new WallpaperEditorSession(new WallpaperState());
        var service = new WallpaperWizardContentService();
        service.Add(session.WorkingWallpaper, WallpaperWizardContentKind.GregorianDate);

        session.SetMode(WallpaperEditorMode.Advanced);
        session.WorkingWallpaper.TextElements[0].FontSize = 72;
        session.SetMode(WallpaperEditorMode.Wizard);

        Assert.Equal(72, Assert.Single(session.WorkingWallpaper.TextElements).FontSize);
    }

    [Fact]
    public void WallpaperRotationOnlyShownAtSaveStep()
    {
        Assert.False(WallpaperWizardVisibilityPolicy.ShowRotation(WallpaperWizardStep.Background));
        Assert.False(WallpaperWizardVisibilityPolicy.ShowRotation(WallpaperWizardStep.Content));
        Assert.False(WallpaperWizardVisibilityPolicy.ShowRotation(WallpaperWizardStep.Style));
        Assert.False(WallpaperWizardVisibilityPolicy.ShowRotation(WallpaperWizardStep.Review));
        Assert.True(WallpaperWizardVisibilityPolicy.ShowRotation(WallpaperWizardStep.Save));
    }

    [Fact]
    public void AiDesignOnExistingWallpaper_PreservesUserContentAndDataSource()
    {
        var original = new WallpaperState
        {
            TextElements =
            [
                new TextElementState
                {
                    Text = "今日金价：{今日金价}", DynamicType = "DataSource", DataSourceId = "gold", X = 10
                }
            ]
        };
        var design = new WallpaperState
        {
            BackgroundMode = WallpaperBackgroundMode.LinearGradient,
            TextElements = [new TextElementState { Text = "AI changed this", DynamicType = "DataSource", X = 800 }]
        };

        WallpaperState result = WallpaperEditorWindow.PreserveContentAndApplyDesign(original, design);

        TextElementState element = Assert.Single(result.TextElements);
        Assert.Equal("今日金价：{今日金价}", element.Text);
        Assert.Equal("gold", element.DataSourceId);
        Assert.Equal(800, element.X);
        Assert.Equal(WallpaperBackgroundMode.LinearGradient, result.BackgroundMode);
    }

    [Fact]
    public void AiDesignOnBlankWallpaper_KeepsGeneratedElements()
    {
        var original = new WallpaperState();
        var design = new WallpaperState
        {
            TextElements = [new TextElementState { Text = "{公历日期}", DynamicType = "GregorianDate" }]
        };

        WallpaperState result = WallpaperEditorWindow.PreserveContentAndApplyDesign(original, design);

        Assert.Equal("GregorianDate", Assert.Single(result.TextElements).DynamicType);
    }
}
