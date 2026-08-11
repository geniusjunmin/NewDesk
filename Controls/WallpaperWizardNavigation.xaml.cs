using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using NewDesk.Models;
using NewDesk.Services;

namespace NewDesk.Controls;

public sealed class WallpaperWizardStepRequestedEventArgs(WallpaperWizardStep step) : EventArgs
{
    public WallpaperWizardStep Step { get; } = step;
}

public partial class WallpaperWizardNavigation : UserControl
{
    public event EventHandler<WallpaperWizardStepRequestedEventArgs>? StepRequested;

    public WallpaperWizardNavigation()
    {
        InitializeComponent();
    }

    public void UpdateState(WallpaperEditorSession session)
    {
        UpdateButton(BackgroundButton, BackgroundStatus, WallpaperWizardStep.Background, session);
        UpdateButton(ContentButton, ContentStatus, WallpaperWizardStep.Content, session);
        UpdateButton(StyleButton, StyleStatus, WallpaperWizardStep.Style, session);
        UpdateButton(ReviewButton, ReviewStatus, WallpaperWizardStep.Review, session);
        UpdateButton(SaveStepButton, SaveStatus, WallpaperWizardStep.Save, session);
        int completed = Enum.GetValues<WallpaperWizardStep>().Count(step => IsVisuallyComplete(step, session));
        ProgressText.Text = $"{completed} / 5 步骤完成";
        WizardProgressBar.Value = completed;
    }

    private static void UpdateButton(
        Button button,
        TextBlock status,
        WallpaperWizardStep step,
        WallpaperEditorSession session)
    {
        bool selected = session.WizardStep == step;
        bool complete = IsVisuallyComplete(step, session);
        button.Background = selected
            ? Application.Current.TryFindResource("PrimaryBrush") as Brush
            : Application.Current.TryFindResource("SurfaceBackground") as Brush;
        button.Foreground = selected ? Brushes.White : Application.Current.TryFindResource("TextPrimary") as Brush;
        status.Text = complete ? "✓" : ((int)step + 1).ToString();
        status.Foreground = complete && !selected
            ? Application.Current.TryFindResource("SuccessBrush") as Brush
            : button.Foreground;
    }

    private static bool IsVisuallyComplete(WallpaperWizardStep step, WallpaperEditorSession session) =>
        session.IsStepComplete(step) &&
        (step is WallpaperWizardStep.Background or WallpaperWizardStep.Content or WallpaperWizardStep.Save ||
         step < session.WizardStep);

    private void StepButton_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string tag } && Enum.TryParse(tag, out WallpaperWizardStep step))
            StepRequested?.Invoke(this, new WallpaperWizardStepRequestedEventArgs(step));
    }
}
