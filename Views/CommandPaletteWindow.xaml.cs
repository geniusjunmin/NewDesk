using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using NewDesk.Services;

namespace NewDesk.Views;

public class PaletteCommandItem
{
    public string Title { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public string ShortcutKey { get; set; } = string.Empty;
    public Action Action { get; set; } = () => { };
}

public partial class CommandPaletteWindow : Window
{
    private List<PaletteCommandItem> _allCommands = new();

    public CommandPaletteWindow(MainWindow mainWindow)
    {
        InitializeComponent();
        Owner = mainWindow;

        InitCommands(mainWindow);
        LocalizationService.LanguageChanged += LocalizationService_LanguageChanged;
        Closed += (_, _) => LocalizationService.LanguageChanged -= LocalizationService_LanguageChanged;
        Loaded += (_, _) =>
        {
            FilterCommands("");
            Dispatcher.BeginInvoke(() =>
            {
                Activate();
                SearchTextBox.Focus();
                Keyboard.Focus(SearchTextBox);
            }, DispatcherPriority.Input);
        };
    }

    private void LocalizationService_LanguageChanged(object? sender, EventArgs e)
    {
        if (Owner is not MainWindow mainWindow) return;
        InitCommands(mainWindow);
        FilterCommands(SearchTextBox.Text);
    }

    private void InitCommands(MainWindow mainWindow)
    {
        _allCommands = new List<PaletteCommandItem>
        {
            new PaletteCommandItem { Title = LocalizationService.Translate("🏠 导航至 首页概览"), Description = LocalizationService.Translate("切换至 Dashboard 仪表盘视图"), ShortcutKey = "Alt+1", Action = () => Navigate(mainWindow, "Home") },
            new PaletteCommandItem { Title = LocalizationService.Translate("🔑 导航至 密码管理"), Description = LocalizationService.Translate("查看与搜索本地密码库"), ShortcutKey = "Alt+2", Action = () => Navigate(mainWindow, "Passwords") },
            new PaletteCommandItem { Title = LocalizationService.Translate("🔔 导航至 提醒事项"), Description = LocalizationService.Translate("查看农历/公历提醒列表"), ShortcutKey = "Alt+3", Action = () => Navigate(mainWindow, "Reminders") },
            new PaletteCommandItem { Title = LocalizationService.Translate("🖼 导航至 桌面壁纸"), Description = LocalizationService.Translate("打开壁纸库与三栏式壁纸编辑器"), ShortcutKey = "Alt+4", Action = () => Navigate(mainWindow, "Wallpaper") },
            new PaletteCommandItem { Title = LocalizationService.Translate("⚙ 导航至 系统设置"), Description = LocalizationService.Translate("管理配置文件、快捷键与主题外观"), ShortcutKey = "Alt+6", Action = () => Navigate(mainWindow, "Settings") },
            new PaletteCommandItem { Title = LocalizationService.Translate("🔒 锁定密码库"), Description = LocalizationService.Translate("立即清空内存中的主密码并恢复锁定状态"), ShortcutKey = "Ctrl+L", Action = mainWindow.LockVault },
            new PaletteCommandItem { Title = LocalizationService.Translate("🖼 轮播下一张桌面壁纸"), Description = LocalizationService.Translate("触发 1 次桌面壁纸轮播"), ShortcutKey = "Ctrl+W", Action = () => _ = Services.WallpaperService.RotateNextAsync() }
        };
    }

    private static void Navigate(MainWindow mainWindow, string target)
    {
        mainWindow.ShowWindow();
        mainWindow.NavigateTo(target);
    }

    private void FilterCommands(string query)
    {
        List<PaletteCommandItem> filtered = FindMatches(_allCommands, query);

        CommandsListBox.ItemsSource = filtered;
        CommandsListBox.SelectedIndex = CommandsListBox.Items.Count > 0 ? 0 : -1;
    }

    internal static List<PaletteCommandItem> FindMatches(IEnumerable<PaletteCommandItem> commands, string query)
    {
        string normalizedQuery = query.Trim();
        if (normalizedQuery.Length == 0) return commands.ToList();

        return commands.Where(command =>
                command.Title.Contains(normalizedQuery, StringComparison.CurrentCultureIgnoreCase) ||
                command.Description.Contains(normalizedQuery, StringComparison.CurrentCultureIgnoreCase) ||
                command.ShortcutKey.Contains(normalizedQuery, StringComparison.OrdinalIgnoreCase))
            .ToList();
    }

    private void SearchTextBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        FilterCommands(SearchTextBox.Text);
    }

    private void Window_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape ||
            (e.Key == Key.K && Keyboard.Modifiers.HasFlag(ModifierKeys.Control)))
        {
            Close();
            e.Handled = true;
        }
        else if (e.Key == Key.Down)
        {
            MoveSelection(1);
            e.Handled = true;
        }
        else if (e.Key == Key.Up)
        {
            MoveSelection(-1);
            e.Handled = true;
        }
        else if (e.Key == Key.Enter)
        {
            ExecuteSelectedCommand();
            e.Handled = true;
        }
    }

    private void MoveSelection(int offset)
    {
        if (CommandsListBox.Items.Count == 0) return;
        int current = Math.Max(0, CommandsListBox.SelectedIndex);
        CommandsListBox.SelectedIndex = (current + offset + CommandsListBox.Items.Count) % CommandsListBox.Items.Count;
        CommandsListBox.ScrollIntoView(CommandsListBox.SelectedItem);
    }

    private void CommandsListBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (CommandsListBox.SelectedItem != null)
            CommandsListBox.ScrollIntoView(CommandsListBox.SelectedItem);
    }

    private void CommandsListBox_PreviewMouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (ItemsControl.ContainerFromElement(CommandsListBox, e.OriginalSource as DependencyObject) is not ListBoxItem item)
            return;

        item.IsSelected = true;
        ExecuteSelectedCommand();
        e.Handled = true;
    }

    private void ExecuteSelectedCommand()
    {
        if (CommandsListBox.SelectedItem is PaletteCommandItem item)
        {
            Close();
            try
            {
                item.Action.Invoke();
            }
            catch (Exception ex)
            {
                AppDataPath.LogError("CommandPaletteWindow.ExecuteSelectedCommand", ex);
                ToastManager.Show("错误", ex.Message, ToastType.Error);
            }
        }
    }
}
