using System.Windows;
using System.Windows.Controls;
using NewDesk.Models;
using NewDesk.Services.DynamicData;

namespace NewDesk.Controls;

public sealed class WallpaperSaveRequestedEventArgs(WallpaperSaveOptions options) : EventArgs
{
    public WallpaperSaveOptions Options { get; } = options;
}

public partial class WallpaperSavePanel : UserControl
{
    public event EventHandler<WallpaperSaveRequestedEventArgs>? SaveRequested;
    public event EventHandler? UndoDesktopRequested;

    public WallpaperSavePanel()
    {
        InitializeComponent();
        DynamicRefreshIntervalComboBox.SelectedIndex = 2;
        RotationIntervalComboBox.SelectedIndex = 1;
        RotationModeComboBox.SelectedIndex = 0;
    }

    public void SetState(WallpaperState wallpaper, AppSettings settings, bool canUndoDesktop)
    {
        if (!WallpaperNameTextBox.IsKeyboardFocusWithin) WallpaperNameTextBox.Text = wallpaper.Name;
        bool hasDynamicContent = WallpaperDynamicRefreshPolicy.HasDynamicContent(wallpaper);
        DynamicRefreshCard.Visibility = hasDynamicContent ? Visibility.Visible : Visibility.Collapsed;
        EnableDynamicRefreshCheckBox.IsChecked = hasDynamicContent && wallpaper.RefreshIntervalMinutes > 0;
        DynamicRefreshOptionsPanel.Visibility = EnableDynamicRefreshCheckBox.IsChecked == true
            ? Visibility.Visible
            : Visibility.Collapsed;
        SelectTag(
            DynamicRefreshIntervalComboBox,
            (wallpaper.RefreshIntervalMinutes > 0
                ? wallpaper.RefreshIntervalMinutes
                : WallpaperDynamicRefreshPolicy.DefaultRefreshIntervalMinutes).ToString());
        EnableRotationCheckBox.IsChecked = settings.IsWallpaperRotationEnabled;
        RotationOptionsPanel.Visibility = settings.IsWallpaperRotationEnabled ? Visibility.Visible : Visibility.Collapsed;
        SelectTag(RotationIntervalComboBox, settings.WallpaperRotationIntervalMinutes.ToString());
        SelectTag(RotationModeComboBox, settings.WallpaperRotationMode.ToString());
        ApplyStatusCard.Visibility = canUndoDesktop ? Visibility.Visible : Visibility.Collapsed;
    }

    private static void SelectTag(ComboBox comboBox, string tag)
    {
        ComboBoxItem? match = comboBox.Items.OfType<ComboBoxItem>()
            .FirstOrDefault(item => string.Equals(item.Tag?.ToString(), tag, StringComparison.OrdinalIgnoreCase));
        if (match != null) comboBox.SelectedItem = match;
    }

    private void RotationCheckBox_Click(object sender, RoutedEventArgs e) =>
        RotationOptionsPanel.Visibility = EnableRotationCheckBox.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;

    private void DynamicRefreshCheckBox_Click(object sender, RoutedEventArgs e) =>
        DynamicRefreshOptionsPanel.Visibility = EnableDynamicRefreshCheckBox.IsChecked == true
            ? Visibility.Visible
            : Visibility.Collapsed;

    private void SaveApplyButton_Click(object sender, RoutedEventArgs e) => RequestSave(apply: true);
    private void SaveOnlyButton_Click(object sender, RoutedEventArgs e) => RequestSave(apply: false);
    private void UndoDesktopButton_Click(object sender, RoutedEventArgs e) => UndoDesktopRequested?.Invoke(this, EventArgs.Empty);

    private void RequestSave(bool apply)
    {
        int interval = int.TryParse((RotationIntervalComboBox.SelectedItem as ComboBoxItem)?.Tag?.ToString(), out int minutes)
            ? minutes : 30;
        _ = Enum.TryParse((RotationModeComboBox.SelectedItem as ComboBoxItem)?.Tag?.ToString(), out WallpaperRotationMode mode);
        int refreshInterval = EnableDynamicRefreshCheckBox.IsChecked == true &&
                              int.TryParse((DynamicRefreshIntervalComboBox.SelectedItem as ComboBoxItem)?.Tag?.ToString(), out int refreshMinutes)
            ? refreshMinutes
            : 0;
        SaveRequested?.Invoke(this, new WallpaperSaveRequestedEventArgs(new WallpaperSaveOptions(
            WallpaperNameTextBox.Text.Trim(), apply, EnableRotationCheckBox.IsChecked == true, interval, mode, refreshInterval)));
    }
}
