using System.Text.Json;
using NewDesk.Models;

namespace NewDesk.Services;

public sealed class WallpaperEditorSession
{
    public WallpaperState OriginalWallpaper { get; }
    public WallpaperState WorkingWallpaper { get; private set; }
    public Guid? SelectedElementId { get; set; }
    public WallpaperWizardStep WizardStep { get; private set; }
    public bool IsDirty { get; private set; }
    public WallpaperEditorMode Mode { get; private set; }
    public Guid? FocusElementId { get; set; }
    public bool ReviewPassed { get; private set; }
    public WallpaperUndoManager UndoManager { get; } = new();

    public WallpaperEditorSession(
        WallpaperState originalWallpaper,
        WallpaperEditorMode mode = WallpaperEditorMode.Wizard)
    {
        ArgumentNullException.ThrowIfNull(originalWallpaper);
        OriginalWallpaper = originalWallpaper;
        WorkingWallpaper = DeepClone(originalWallpaper);
        Mode = mode;
        WizardStep = DetermineInitialStep(WorkingWallpaper);
    }

    public void SetMode(WallpaperEditorMode mode) => Mode = mode;

    public void GoToStep(WallpaperWizardStep step) => WizardStep = step;

    public void MarkDirty()
    {
        IsDirty = true;
        ReviewPassed = false;
    }

    public void SetReviewResult(bool hasErrors) => ReviewPassed = !hasErrors;

    public bool IsStepComplete(WallpaperWizardStep step) => step switch
    {
        WallpaperWizardStep.Background => HasBackground(WorkingWallpaper),
        WallpaperWizardStep.Content => WorkingWallpaper.TextElements.Any(element => element.IsVisible),
        WallpaperWizardStep.Style => true,
        WallpaperWizardStep.Review => ReviewPassed,
        WallpaperWizardStep.Save => !IsDirty,
        _ => false
    };

    public WallpaperState Commit()
    {
        CopyState(WorkingWallpaper, OriginalWallpaper);
        IsDirty = false;
        return OriginalWallpaper;
    }

    public void ReplaceWorkingWallpaper(
        WallpaperState workingWallpaper,
        bool markDirty = true,
        bool clearUndo = true)
    {
        ArgumentNullException.ThrowIfNull(workingWallpaper);
        WorkingWallpaper = DeepClone(workingWallpaper);
        SelectedElementId = null;
        FocusElementId = null;
        ReviewPassed = false;
        if (clearUndo) UndoManager.Clear();
        if (markDirty) IsDirty = true;
    }

    public static WallpaperWizardStep DetermineInitialStep(WallpaperState wallpaper)
    {
        if (!HasBackground(wallpaper)) return WallpaperWizardStep.Background;
        return wallpaper.TextElements.Any(element => element.IsVisible)
            ? WallpaperWizardStep.Style
            : WallpaperWizardStep.Content;
    }

    public static bool HasBackground(WallpaperState wallpaper) =>
        wallpaper.BackgroundMode is WallpaperBackgroundMode.Solid or WallpaperBackgroundMode.LinearGradient ||
        !string.IsNullOrWhiteSpace(wallpaper.BackgroundAssetId) ||
        !string.IsNullOrWhiteSpace(wallpaper.BackgroundImagePath);

    public static WallpaperState DeepClone(WallpaperState wallpaper) =>
        JsonSerializer.Deserialize<WallpaperState>(JsonSerializer.Serialize(wallpaper))
        ?? throw new InvalidOperationException("Unable to clone wallpaper state.");

    public static void CopyState(WallpaperState source, WallpaperState target)
    {
        WallpaperState clone = DeepClone(source);
        target.BuiltInId = clone.BuiltInId;
        target.Name = clone.Name;
        target.BackgroundImagePath = clone.BackgroundImagePath;
        target.BackgroundAssetId = clone.BackgroundAssetId;
        target.BackgroundMode = clone.BackgroundMode;
        target.BackgroundImageFitMode = clone.BackgroundImageFitMode;
        target.BackgroundColor1 = clone.BackgroundColor1;
        target.BackgroundColor2 = clone.BackgroundColor2;
        target.BackgroundGradientAngle = clone.BackgroundGradientAngle;
        target.TextElements = clone.TextElements;
        target.RefreshIntervalMinutes = clone.RefreshIntervalMinutes;
        target.DesignWidth = clone.DesignWidth;
        target.DesignHeight = clone.DesignHeight;
    }
}
