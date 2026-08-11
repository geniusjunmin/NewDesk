using NewDesk.Models;

namespace NewDesk.Services;

public static class WallpaperWizardVisibilityPolicy
{
    public static bool ShowRotation(WallpaperWizardStep step) => step == WallpaperWizardStep.Save;
}
