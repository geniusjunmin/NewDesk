using System.Windows;
using System.Windows.Controls;
using NewDesk.Models;

namespace NewDesk.Controls;

public sealed class WallpaperSuggestionActionEventArgs(WallpaperWizardSuggestionAction action) : EventArgs
{
    public WallpaperWizardSuggestionAction Action { get; } = action;
}

public partial class WallpaperWizardSuggestionCard : UserControl
{
    private WallpaperWizardSuggestionAction _action;
    public event EventHandler<WallpaperSuggestionActionEventArgs>? ActionRequested;

    public WallpaperWizardSuggestionCard() => InitializeComponent();

    public void SetSuggestion(WallpaperWizardSuggestion suggestion)
    {
        SuggestionText.Text = suggestion.Message;
        ActionButton.Content = suggestion.ActionLabel;
        ActionButton.Visibility = suggestion.Action == WallpaperWizardSuggestionAction.None
            ? Visibility.Collapsed : Visibility.Visible;
        _action = suggestion.Action;
    }

    private void ActionButton_Click(object sender, RoutedEventArgs e) =>
        ActionRequested?.Invoke(this, new WallpaperSuggestionActionEventArgs(_action));
}
