using System.Windows;
using System.Windows.Controls;
using NewDesk.Models;

namespace NewDesk.Controls;

public sealed class WallpaperContentRequestedEventArgs(WallpaperWizardContentKind kind) : EventArgs
{
    public WallpaperWizardContentKind Kind { get; } = kind;
}

public sealed class WallpaperTemplateRequestedEventArgs(WallpaperQuickTemplate template) : EventArgs
{
    public WallpaperQuickTemplate Template { get; } = template;
}

public partial class WallpaperContentPicker : UserControl
{
    public event EventHandler<WallpaperContentRequestedEventArgs>? ContentRequested;
    public event EventHandler<WallpaperTemplateRequestedEventArgs>? TemplateRequested;

    public WallpaperContentPicker()
    {
        InitializeComponent();
    }

    private void ContentButton_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string tag } && Enum.TryParse(tag, out WallpaperWizardContentKind kind))
            ContentRequested?.Invoke(this, new WallpaperContentRequestedEventArgs(kind));
    }

    private void TemplateButton_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string tag } && Enum.TryParse(tag, out WallpaperQuickTemplate template))
            TemplateRequested?.Invoke(this, new WallpaperTemplateRequestedEventArgs(template));
    }
}
