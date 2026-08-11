using System.Windows;
using System.Windows.Controls;
using NewDesk.Models;

namespace NewDesk.Controls;

public enum WallpaperBackgroundPickerAction
{
    Image,
    Solid,
    Gradient,
    Analyze,
    AiDesign
}

public sealed class WallpaperBackgroundActionEventArgs(WallpaperBackgroundPickerAction action) : EventArgs
{
    public WallpaperBackgroundPickerAction Action { get; } = action;
}

public sealed class WallpaperRecentWallpaperEventArgs(WallpaperState wallpaper) : EventArgs
{
    public WallpaperState Wallpaper { get; } = wallpaper;
}

public sealed class WallpaperImageFitModeEventArgs(WallpaperImageFitMode mode) : EventArgs
{
    public WallpaperImageFitMode Mode { get; } = mode;
}

public partial class WallpaperBackgroundPicker : UserControl
{
    public event EventHandler<WallpaperBackgroundActionEventArgs>? ActionRequested;
    public event EventHandler<WallpaperRecentWallpaperEventArgs>? RecentWallpaperRequested;
    public event EventHandler<WallpaperImageFitModeEventArgs>? FitModeRequested;
    private bool _updatingFitMode;

    public WallpaperBackgroundPicker()
    {
        InitializeComponent();
    }

    public void SetRecentWallpapers(IEnumerable<WallpaperState> wallpapers)
    {
        RecentWallpaperComboBox.ItemsSource = wallpapers.ToList();
        if (RecentWallpaperComboBox.Items.Count > 0) RecentWallpaperComboBox.SelectedIndex = 0;
    }

    public void SetAnalysisHint(string text) => AnalysisHintText.Text = text;

    public void SetFitMode(WallpaperImageFitMode mode, bool show = true)
    {
        _updatingFitMode = true;
        FitModeSection.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
        CoverRadioButton.IsChecked = mode == WallpaperImageFitMode.Cover;
        ContainRadioButton.IsChecked = mode == WallpaperImageFitMode.Contain;
        FitModeHintText.Text = mode == WallpaperImageFitMode.Cover
            ? "图片将自动裁剪以适合屏幕。"
            : "图片会完整显示，空白区域使用背景色填充。";
        _updatingFitMode = false;
    }

    private void ImageButton_Click(object sender, RoutedEventArgs e) => Request(WallpaperBackgroundPickerAction.Image);
    private void SolidButton_Click(object sender, RoutedEventArgs e) => Request(WallpaperBackgroundPickerAction.Solid);
    private void GradientButton_Click(object sender, RoutedEventArgs e) => Request(WallpaperBackgroundPickerAction.Gradient);
    private void AnalyzeButton_Click(object sender, RoutedEventArgs e) => Request(WallpaperBackgroundPickerAction.Analyze);
    private void AiDesignButton_Click(object sender, RoutedEventArgs e) => Request(WallpaperBackgroundPickerAction.AiDesign);

    private void FitModeRadio_Checked(object sender, RoutedEventArgs e)
    {
        if (_updatingFitMode || CoverRadioButton == null || ContainRadioButton == null) return;
        WallpaperImageFitMode mode = ContainRadioButton.IsChecked == true
            ? WallpaperImageFitMode.Contain
            : WallpaperImageFitMode.Cover;
        FitModeHintText.Text = mode == WallpaperImageFitMode.Cover
            ? "图片将自动裁剪以适合屏幕。"
            : "图片会完整显示，空白区域使用背景色填充。";
        FitModeRequested?.Invoke(this, new WallpaperImageFitModeEventArgs(mode));
    }

    private void RecentButton_Click(object sender, RoutedEventArgs e)
    {
        if (RecentWallpaperComboBox.SelectedItem is WallpaperState wallpaper)
            RecentWallpaperRequested?.Invoke(this, new WallpaperRecentWallpaperEventArgs(wallpaper));
    }

    private void Request(WallpaperBackgroundPickerAction action) =>
        ActionRequested?.Invoke(this, new WallpaperBackgroundActionEventArgs(action));
}
