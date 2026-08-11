namespace NewDesk.Models;

public enum WallpaperWizardSuggestionAction
{
    None,
    AddDate,
    AddDynamicData,
    UseDarkText,
    RepairDynamicData,
    ReviewLayout
}

public sealed record WallpaperWizardSuggestion(
    string Message,
    string ActionLabel,
    WallpaperWizardSuggestionAction Action);

public enum WallpaperQuickTemplate { Minimal, Office, Information }
