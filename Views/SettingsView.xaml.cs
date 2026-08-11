using System;
using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;
using NewDesk.Dialogs;
using NewDesk.Models;
using NewDesk.Services;
using ThemeMode = NewDesk.Models.ThemeMode;

namespace NewDesk.Views;

public partial class SettingsView : UserControl
{
    private AppSettings _settings = new();
    private bool _isInitializing = true;
    public event EventHandler? RequestRerunWizard;

    public SettingsView()
    {
        InitializeComponent();
        LanguageComboBox.ItemsSource = LocalizationService.SupportedLanguages;
        Loaded += SettingsView_Loaded;
        Unloaded += SettingsView_Unloaded;
    }

    private void SettingsView_Loaded(object sender, RoutedEventArgs e)
    {
        LocalizationService.LanguageChanged -= LocalizationService_LanguageChanged;
        LocalizationService.LanguageChanged += LocalizationService_LanguageChanged;
        LoadSettingsUI();
    }

    private void SettingsView_Unloaded(object sender, RoutedEventArgs e) =>
        LocalizationService.LanguageChanged -= LocalizationService_LanguageChanged;

    private void LocalizationService_LanguageChanged(object? sender, EventArgs e)
    {
        RefreshDiagnosticsSummary();
        LocalizationService.LocalizeTree(this);
    }

    private void LoadSettingsUI()
    {
        _isInitializing = true;
        try
        {
            _settings = SettingsService.LoadSettings();
            DataPathText.Text = $"数据文件所在路径：{AppDataPath.DataFolder}";
            AutoStartCheckBox.IsChecked = IsStartupEnabled();
            StartupBehaviorNormalRadio.IsChecked = _settings.StartupBehavior == StartupBehavior.Normal;
            StartupBehaviorTrayRadio.IsChecked = _settings.StartupBehavior == StartupBehavior.Tray;
            CloseBehaviorTrayRadio.IsChecked = _settings.CloseBehavior == CloseBehavior.Tray;
            CloseBehaviorExitRadio.IsChecked = _settings.CloseBehavior == CloseBehavior.Exit;
            EnableNotificationsCheckBox.IsChecked = _settings.EnableNotifications;
            ReminderFrequencyComboBox.SelectedIndex = (int)_settings.ReminderFrequency;
            AutoLockComboBox.SelectedIndex = _settings.AutoLockMinutes switch { 0 => 0, 5 => 1, 15 => 2, 30 => 3, 60 => 4, _ => 2 };
            LockOnWindowsLockCheckBox.IsChecked = _settings.LockOnWindowsLock;
            EnablePasswordsCheckBox.IsChecked = _settings.EnablePasswords;
            EnableRemindersCheckBox.IsChecked = _settings.EnableReminders;
            EnableWallpaperCheckBox.IsChecked = _settings.EnableWallpaper;
            EnableDynamicInfoCheckBox.IsChecked = _settings.EnableDynamicInfo;
            ThemeSystemRadio.IsChecked = _settings.Theme == ThemeMode.System;
            ThemeLightRadio.IsChecked = _settings.Theme == ThemeMode.Light;
            ThemeDarkRadio.IsChecked = _settings.Theme == ThemeMode.Dark;
            LanguageComboBox.SelectedItem = LocalizationService.SupportedLanguages.First(language =>
                language.CultureName == LocalizationService.NormalizeCulture(_settings.Language));
            TxtMainWindowHotkey.Text = _settings.MainWindowHotkey?.ToString() ?? "Ctrl + Alt + D";
            TxtCommandPaletteHotkey.Text = _settings.CommandPaletteHotkey?.ToString() ?? "Ctrl + K";
            RefreshDiagnosticsSummary();
        }
        catch (Exception ex) { AppDataPath.LogError("SettingsView.LoadSettingsUI", ex); }
        finally { _isInitializing = false; }
    }

    private void ImmediateSave_Click(object sender, RoutedEventArgs e) => SaveImmediateSettings();
    private void ImmediateSave_SelectionChanged(object sender, SelectionChangedEventArgs e) => SaveImmediateSettings();

    private void SaveImmediateSettings()
    {
        if (_isInitializing) return;
        SetWindowsStartup(AutoStartCheckBox.IsChecked == true);
        _settings.StartupBehavior = StartupBehaviorNormalRadio.IsChecked == true ? StartupBehavior.Normal : StartupBehavior.Tray;
        _settings.CloseBehavior = CloseBehaviorTrayRadio.IsChecked == true ? CloseBehavior.Tray : CloseBehavior.Exit;
        _settings.EnableNotifications = EnableNotificationsCheckBox.IsChecked == true;
        _settings.AutoLockMinutes = AutoLockComboBox.SelectedIndex switch { 0 => 0, 1 => 5, 2 => 15, 3 => 30, 4 => 60, _ => 15 };
        _settings.LockOnWindowsLock = LockOnWindowsLockCheckBox.IsChecked == true;
        _settings.EnablePasswords = EnablePasswordsCheckBox.IsChecked == true;
        _settings.EnableReminders = EnableRemindersCheckBox.IsChecked == true;
        _settings.EnableWallpaper = EnableWallpaperCheckBox.IsChecked == true;
        _settings.EnableDynamicInfo = EnableDynamicInfoCheckBox.IsChecked == true;
        SettingsService.SaveSettings(_settings);
    }

    private void ReminderFrequency_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_isInitializing || ReminderFrequencyComboBox.SelectedIndex < 0) return;
        _settings.ReminderFrequency = (ReminderFrequency)ReminderFrequencyComboBox.SelectedIndex;
        SettingsService.SaveSettings(_settings);
    }

    private void Theme_SelectionChanged(object sender, RoutedEventArgs e)
    {
        if (_isInitializing) return;
        ThemeMode mode = ThemeLightRadio.IsChecked == true ? ThemeMode.Light : ThemeDarkRadio.IsChecked == true ? ThemeMode.Dark : ThemeMode.System;
        _settings.Theme = mode;
        SettingsService.SaveSettings(_settings);
        ThemeManager.ApplyTheme(mode);
    }

    private void Language_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_isInitializing || LanguageComboBox.SelectedItem is not SupportedLanguage language) return;
        _settings.Language = language.CultureName;
        SettingsService.SaveSettings(_settings);
        LocalizationService.SetLanguage(language.CultureName);
    }

    private void RebindHotkey_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: string target }) return;
        var dialog = new HotkeyCaptureDialog { Owner = Window.GetWindow(this) };
        if (dialog.ShowDialog() != true || dialog.CapturedBinding == null) return;
        AppSettings candidate = CloneSettings(_settings);
        if (target == "MainWindow") candidate.MainWindowHotkey = dialog.CapturedBinding;
        else if (target == "CommandPalette") candidate.CommandPaletteHotkey = dialog.CapturedBinding;
        else return;
        if (Application.Current.MainWindow is not MainWindow mainWindow) return;
        HotkeyApplyResult result = mainWindow.TryApplyHotkeyConfiguration(candidate);
        if (!result.Success) { ToastManager.Show("快捷键保存失败", result.ErrorMessage, ToastType.Error); return; }
        _settings = candidate;
        TxtMainWindowHotkey.Text = _settings.MainWindowHotkey.ToString();
        TxtCommandPaletteHotkey.Text = _settings.CommandPaletteHotkey.ToString();
        ToastManager.Show("快捷键已保存", "快捷键已实时生效。", ToastType.Success);
    }

    private static AppSettings CloneSettings(AppSettings settings) =>
        JsonSerializer.Deserialize<AppSettings>(JsonSerializer.Serialize(settings))
        ?? throw new InvalidOperationException("无法创建快捷键设置副本。");

    private void SendTestNotificationButton_Click(object sender, RoutedEventArgs e) => ReminderService.ShowTestReminder();

    private SettingsDiagnosticIssue[] GetDiagnosticIssues() => SettingsDiagnosticsService.Diagnose(
        _settings,
        WallpaperService.LoadWallpapers(),
        DynamicDataService.LoadSources());

    private void RefreshDiagnosticsSummary()
    {
        SettingsDiagnosticIssue[] issues = GetDiagnosticIssues();
        int errors = issues.Count(issue => issue.Severity == SettingsDiagnosticSeverity.Error);
        int warnings = issues.Count(issue => issue.Severity == SettingsDiagnosticSeverity.Warning);
        DiagnosticsSummaryText.Text = issues.Length == 0
            ? LocalizationService.Translate("设置检查：未发现明显问题")
            : LocalizationService.Translate($"设置检查：{errors} 个错误，{warnings} 个警告");
    }

    private void RunDiagnostics_Click(object sender, RoutedEventArgs e)
    {
        SettingsDiagnosticIssue[] issues = GetDiagnosticIssues();
        string message = issues.Length == 0
            ? LocalizationService.Translate("未发现明显的设置问题。")
            : string.Join("\n\n", issues.Select(issue => $"[{issue.Severity}] {LocalizationService.Translate(issue.Title)}\n{LocalizationService.Translate(issue.Message)}"));
        new MessageDialog("NewDesk 设置检查", message) { Owner = Window.GetWindow(this) }.ShowDialog();
        RefreshDiagnosticsSummary();
    }

    private void ChangeMasterPasswordButton_Click(object sender, RoutedEventArgs e)
    {
        var window = new ChangeMasterPasswordWindow { Owner = Window.GetWindow(this) };
        if (window.ShowDialog() == true) ToastManager.Show("成功", "主密码已修改。", ToastType.Success);
    }

    private void OpenDataFolderButton_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            AppDataPath.Initialize();
            Process.Start(new ProcessStartInfo { FileName = AppDataPath.DataFolder, UseShellExecute = true, Verb = "open" });
        }
        catch (Exception ex) { ToastManager.Show("错误", $"无法打开数据目录：{ex.Message}", ToastType.Error); }
    }

    private void ExportBackupButton_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var dialog = new SaveFileDialog { Filter = LocalizationService.Translate("NewDesk 备份包 (*.ndbackup)|*.ndbackup|ZIP 压缩包 (*.zip)|*.zip"), FileName = $"NewDesk_Backup_{DateTime.Now:yyyyMMdd_HHmmss}.ndbackup" };
            if (dialog.ShowDialog() == true) { BackupService.CreateBackup(dialog.FileName); ToastManager.Show("备份完成", "配置与图片资源已导出。", ToastType.Success); }
        }
        catch (Exception ex) { ToastManager.Show("导出错误", ex.Message, ToastType.Error); }
    }

    private void ImportBackupButton_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var confirm = new ConfirmDialog("导入备份", "导入会用备份数据替换当前配置，并自动生成恢复快照。确定继续吗？") { Owner = Window.GetWindow(this) };
            if (confirm.ShowDialog() != true) return;
            var dialog = new OpenFileDialog { Filter = LocalizationService.Translate("NewDesk 备份包 (*.ndbackup;*.zip)|*.ndbackup;*.zip") };
            if (dialog.ShowDialog() == true && BackupService.RestoreBackup(dialog.FileName)) { LoadSettingsUI(); ToastManager.Show("导入成功", "数据与资源已恢复。", ToastType.Success); }
        }
        catch (Exception ex) { ToastManager.Show("导入错误", ex.Message, ToastType.Error); }
    }

    private void ResetAppButton_Click(object sender, RoutedEventArgs e)
    {
        var confirm = new ConfirmDialog("重置 NewDesk", "该操作将恢复默认设置，确定继续吗？", isDanger: true) { Owner = Window.GetWindow(this) };
        if (confirm.ShowDialog() != true) return;
        _settings = new AppSettings();
        SettingsService.SaveSettings(_settings);
        LocalizationService.SetLanguage(_settings.Language);
        DataService.MasterPassword = null;
        LoadSettingsUI();
        ToastManager.Show("重置完成", "应用已恢复默认设置。", ToastType.Info);
    }

    private void RerunWizardButton_Click(object sender, RoutedEventArgs e) => RequestRerunWizard?.Invoke(this, EventArgs.Empty);

    private static bool IsStartupEnabled()
    {
        try { using RegistryKey? key = Registry.CurrentUser.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Run", false); return key?.GetValue("NewDesk") != null; }
        catch { return false; }
    }

    private static void SetWindowsStartup(bool enable)
    {
        try
        {
            using RegistryKey? key = Registry.CurrentUser.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Run", true);
            string exePath = Process.GetCurrentProcess().MainModule?.FileName ?? string.Empty;
            if (key == null || string.IsNullOrEmpty(exePath)) return;
            if (enable) key.SetValue("NewDesk", $"\"{exePath}\" --startup"); else key.DeleteValue("NewDesk", false);
        }
        catch (Exception ex) { AppDataPath.LogError("SetWindowsStartup", ex); }
    }
}
