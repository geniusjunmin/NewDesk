using NewDesk.Models;
using NewDesk.Services;
using Xunit;

namespace NewDesk.Tests;

public sealed class WallpaperStyleInteractionTests
{
    [Fact]
    public void LockedElementCannotMove()
    {
        var element = new TextElementState { X = 10, Y = 20, IsLocked = true };

        bool changed = WallpaperEditorElementFactory.TrySetPosition(element, 100, 200);

        Assert.False(changed);
        Assert.Equal((10d, 20d), (element.X, element.Y));
    }

    [Fact]
    public void FocusModeDimsOtherElements()
    {
        var first = new TextElementState();
        var second = new TextElementState();
        var session = new WallpaperEditorSession(new WallpaperState { TextElements = [first, second] });
        TextElementState focused = session.WorkingWallpaper.TextElements[0];
        TextElementState other = session.WorkingWallpaper.TextElements[1];

        WallpaperFocusModeService.Enter(session, focused);

        Assert.Equal(1, WallpaperFocusModeService.GetOpacity(session, focused));
        Assert.Equal(0.25, WallpaperFocusModeService.GetOpacity(session, other));
        Assert.False(WallpaperFocusModeService.CanInteract(session, other));
    }

    [Fact]
    public void EscapeExitsFocusMode()
    {
        var session = new WallpaperEditorSession(new WallpaperState());
        var element = new TextElementState();
        session.WorkingWallpaper.TextElements.Add(element);
        WallpaperFocusModeService.Enter(session, element);

        WallpaperFocusModeService.Exit(session);

        Assert.Null(session.FocusElementId);
        Assert.True(WallpaperFocusModeService.CanInteract(session, element));
    }

    [Fact]
    public void AutoColorOnDarkBackgroundReturnsLightText() =>
        Assert.Equal("#FFFFFF", WallpaperAutomaticTextColorService.FromLuminance(0.12));

    [Fact]
    public void AutoColorOnLightBackgroundReturnsDarkText() =>
        Assert.Equal("#111111", WallpaperAutomaticTextColorService.FromLuminance(0.9));

    [Fact]
    public void SmartGuideSnapsToCanvasCenter()
    {
        var result = new WallpaperAlignmentGuideService().Snap(
            requestedX: 446, requestedY: 100, elementWidth: 100, elementHeight: 40,
            canvasWidth: 1000, canvasHeight: 600, otherElements: []);

        Assert.Equal(450, result.X);
        Assert.Equal(500, result.VerticalGuide);
    }

    [Fact]
    public void SmartGuideSnapsToOtherElementEdge()
    {
        var other = new WallpaperElementLayoutBox(Guid.NewGuid(), 700, 200, 160, 50);

        var result = new WallpaperAlignmentGuideService().Snap(
            requestedX: 705, requestedY: 320, elementWidth: 120, elementHeight: 40,
            canvasWidth: 1000, canvasHeight: 600, otherElements: [other]);

        Assert.Equal(700, result.X);
        Assert.Equal(700, result.VerticalGuide);
    }

    [Fact]
    public void InlineTextEditAppliesChangedTextAndAllowsEmptyText()
    {
        var element = new TextElementState { Text = "旧文字" };

        Assert.True(WallpaperInlineTextEditService.Apply(element, "画布内编辑"));
        Assert.Equal("画布内编辑", element.Text);
        Assert.False(WallpaperInlineTextEditService.Apply(element, "画布内编辑"));
        Assert.True(WallpaperInlineTextEditService.Apply(element, string.Empty));
        Assert.Equal(string.Empty, element.Text);
    }

    [Fact]
    public void InlineEditorStartsWithStoredTemplateTextAndElementStyle()
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                var element = new TextElementState
                {
                    Text = "今日金价：{今日金价}",
                    FontSize = 42,
                    Bold = true,
                    Alignment = "Right"
                };

                var editor = WallpaperElementVisualFactory.CreateInlineEditor(element);

                Assert.Equal(element.Text, editor.Text);
                Assert.Equal(42, editor.FontSize);
                Assert.Equal(System.Windows.FontWeights.Bold, editor.FontWeight);
                Assert.Equal(System.Windows.TextAlignment.Right, editor.TextAlignment);
                Assert.True(editor.AcceptsReturn);
            }
            catch (Exception ex) { failure = ex; }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        Assert.Null(failure);
    }
}
