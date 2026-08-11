using System.Windows;
using System.Windows.Controls;
using NewDesk.Models;

namespace NewDesk.Controls;

public sealed class WallpaperContentRequestedEventArgs(WallpaperWizardContentKind kind) : EventArgs
{
    public WallpaperWizardContentKind Kind { get; } = kind;
}

public partial class WallpaperContentPicker : UserControl
{
    public event EventHandler<WallpaperContentRequestedEventArgs>? ContentRequested;

    public WallpaperContentPicker()
    {
        InitializeComponent();
    }

    private void ContentButton_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string tag } && Enum.TryParse(tag, out WallpaperWizardContentKind kind))
            ContentRequested?.Invoke(this, new WallpaperContentRequestedEventArgs(kind));
    }
}
