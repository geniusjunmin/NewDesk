using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using NewDesk.Models;

namespace NewDesk.Controls;

public enum WallpaperLayerAction
{
    Edit,
    ToggleVisibility,
    ToggleLock,
    Duplicate,
    MoveUp,
    MoveDown,
    Delete
}

public sealed class WallpaperLayerActionEventArgs(TextElementState element, WallpaperLayerAction action) : EventArgs
{
    public TextElementState Element { get; } = element;
    public WallpaperLayerAction Action { get; } = action;
}

public partial class WallpaperLayerDrawer : UserControl
{
    public event EventHandler? CloseRequested;
    public event EventHandler<WallpaperLayerActionEventArgs>? ActionRequested;

    public WallpaperLayerDrawer()
    {
        InitializeComponent();
    }

    public void SetElements(IEnumerable<TextElementState> elements, Guid? selectedElementId)
    {
        List<WallpaperLayerItem> items = elements
            .OrderByDescending(element => element.ZIndex)
            .Select(element => new WallpaperLayerItem(
                element,
                GetDisplayName(element),
                element.IsVisible ? "👁" : "⊘",
                element.IsLocked ? "🔒" : "🔓",
                element.Id == selectedElementId))
            .ToList();
        LayerListBox.ItemsSource = items;
        EmptyState.Visibility = items.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void CloseButton_Click(object sender, RoutedEventArgs e) => CloseRequested?.Invoke(this, EventArgs.Empty);
    private void EditButton_Click(object sender, RoutedEventArgs e) => Raise(sender, WallpaperLayerAction.Edit);
    private void VisibilityButton_Click(object sender, RoutedEventArgs e) => Raise(sender, WallpaperLayerAction.ToggleVisibility);
    private void LockButton_Click(object sender, RoutedEventArgs e) => Raise(sender, WallpaperLayerAction.ToggleLock);

    private void MoreButton_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: TextElementState element } button) return;
        var menu = new ContextMenu { PlacementTarget = button };
        AddMenuItem(menu, "编辑", element, WallpaperLayerAction.Edit);
        AddMenuItem(menu, "复制", element, WallpaperLayerAction.Duplicate);
        menu.Items.Add(new Separator());
        AddMenuItem(menu, "上移一层", element, WallpaperLayerAction.MoveUp);
        AddMenuItem(menu, "下移一层", element, WallpaperLayerAction.MoveDown);
        AddMenuItem(menu, element.IsLocked ? "解锁" : "锁定", element, WallpaperLayerAction.ToggleLock);
        AddMenuItem(menu, element.IsVisible ? "隐藏" : "显示", element, WallpaperLayerAction.ToggleVisibility);
        menu.Items.Add(new Separator());
        AddMenuItem(menu, "删除", element, WallpaperLayerAction.Delete, enabled: !element.IsLocked);
        menu.IsOpen = true;
    }

    private void AddMenuItem(
        ContextMenu menu,
        string header,
        TextElementState element,
        WallpaperLayerAction action,
        bool enabled = true)
    {
        var item = new MenuItem { Header = header, IsEnabled = enabled };
        item.Click += (_, _) => ActionRequested?.Invoke(this, new WallpaperLayerActionEventArgs(element, action));
        menu.Items.Add(item);
    }

    private void Raise(object sender, WallpaperLayerAction action)
    {
        if (sender is Button { Tag: TextElementState element })
            ActionRequested?.Invoke(this, new WallpaperLayerActionEventArgs(element, action));
    }

    private static string GetDisplayName(TextElementState element) => element.DynamicType switch
    {
        "GregorianDate" => "日期",
        "LunarDate" => "农历",
        "DayOfWeek" => "星期",
        "DataSource" => string.IsNullOrWhiteSpace(element.Text) ? "动态信息" : FriendlyText(element.Text),
        "Api" => "旧版 API · " + FriendlyText(element.Text),
        _ => string.IsNullOrWhiteSpace(element.Text) ? "文字" : element.Text
    };

    private static string FriendlyText(string text) =>
        text.StartsWith('{') && text.EndsWith('}') ? text[1..^1] : text;

    private sealed record WallpaperLayerItem(
        TextElementState Element,
        string DisplayName,
        string VisibilityIcon,
        string LockIcon,
        bool IsSelected);
}
