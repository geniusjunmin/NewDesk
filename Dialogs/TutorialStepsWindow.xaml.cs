using System.Windows;
using NewDesk.Models.Tutorials;
using NewDesk.Services;
using NewDesk.Services.Tutorials;

namespace NewDesk.Dialogs;

public partial class TutorialStepsWindow : Window
{
    private readonly TutorialDefinition _tutorial;
    public TutorialStepsWindow(TutorialDefinition tutorial)
    {
        _tutorial = tutorial;
        InitializeComponent();
        Loaded += (_, _) => Refresh();
        LocalizationService.LanguageChanged += LanguageChanged;
        Closed += (_, _) => LocalizationService.LanguageChanged -= LanguageChanged;
    }
    private void LanguageChanged(object? sender, EventArgs e) => Refresh();
    private void Refresh()
    {
        TitleText.Text = TutorialLocalizationService.Translate(_tutorial.TitleKey);
        DescriptionText.Text = TutorialLocalizationService.Translate(_tutorial.DescriptionKey);
        StepsList.ItemsSource = _tutorial.Steps.Select((step, index) => new { Title = $"{index + 1}. {TutorialLocalizationService.Translate(step.TitleKey)}", Body = TutorialLocalizationService.Translate(step.BodyKey) }).ToList();
        LocalizationService.LocalizeTree(this);
    }
}
