using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using NewDesk.Models;
using NewDesk.Models.DynamicData;

namespace NewDesk.Controls;

public enum WallpaperElementStyleAction
{
    FontFamily,
    FontSize,
    Color,
    Bold,
    Italic,
    Underline,
    Alignment,
    Position,
    EffectPreset,
    Shadow,
    Stroke,
    Background,
    Coordinates,
    ZIndex,
    Lock,
    Visible
}

public enum WallpaperPositionPreset
{
    TopLeft, TopCenter, TopRight,
    CenterLeft, Center, CenterRight,
    BottomLeft, BottomCenter, BottomRight
}

public enum WallpaperEffectPreset { None, Clear, SoftShadow, InfoCard }

public sealed class WallpaperElementStyleRequestEventArgs(
    WallpaperElementStyleAction action,
    object? value) : EventArgs
{
    public WallpaperElementStyleAction Action { get; } = action;
    public object? Value { get; } = value;
}

public partial class WallpaperElementContextPanel : UserControl
{
    private bool _updating;
    public event EventHandler<WallpaperElementStyleRequestEventArgs>? StyleRequested;
    public event EventHandler? DoneFocusRequested;
    public event EventHandler? AiOptimizeRequested;
    public event EventHandler? ChangeDynamicRequested;
    public event EventHandler? DeleteRequested;

    public WallpaperElementContextPanel() => InitializeComponent();

    public void SetFontFamilies(IEnumerable<string> fontFamilies)
    {
        FontFamilyCombo.ItemsSource = fontFamilies.ToList();
    }

    public void SetElement(
        TextElementState? element,
        DynamicDataSource? source,
        bool focused)
    {
        _updating = true;
        EmptyPanel.Visibility = element == null ? Visibility.Visible : Visibility.Collapsed;
        EditorPanel.Visibility = element == null ? Visibility.Collapsed : Visibility.Visible;
        FocusBanner.Visibility = focused ? Visibility.Visible : Visibility.Collapsed;
        if (element == null)
        {
            _updating = false;
            return;
        }

        string name = ElementName(element);
        PanelTitleText.Text = $"调整“{name}”";
        FocusElementText.Text = name;
        FontFamilyCombo.SelectedItem = element.FontFamily;
        FontSizeSlider.Value = Math.Clamp(element.FontSize, FontSizeSlider.Minimum, FontSizeSlider.Maximum);
        FontSizeValueText.Text = Math.Round(element.FontSize).ToString();
        BoldToggle.IsChecked = element.Bold;
        ItalicToggle.IsChecked = element.Italic;
        UnderlineToggle.IsChecked = element.Underline;
        ShadowToggle.IsChecked = element.ShadowEnabled;
        StrokeToggle.IsChecked = element.StrokeEnabled;
        BackgroundToggle.IsChecked = element.BackgroundEnabled;
        PositionXText.Text = Math.Round(element.X).ToString();
        PositionYText.Text = Math.Round(element.Y).ToString();
        ZIndexText.Text = element.ZIndex.ToString();
        LockToggle.IsChecked = element.IsLocked;
        VisibleToggle.IsChecked = element.IsVisible;

        bool dynamic = element.DynamicType == "DataSource" || !string.IsNullOrWhiteSpace(element.DataSourceId);
        DynamicStatusCard.Visibility = dynamic ? Visibility.Visible : Visibility.Collapsed;
        if (dynamic)
        {
            DynamicNameText.Text = source?.Name ?? "动态信息需要重新配置";
            DynamicValueText.Text = "当前：" + (source?.LastCachedValue ?? "等待首次刷新");
            DynamicHealthText.Text = source?.Health switch
            {
                DynamicDataSourceHealth.Healthy => "● 正常",
                DynamicDataSourceHealth.Degraded => "● 暂时不稳定",
                DynamicDataSourceHealth.Broken => "● 无法获取",
                DynamicDataSourceHealth.NeedsLogin => "● 需要登录",
                _ => "● 等待检查"
            };
        }
        _updating = false;
    }

    private static string ElementName(TextElementState element) => element.DynamicType switch
    {
        "GregorianDate" => "日期", "LunarDate" => "农历", "DayOfWeek" => "星期",
        "DataSource" => "动态信息", _ => string.IsNullOrWhiteSpace(element.Text) ? "文字" : element.Text
    };

    private void Emit(WallpaperElementStyleAction action, object? value) =>
        StyleRequested?.Invoke(this, new WallpaperElementStyleRequestEventArgs(action, value));

    private void FontFamilyCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!_updating && FontFamilyCombo.SelectedItem is string font) Emit(WallpaperElementStyleAction.FontFamily, font);
    }

    private void FontSizeSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_updating || FontSizeValueText == null) return;
        double value = Math.Round(e.NewValue);
        FontSizeValueText.Text = value.ToString();
        Emit(WallpaperElementStyleAction.FontSize, value);
    }

    private void ColorButton_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string color }) Emit(WallpaperElementStyleAction.Color, color);
    }

    private void FormatToggle_Click(object sender, RoutedEventArgs e)
    {
        if (_updating || sender is not ToggleButton { Tag: string tag } toggle) return;
        if (Enum.TryParse(tag, out WallpaperElementStyleAction action)) Emit(action, toggle.IsChecked == true);
    }

    private void AlignmentButton_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string alignment }) Emit(WallpaperElementStyleAction.Alignment, alignment);
    }

    private void PositionButton_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string tag } && Enum.TryParse(tag, out WallpaperPositionPreset preset))
            Emit(WallpaperElementStyleAction.Position, preset);
    }

    private void EffectPresetButton_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string tag } && Enum.TryParse(tag, out WallpaperEffectPreset preset))
            Emit(WallpaperElementStyleAction.EffectPreset, preset);
    }

    private void EffectToggle_Click(object sender, RoutedEventArgs e)
    {
        if (_updating || sender is not CheckBox { Tag: string tag } toggle) return;
        if (Enum.TryParse(tag, out WallpaperElementStyleAction action)) Emit(action, toggle.IsChecked == true);
    }

    private void PositionText_LostFocus(object sender, RoutedEventArgs e)
    {
        if (_updating || !double.TryParse(PositionXText.Text, out double x) || !double.TryParse(PositionYText.Text, out double y)) return;
        Emit(WallpaperElementStyleAction.Coordinates, (x, y));
    }

    private void ZIndexText_LostFocus(object sender, RoutedEventArgs e)
    {
        if (!_updating && int.TryParse(ZIndexText.Text, out int zIndex)) Emit(WallpaperElementStyleAction.ZIndex, zIndex);
    }

    private void StateToggle_Click(object sender, RoutedEventArgs e)
    {
        if (_updating || sender is not CheckBox { Tag: string tag } toggle) return;
        if (Enum.TryParse(tag, out WallpaperElementStyleAction action)) Emit(action, toggle.IsChecked == true);
    }

    private void DoneFocusButton_Click(object sender, RoutedEventArgs e) => DoneFocusRequested?.Invoke(this, EventArgs.Empty);
    private void AiOptimizeButton_Click(object sender, RoutedEventArgs e) => AiOptimizeRequested?.Invoke(this, EventArgs.Empty);
    private void ChangeDynamicButton_Click(object sender, RoutedEventArgs e) => ChangeDynamicRequested?.Invoke(this, EventArgs.Empty);
    private void DeleteButton_Click(object sender, RoutedEventArgs e) => DeleteRequested?.Invoke(this, EventArgs.Empty);
}
