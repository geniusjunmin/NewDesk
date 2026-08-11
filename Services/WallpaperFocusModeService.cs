using NewDesk.Models;

namespace NewDesk.Services;

public static class WallpaperFocusModeService
{
    public const double DimmedOpacity = 0.25;

    public static void Enter(WallpaperEditorSession session, TextElementState element)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(element);
        session.FocusElementId = element.Id;
        session.SelectedElementId = element.Id;
    }

    public static void Exit(WallpaperEditorSession session)
    {
        ArgumentNullException.ThrowIfNull(session);
        session.FocusElementId = null;
    }

    public static bool CanInteract(WallpaperEditorSession? session, TextElementState element) =>
        session?.FocusElementId == null || session.FocusElementId == element.Id;

    public static double GetOpacity(WallpaperEditorSession? session, TextElementState element) =>
        CanInteract(session, element) ? 1 : DimmedOpacity;
}
