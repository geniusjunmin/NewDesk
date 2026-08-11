using System.Windows;
using System.Windows.Controls;
using NewDesk.Models;

namespace NewDesk.Controls;

public enum WallpaperQuickPosition
{
    TopLeft,
    TopCenter,
    TopRight,
    BottomLeft,
    BottomCenter,
    BottomRight
}

public sealed class WallpaperQuickPositionEventArgs(WallpaperQuickPosition position) : EventArgs
{
    public WallpaperQuickPosition Position { get; } = position;
}

public sealed class WallpaperQuickSizeEventArgs(double size) : EventArgs
{
    public double Size { get; } = size;
}

public sealed class WallpaperQuickColorEventArgs(string color) : EventArgs
{
    public string Color { get; } = color;
}

public partial class WallpaperQuickStylePanel : UserControl
{
    private bool _updating;
    public event EventHandler? ContinueAddingRequested;
    public event EventHandler? MoreStylesRequested;
    public event EventHandler<WallpaperQuickPositionEventArgs>? PositionRequested;
    public event EventHandler<WallpaperQuickSizeEventArgs>? SizeRequested;
    public event EventHandler<WallpaperQuickColorEventArgs>? ColorRequested;

    public WallpaperQuickStylePanel()
    {
        InitializeComponent();
    }

    public void SetElement(TextElementState element)
    {
        _updating = true;
        ElementTitleText.Text = $"已添加：{GetElementName(element)}";
        SizeSlider.Value = Math.Clamp(element.FontSize, SizeSlider.Minimum, SizeSlider.Maximum);
        SizeValueText.Text = Math.Round(element.FontSize).ToString();
        _updating = false;
    }

    private static string GetElementName(TextElementState element) => element.DynamicType switch
    {
        "GregorianDate" => "公历日期", "LunarDate" => "农历日期", "DayOfWeek" => "星期",
        "DataSource" => "动态信息", _ => "自定义文字"
    };

    private void ContinueAddingButton_Click(object sender, RoutedEventArgs e) => ContinueAddingRequested?.Invoke(this, EventArgs.Empty);
    private void MoreStylesButton_Click(object sender, RoutedEventArgs e) => MoreStylesRequested?.Invoke(this, EventArgs.Empty);

    private void PositionButton_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string tag } && Enum.TryParse(tag, out WallpaperQuickPosition position))
            PositionRequested?.Invoke(this, new WallpaperQuickPositionEventArgs(position));
    }

    private void SizeSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_updating || SizeValueText == null) return;
        double size = Math.Round(e.NewValue);
        SizeValueText.Text = size.ToString();
        SizeRequested?.Invoke(this, new WallpaperQuickSizeEventArgs(size));
    }

    private void ColorButton_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string color })
            ColorRequested?.Invoke(this, new WallpaperQuickColorEventArgs(color));
    }
}
