using NewDesk.Models;
using NewDesk.Services;
using Xunit;

namespace NewDesk.Tests;

public sealed class WallpaperEditorSessionTests
{
    [Fact]
    public void NewWallpaper_StartsAtBackgroundStep()
    {
        var session = new WallpaperEditorSession(new WallpaperState { Name = "New" });

        Assert.Equal(WallpaperWizardStep.Background, session.WizardStep);
    }

    [Fact]
    public void ExistingWallpaper_StartsAtStyleStep()
    {
        var original = new WallpaperState
        {
            BackgroundMode = WallpaperBackgroundMode.Solid,
            TextElements = [new TextElementState { Text = "Date" }]
        };

        var session = new WallpaperEditorSession(original);

        Assert.Equal(WallpaperWizardStep.Style, session.WizardStep);
    }

    [Fact]
    public void StepCompletion_BackgroundDetected()
    {
        var session = new WallpaperEditorSession(new WallpaperState());
        Assert.False(session.IsStepComplete(WallpaperWizardStep.Background));

        session.WorkingWallpaper.BackgroundMode = WallpaperBackgroundMode.LinearGradient;

        Assert.True(session.IsStepComplete(WallpaperWizardStep.Background));
    }

    [Fact]
    public void StepCompletion_ContentDetected()
    {
        var session = new WallpaperEditorSession(new WallpaperState());
        Assert.False(session.IsStepComplete(WallpaperWizardStep.Content));

        session.WorkingWallpaper.TextElements.Add(new TextElementState { Text = "Hello" });

        Assert.True(session.IsStepComplete(WallpaperWizardStep.Content));
    }

    [Fact]
    public void WizardAndAdvancedShareSameDraft()
    {
        var session = new WallpaperEditorSession(new WallpaperState());
        WallpaperState draft = session.WorkingWallpaper;
        draft.TextElements.Add(new TextElementState { Text = "Shared" });

        session.SetMode(WallpaperEditorMode.Advanced);
        session.SetMode(WallpaperEditorMode.Wizard);

        Assert.Same(draft, session.WorkingWallpaper);
        Assert.Equal("Shared", Assert.Single(session.WorkingWallpaper.TextElements).Text);
    }

    [Fact]
    public void CancelDoesNotMutateOriginal()
    {
        var original = new WallpaperState
        {
            Name = "Original",
            TextElements = [new TextElementState { Text = "Before", X = 10 }]
        };
        var session = new WallpaperEditorSession(original);

        session.WorkingWallpaper.Name = "Draft";
        session.WorkingWallpaper.TextElements[0].Text = "After";
        session.WorkingWallpaper.TextElements[0].X = 900;
        session.MarkDirty();

        Assert.Equal("Original", original.Name);
        Assert.Equal("Before", original.TextElements[0].Text);
        Assert.Equal(10, original.TextElements[0].X);
    }

    [Fact]
    public void SaveCommitsDraft()
    {
        var original = new WallpaperState { Name = "Original" };
        var session = new WallpaperEditorSession(original);
        session.WorkingWallpaper.Name = "Office";
        session.WorkingWallpaper.BackgroundImageFitMode = WallpaperImageFitMode.Contain;
        session.WorkingWallpaper.TextElements.Add(new TextElementState { Text = "Date" });
        session.MarkDirty();

        WallpaperState committed = session.Commit();

        Assert.Same(original, committed);
        Assert.Equal("Office", original.Name);
        Assert.Equal(WallpaperImageFitMode.Contain, original.BackgroundImageFitMode);
        Assert.Equal("Date", Assert.Single(original.TextElements).Text);
        Assert.False(session.IsDirty);
    }
}
