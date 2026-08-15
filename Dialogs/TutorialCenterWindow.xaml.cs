using System.Windows;
using System.Windows.Controls;
using NewDesk.Models.Tutorials;
using NewDesk.Models;
using NewDesk.Services;
using NewDesk.Services.Tutorials;

namespace NewDesk.Dialogs;

public partial class TutorialCenterWindow : Window
{
    private readonly TutorialCatalogService _catalog = new();
    private readonly TutorialProgressService _progress = new();

    public TutorialCenterWindow()
    {
        InitializeComponent();
        Loaded += (_, _) => Refresh();
        LocalizationService.LanguageChanged += LanguageChanged;
        Closed += (_, _) => LocalizationService.LanguageChanged -= LanguageChanged;
    }

    private void LanguageChanged(object? sender, EventArgs e) => Refresh();
    private void SearchTextBox_TextChanged(object sender, TextChangedEventArgs e) => Refresh();

    private void Refresh()
    {
        Dictionary<string, TutorialProgressState> progress = _progress.Load().ToDictionary(item => item.TutorialId);
        TutorialItemsControl.ItemsSource = _catalog.Search(SearchTextBox.Text).Select(definition =>
        {
            progress.TryGetValue(definition.Id, out TutorialProgressState? state);
            string status = state?.Status switch
            {
                TutorialProgressStatus.Completed => TutorialLocalizationService.Translate("tutorial.ui.completed"),
                TutorialProgressStatus.InProgress => TutorialLocalizationService.Translate("tutorial.ui.inProgress"),
                _ => TutorialLocalizationService.Translate("tutorial.ui.notStarted")
            };
            return new TutorialCard(definition, definition.Icon, TutorialLocalizationService.Translate(definition.TitleKey),
                TutorialLocalizationService.Translate(definition.DescriptionKey), string.Format(TutorialLocalizationService.Translate("tutorial.ui.steps"), definition.Steps.Count), status,
                state?.Status == TutorialProgressStatus.InProgress ? TutorialLocalizationService.Translate("tutorial.ui.continue") :
                state?.Status == TutorialProgressStatus.Completed ? TutorialLocalizationService.Translate("tutorial.ui.restart") : TutorialLocalizationService.Translate("tutorial.ui.start"));
        }).ToList();
        LocalizationService.LocalizeTree(this);
    }

    private void StartTutorial_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: TutorialDefinition tutorial }) return;
        MainWindow? main = Owner as MainWindow ?? Application.Current.MainWindow as MainWindow;
        if (main == null) return;
        AppSettings settings = SettingsService.LoadSettings();
        if (!settings.EnableDynamicInfo || !settings.EnableWallpaper)
        {
            var prerequisite = new ConfirmDialog(
                TutorialLocalizationService.Translate("tutorial.ui.prerequisiteTitle"),
                TutorialLocalizationService.Translate("tutorial.ui.prerequisiteBody"),
                isDanger: false,
                confirmText: TutorialLocalizationService.Translate("tutorial.ui.enableContinue"),
                cancelText: LocalizationService.Translate("取消")) { Owner = this };
            if (prerequisite.ShowDialog() != true) return;
            settings.EnableDynamicInfo = true;
            settings.EnableWallpaper = true;
            SettingsService.SaveSettings(settings);
            main.RefreshFeatureVisibility();
        }
        if (WallpaperService.LoadWallpapers().Count == 0)
        {
            var prerequisite = new ConfirmDialog(
                TutorialLocalizationService.Translate("tutorial.ui.wallpaperRequiredTitle"),
                TutorialLocalizationService.Translate("tutorial.ui.wallpaperRequiredBody"),
                isDanger: false,
                confirmText: TutorialLocalizationService.Translate("tutorial.ui.goCreateWallpaper"),
                cancelText: LocalizationService.Translate("取消")) { Owner = this };
            if (prerequisite.ShowDialog() == true)
            {
                Close();
                main.NavigateTo("Wallpaper");
            }
            return;
        }
        bool restart = _progress.Load().Any(item => item.TutorialId == tutorial.Id && item.Status == TutorialProgressStatus.Completed);
        Close();
        TutorialCoordinator.Current.Start(tutorial, main, restart);
    }

    private void PreviewTutorial_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: TutorialDefinition tutorial }) return;
        var preview = new TutorialStepsWindow(tutorial) { Owner = this };
        preview.ShowDialog();
    }

    private sealed record TutorialCard(TutorialDefinition Definition, string Icon, string Title, string Description, string StepText, string StatusText, string ActionText);
}
