using System.Windows;
using System.Windows.Controls;
using NewDesk.Models.Tutorials;
using NewDesk.Services;
using NewDesk.Services.Tutorials;

namespace NewDesk.Controls;

public partial class TutorialCoachmark : UserControl
{
    public event EventHandler? NextRequested;
    public event EventHandler? BackRequested;
    public event EventHandler? SkipRequested;
    public event EventHandler? ExitRequested;
    public event EventHandler? RetryRequested;

    public TutorialCoachmark()
    {
        InitializeComponent();
    }

    public void ShowStep(TutorialStepDefinition step, int index, int count)
    {
        ProgressText.Text = string.Format(TutorialLocalizationService.Translate("tutorial.ui.progress"), index + 1, count);
        StepProgress.Value = count == 0 ? 0 : (double)(index + 1) / count;
        TitleText.Text = TutorialLocalizationService.Translate(step.TitleKey);
        BodyText.Text = TutorialLocalizationService.Translate(step.BodyKey);
        BackButton.Visibility = index > 0 ? Visibility.Visible : Visibility.Collapsed;
        SkipButton.Visibility = step.AllowSkip ? Visibility.Visible : Visibility.Collapsed;
        NextButton.Visibility = step.CompletionMode == TutorialCompletionMode.ManualNext ? Visibility.Visible : Visibility.Collapsed;
        WaitingText.Visibility = NextButton.Visibility == Visibility.Visible ? Visibility.Collapsed : Visibility.Visible;
        ErrorBorder.Visibility = Visibility.Collapsed;
        FlowDirection = TutorialLocalizationService.Translate("tutorial.ui.flow") == "RTL" ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;
        LocalizationService.LocalizeTree(this);
    }

    public void ShowTargetError()
    {
        ErrorText.Text = TutorialLocalizationService.Translate("tutorial.ui.targetMissing");
        ErrorBorder.Visibility = Visibility.Visible;
    }

    private void Next_Click(object sender, RoutedEventArgs e) => NextRequested?.Invoke(this, EventArgs.Empty);
    private void Back_Click(object sender, RoutedEventArgs e) => BackRequested?.Invoke(this, EventArgs.Empty);
    private void Skip_Click(object sender, RoutedEventArgs e) => SkipRequested?.Invoke(this, EventArgs.Empty);
    private void Exit_Click(object sender, RoutedEventArgs e) => ExitRequested?.Invoke(this, EventArgs.Empty);
    private void Retry_Click(object sender, RoutedEventArgs e) => RetryRequested?.Invoke(this, EventArgs.Empty);
}
