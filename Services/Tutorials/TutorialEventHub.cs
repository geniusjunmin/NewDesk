using NewDesk.Models.Tutorials;

namespace NewDesk.Services.Tutorials;

public sealed record TutorialSemanticEvent(
    string Name,
    IReadOnlyDictionary<string, string>? Metadata = null);

public static class TutorialEvents
{
    public const string DynamicAddDialogOpened = "dynamic.add-dialog.opened";
    public const string DynamicWebSelectionChosen = "dynamic.web-selection.chosen";
    public const string WebNavigationCompleted = "web-picker.navigation.completed";
    public const string WebSelectionStarted = "web-picker.selection.started";
    public const string WebElementSelected = "web-picker.element.selected";
    public const string WebDiscoveryCompleted = "web-picker.discovery.completed";
    public const string WebContinue = "web-picker.continue";
    public const string ReviewFormatChanged = "dynamic-review.format.changed";
    public const string ReviewPrefixChanged = "dynamic-review.prefix.changed";
    public const string ReviewRefreshChanged = "dynamic-review.refresh.changed";
    public const string ReviewSaved = "dynamic-review.saved";
    public const string ReviewSavedAndDesktop = "dynamic-review.saved-and-desktop";
    public const string DynamicSourceSaved = "dynamic.source.saved";
    public const string DynamicAddedToWallpaper = "dynamic.add-to-wallpaper.success";
    public const string WallpaperEditorOpened = "wallpaper.editor.opened";
    public const string WallpaperSaved = "wallpaper.saved";
    public const string WallpaperApplied = "wallpaper.applied";

    public static IReadOnlySet<string> All { get; } = new HashSet<string>(StringComparer.Ordinal)
    {
        DynamicAddDialogOpened, DynamicWebSelectionChosen, WebNavigationCompleted,
        WebSelectionStarted, WebElementSelected, WebDiscoveryCompleted, WebContinue,
        ReviewFormatChanged, ReviewPrefixChanged, ReviewRefreshChanged, ReviewSaved,
        ReviewSavedAndDesktop, DynamicSourceSaved, DynamicAddedToWallpaper,
        WallpaperEditorOpened, WallpaperSaved, WallpaperApplied
    };
}

public static class TutorialEventHub
{
    public static event EventHandler<TutorialSemanticEvent>? Published;

    public static void Publish(string name, IReadOnlyDictionary<string, string>? metadata = null)
    {
        if (!TutorialEvents.All.Contains(name)) return;
        Published?.Invoke(null, new TutorialSemanticEvent(name, Sanitize(metadata)));
    }

    private static IReadOnlyDictionary<string, string>? Sanitize(IReadOnlyDictionary<string, string>? metadata)
    {
        if (metadata == null) return null;
        string[] forbidden = ["password", "username", "clipboard", "authorization", "cookie", "secret", "selectedtext", "html"];
        return metadata
            .Where(pair => !forbidden.Any(word => pair.Key.Contains(word, StringComparison.OrdinalIgnoreCase)))
            .ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.Ordinal);
    }
}
