using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using NewDesk.Dialogs;
using NewDesk.Models;
using NewDesk.Services;

namespace NewDesk.Views;

public partial class PasswordsView : UserControl
{
    private List<PasswordEntry> _allPasswords = new();
    private DispatcherTimer? _clipboardTimer;
    private string? _copiedPasswordText;

    public PasswordsView()
    {
        InitializeComponent();
        LocalizationService.LocalizeTree(this);
        Loaded += PasswordsView_Loaded;
        Unloaded += PasswordsView_Unloaded;
    }

    private void PasswordsView_Loaded(object sender, RoutedEventArgs e)
    {
        LocalizationService.LanguageChanged -= LocalizationService_LanguageChanged;
        LocalizationService.LanguageChanged += LocalizationService_LanguageChanged;
        CheckVaultStateAndLoad();
        LocalizationService.LocalizeTree(this);
    }

    private void PasswordsView_Unloaded(object sender, RoutedEventArgs e) =>
        LocalizationService.LanguageChanged -= LocalizationService_LanguageChanged;

    private void LocalizationService_LanguageChanged(object? sender, EventArgs e) => ApplySearchFilter();

    public void FocusSearch()
    {
        SearchTextBox.Focus();
        SearchTextBox.SelectAll();
    }

    public void CheckVaultStateAndLoad()
    {
        if (string.IsNullOrEmpty(DataService.MasterPassword))
        {
            LockedPanel.Visibility = Visibility.Visible;
            UnlockedVaultGrid.Visibility = Visibility.Collapsed;
            UnlockPasswordBox.Password = string.Empty;
            UnlockPasswordBox.Focus();
        }
        else
        {
            LockedPanel.Visibility = Visibility.Collapsed;
            UnlockedVaultGrid.Visibility = Visibility.Visible;
            LoadPasswords();
        }
    }

    private void UnlockButton_Click(object sender, RoutedEventArgs e)
    {
        PerformUnlock();
    }

    private void UnlockPasswordBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            PerformUnlock();
        }
    }

    private void PerformUnlock()
    {
        UnlockErrorText.Visibility = Visibility.Collapsed;
        string pwd = UnlockPasswordBox.Password;
        if (string.IsNullOrEmpty(pwd))
        {
            UnlockErrorText.Text = "请输入主密码。";
            UnlockErrorText.Visibility = Visibility.Visible;
            return;
        }

        DataService.MasterPassword = pwd;
        try
        {
            _allPasswords = DataService.LoadPasswords();

            // If passwords file exists but loaded empty, check if legacy allpaw exists to import
            if (_allPasswords.Count == 0 && (File.Exists(Path.Combine(AppContext.BaseDirectory, "allpaw")) || File.Exists(Path.Combine(AppDataPath.DataFolder, "allpaw"))))
            {
                int count = DataService.ImportLegacyPasswords();
                if (count > 0)
                {
                    _allPasswords = DataService.LoadPasswords();
                }
            }

            LockedPanel.Visibility = Visibility.Collapsed;
            UnlockedVaultGrid.Visibility = Visibility.Visible;
            ApplySearchFilter();
            ToastManager.Show("解锁成功", "密码库已解锁。", ToastType.Success);
        }
        catch (CryptographicException)
        {
            // If decryption of passwords.json fails (e.g. overwritten by test data), attempt legacy allpaw recovery
            if (File.Exists(Path.Combine(AppContext.BaseDirectory, "allpaw")) || File.Exists(Path.Combine(AppDataPath.DataFolder, "allpaw")))
            {
                int count = DataService.ImportLegacyPasswords();
                if (count > 0)
                {
                    try
                    {
                        _allPasswords = DataService.LoadPasswords();
                        LockedPanel.Visibility = Visibility.Collapsed;
                        UnlockedVaultGrid.Visibility = Visibility.Visible;
                        ApplySearchFilter();
                        ToastManager.Show("密码库已恢复", $"主密码“{pwd}”验证成功，已从本地 allpaw 数据库恢复 {count} 条密码！", ToastType.Success);
                        return;
                    }
                    catch
                    {
                        // Fallthrough
                    }
                }
            }

            DataService.MasterPassword = null;
            UnlockErrorText.Text = "主密码错误，无法解锁。";
            UnlockErrorText.Visibility = Visibility.Visible;
        }
        catch (Exception ex)
        {
            DataService.MasterPassword = null;
            UnlockErrorText.Text = $"解锁失败: {ex.Message}";
            UnlockErrorText.Visibility = Visibility.Visible;
        }
    }

    private void LockVaultButton_Click(object sender, RoutedEventArgs e)
    {
        DataService.MasterPassword = null;
        CheckVaultStateAndLoad();
        ToastManager.Show("已锁定", "密码库已重新锁定。", ToastType.Info);
    }

    public void ShowAddPasswordDialog()
    {
        AddPasswordButton_Click(this, new RoutedEventArgs());
    }

    private void LoadPasswords()
    {
        try
        {
            _allPasswords = DataService.LoadPasswords();
            ApplySearchFilter();
        }
        catch (Exception ex)
        {
            ToastManager.Show("加载错误", ex.Message, ToastType.Error);
        }
    }

    private void SearchTextBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        ApplySearchFilter();
    }

    private void SearchTextBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Escape || string.IsNullOrEmpty(SearchTextBox.Text)) return;
        SearchTextBox.Clear();
        e.Handled = true;
    }

    private void ClearSearchButton_Click(object sender, RoutedEventArgs e)
    {
        SearchTextBox.Clear();
        SearchTextBox.Focus();
    }

    private void ApplySearchFilter()
    {
        string search = SearchTextBox.Text.Trim();
        var filtered = string.IsNullOrEmpty(search)
            ? _allPasswords
            : _allPasswords.Where(p =>
                (p.Title?.Contains(search, StringComparison.OrdinalIgnoreCase) ?? false) ||
                (p.Username?.Contains(search, StringComparison.OrdinalIgnoreCase) ?? false) ||
                (p.Notes?.Contains(search, StringComparison.OrdinalIgnoreCase) ?? false)
            ).ToList();

        PasswordListView.ItemsSource = filtered;
        Dispatcher.BeginInvoke(() => LocalizationService.LocalizeTree(PasswordListView), DispatcherPriority.Loaded);

        bool hasSearch = !string.IsNullOrEmpty(search);
        bool hasResults = filtered.Count > 0;
        SearchPlaceholderText.Visibility = hasSearch ? Visibility.Collapsed : Visibility.Visible;
        ClearSearchButton.Visibility = hasSearch ? Visibility.Visible : Visibility.Collapsed;
        PasswordCountText.Text = LocalizationService.Translate($"共 {filtered.Count} 条密码");
        EmptyStateBorder.Visibility = hasResults ? Visibility.Collapsed : Visibility.Visible;
        PasswordListView.Visibility = hasResults ? Visibility.Visible : Visibility.Collapsed;
        AddFirstPasswordButton.Visibility = hasSearch ? Visibility.Collapsed : Visibility.Visible;
        ClearEmptySearchButton.Visibility = hasSearch ? Visibility.Visible : Visibility.Collapsed;
        EmptyStateTitle.Text = LocalizationService.Translate(hasSearch ? "找不到匹配的密码" : "还没有保存任何密码");
        EmptyStateDescription.Text = LocalizationService.Translate(hasSearch
            ? "尝试其他关键词或清除搜索条件。"
            : "保存常用账号，以后可快速检索与复制。");
    }

    private void AddPasswordButton_Click(object sender, RoutedEventArgs e)
    {
        var entry = new PasswordEntry { Id = Guid.NewGuid() };
        var editor = new PasswordEditorWindow(entry) { Owner = Window.GetWindow(this) };
        if (editor.ShowDialog() == true)
        {
            entry.LastModified = DateTime.Now;
            _allPasswords.Add(entry);
            DataService.SavePasswords(_allPasswords);
            ApplySearchFilter();
            ToastManager.Show("添加成功", $"已保存密码“{entry.Title}”。", ToastType.Success);
        }
    }

    private void PasswordListView_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (IsInsideButton(e.OriginalSource as DependencyObject)) return;
        if (PasswordListView.SelectedItem is PasswordEntry entry)
        {
            EditPassword(entry);
        }
    }

    private static bool IsInsideButton(DependencyObject? source)
    {
        while (source != null)
        {
            if (source is ButtonBase) return true;
            source = VisualTreeHelper.GetParent(source);
        }
        return false;
    }

    private void PasswordListView_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && PasswordListView.SelectedItem is PasswordEntry entry)
        {
            EditPassword(entry);
            e.Handled = true;
        }
    }

    private void EditItem_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button btn && btn.Tag is PasswordEntry entry)
        {
            EditPassword(entry);
        }
    }

    private void EditPassword(PasswordEntry entry)
    {
        var editor = new PasswordEditorWindow(entry) { Owner = Window.GetWindow(this) };
        if (editor.ShowDialog() != true) return;
        entry.LastModified = DateTime.Now;
        DataService.SavePasswords(_allPasswords);
        ApplySearchFilter();
        ToastManager.Show("保存成功", $"已更新“{entry.Title}”。", ToastType.Success);
    }

    private void DeleteItem_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button btn && btn.Tag is PasswordEntry entry)
        {
            var confirm = new ConfirmDialog("删除密码", $"确定要删除“{entry.Title}”的密码记录吗？", isDanger: true)
            {
                Owner = Window.GetWindow(this)
            };

            if (confirm.ShowDialog() == true)
            {
                _allPasswords.Remove(entry);
                DataService.SavePasswords(_allPasswords);
                ApplySearchFilter();
                ToastManager.Show("已删除", $"已删除“{entry.Title}”。", ToastType.Info);
            }
        }
    }

    private void CopyPasswordItem_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button btn && btn.Tag is PasswordEntry entry)
        {
            try
            {
                Clipboard.SetText(entry.Password ?? string.Empty);
                _copiedPasswordText = entry.Password ?? string.Empty;
                ToastManager.Show("已复制", "密码已复制到剪贴板，将在 30 秒后自动清空。", ToastType.Success);
                StartClipboardClearTimer();
            }
            catch (Exception ex)
            {
                ToastManager.Show("复制失败", ex.Message, ToastType.Error);
            }
        }
    }

    private void CopyUsernameItem_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button btn && btn.Tag is PasswordEntry entry)
        {
            try
            {
                Clipboard.SetText(entry.Username ?? string.Empty);
                ToastManager.Show("已复制", "账号已复制到剪贴板。", ToastType.Info);
            }
            catch (Exception ex)
            {
                ToastManager.Show("复制失败", ex.Message, ToastType.Error);
            }
        }
    }

    private void ImportLegacyButton_Click(object sender, RoutedEventArgs e)
    {
        int imported = DataService.ImportLegacyPasswords();
        if (imported > 0)
        {
            _allPasswords = DataService.LoadPasswords();
            ApplySearchFilter();
            ToastManager.Show("导入成功", $"成功从本地 allpaw 导入 {imported} 条记录！", ToastType.Success);
        }
        else if (imported == -1)
        {
            ToastManager.Show("未找到文件", "未检测到本地 allpaw 数据库文件。", ToastType.Warning);
        }
        else
        {
            ToastManager.Show("导入提示", "未找到可导入的数据记录。", ToastType.Info);
        }
    }

    private void StartClipboardClearTimer()
    {
        _clipboardTimer?.Stop();
        _clipboardTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(30) };
        _clipboardTimer.Tick += (s, e) =>
        {
            _clipboardTimer.Stop();
            try
            {
                if (_copiedPasswordText != null && Clipboard.ContainsText() && Clipboard.GetText() == _copiedPasswordText)
                    Clipboard.Clear();
            }
            catch { }
            finally { _copiedPasswordText = null; }
        };
        _clipboardTimer.Start();
    }
}
