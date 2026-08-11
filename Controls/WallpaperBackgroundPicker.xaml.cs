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

public partial class WallpaperBackgroundPicker : UserControl
{
    public event EventHandler<WallpaperBackgroundActionEventArgs>? ActionRequested;
    public event EventHandler<WallpaperRecentWallpaperEventArgs>? RecentWallpaperRequested;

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

    private void ImageButton_Click(object sender, RoutedEventArgs e) => Request(WallpaperBackgroundPickerAction.Image);
    private void SolidButton_Click(object sender, RoutedEventArgs e) => Request(WallpaperBackgroundPickerAction.Solid);
    private void GradientButton_Click(object sender, RoutedEventArgs e) => Request(WallpaperBackgroundPickerAction.Gradient);
    private void AnalyzeButton_Click(object sender, RoutedEventArgs e) => Request(WallpaperBackgroundPickerAction.Analyze);
    private void AiDesignButton_Click(object sender, RoutedEventArgs e) => Request(WallpaperBackgroundPickerAction.AiDesign);

    private void RecentButton_Click(object sender, RoutedEventArgs e)
    {
        if (RecentWallpaperComboBox.SelectedItem is WallpaperState wallpaper)
            RecentWallpaperRequested?.Invoke(this, new WallpaperRecentWallpaperEventArgs(wallpaper));
    }

    private void Request(WallpaperBackgroundPickerAction action) =>
        ActionRequested?.Invoke(this, new WallpaperBackgroundActionEventArgs(action));
}
