using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Threading;
using Microsoft.Win32;
using NewDesk.Dialogs;
using NewDesk.Models;
using NewDesk.Services;
using NewDesk.Views;
using NewDesk.Services.Tutorials;

namespace NewDesk;

public partial class MainWindow : Window
{
    private AppSettings _settings = new();
    private DispatcherTimer? _autoLockTimer;
    private CommandPaletteWindow? _commandPaletteWindow;
    private readonly IHotkeyRegistrationBackend _hotkeyBackend = new MultiGlobalHotkeyRegistrationBackend();

    // Phase 49: Lazy View Instantiation for view loading optimization
    private readonly Lazy<HomeView> _homeView = new(() => new HomeView());
    private readonly Lazy<PasswordsView> _passwordsView = new(() => new PasswordsView());
    private readonly Lazy<RemindersView> _remindersView = new(() => new RemindersView());
    private readonly Lazy<WallpapersView> _wallpapersView = new(() => new WallpapersView());
    private readonly Lazy<DynamicInfoView> _dynamicInfoView = new(() => new DynamicInfoView());
    private readonly Lazy<SettingsView> _settingsView = new(() => new SettingsView());
    private readonly Lazy<HelpView> _helpView = new(() => new HelpView());

    public MainWindow()
    {
        InitializeComponent();
        LocalizationService.LanguageChanged += LocalizationService_LanguageChanged;
        UpdateNonVisualLocalizedText();
        Loaded += MainWindow_Loaded;
        Closing += MainWindow_Closing;

        // Hook Session Lock / Switch event
        SystemEvents.SessionSwitch += SystemEvents_SessionSwitch;

        // Key bindings (Ctrl+F, Ctrl+N, Ctrl+,)
        KeyDown += MainWindow_KeyDown;
    }

    private void MainWindow_Loaded(object sender, RoutedEventArgs e)
    {
        try
        {
            AppDataPath.Initialize();
            _settings = SettingsService.LoadSettings();

            ThemeManager.ApplyTheme(_settings.Theme);

            string[] args = Environment.GetCommandLineArgs();
            bool isAutostart = args.Any(a => a.Equals("--startup", StringComparison.OrdinalIgnoreCase));

            if (!_settings.HasCompletedSetupWizard)
            {
                if (!DataService.AnyDataExists())
                {
                    RunSetupWizard();
                }
                else
                {
                    _settings.HasCompletedSetupWizard = true;
                    SettingsService.SaveSettings(_settings);
                }
            }

            // Hook view navigation events
            _homeView.Value.RequestAddPassword += (s, ev) => NavigateTo("Passwords", addPassword: true);
            _homeView.Value.RequestAddReminder += (s, ev) => NavigateTo("Reminders", addReminder: true);
            _homeView.Value.RequestNavigateToWallpaper += (s, ev) => NavigateTo("Wallpaper");

            _settingsView.Value.RequestRerunWizard += (s, ev) => RunSetupWizard();

            UpdateFeatureVisibility();
            NavigateTo("Home");

            var reminders = DataService.LoadReminders();
            ReminderService.Start(reminders, _settings.ReminderFrequency);

            WallpaperService.InitializeDisplaySettingsListener();
            StartWallpaperService();

            Dispatcher.BeginInvoke(new Action(() =>
            {
                try
                {
                    MultiGlobalHotkeyService.Initialize(this);
                    RegisterDynamicHotkeys();
                }
                catch (Exception ex)
                {
                    AppDataPath.LogError("MainWindow.MultiGlobalHotkeyService", ex);
                }
            }), DispatcherPriority.Loaded);

            if (isAutostart && _settings.StartupBehavior == StartupBehavior.Tray)
            {
                Hide();
            }
            else
            {
                Show();
                WindowState = WindowState.Normal;
                Activate();
            }

            ResetAutoLockTimer();
        }
        catch (Exception ex)
        {
            AppDataPath.LogError("MainWindow_Loaded", ex);
            ToastManager.Show("启动提示", $"初始化发生问题: {ex.Message}", ToastType.Warning);
        }
    }

    // Phase 17: Multi-key combination hotkey re-registration without restart
    public void RegisterDynamicHotkeys()
    {
        var result = TryApplyHotkeyConfiguration(_settings);
        if (!result.Success)
        {
            AppDataPath.LogError("MainWindow.RegisterDynamicHotkeys", new InvalidOperationException(result.ErrorMessage));
        }
    }

    public HotkeyApplyResult TryApplyHotkeyConfiguration(AppSettings candidate)
    {
        var actions = new Dictionary<string, Action>
        {
            ["Main Window"] = ShowWindow,
            ["Command Palette"] = ShowCommandPalette,
        };

        var result = HotkeyConfigurationTransaction.TryApply(
            _settings,
            candidate,
            _hotkeyBackend,
            actions,
            SettingsService.SaveSettings);
        if (result.Success)
        {
            _settings = candidate;
        }

        return result;
    }

    private bool? RunSetupWizard()
    {
        var wizard = new SetupWizardWindow(_settings) { Owner = this };
        bool? result = wizard.ShowDialog();
        if (result == true)
        {
            _settings = SettingsService.LoadSettings();
            UpdateFeatureVisibility();
            NavigateTo("Home");
            ToastManager.Show("欢迎使用", " NewDesk 已成功完成配置！", ToastType.Success);
        }
        return result;
    }

    private void UpdateFeatureVisibility()
    {
        if (NavPasswordsRadio == null) return;
        NavPasswordsRadio.Visibility = _settings.EnablePasswords ? Visibility.Visible : Visibility.Collapsed;
        NavRemindersRadio.Visibility = _settings.EnableReminders ? Visibility.Visible : Visibility.Collapsed;
        NavWallpaperRadio.Visibility = _settings.EnableWallpaper ? Visibility.Visible : Visibility.Collapsed;
        NavDynamicInfoRadio.Visibility = _settings.EnableDynamicInfo ? Visibility.Visible : Visibility.Collapsed;
    }

    private void NavRadio_Checked(object sender, RoutedEventArgs e)
    {
        if (MainContentControl == null) return;
        if (sender is RadioButton radio && radio.Tag is string tag)
        {
            NavigateTo(tag);
        }
    }

    public void NavigateTo(string target, bool addPassword = false, bool addReminder = false)
    {
        if (MainContentControl == null) return;

        UserControl targetView = target switch
        {
            "Home" => _homeView.Value,
            "Passwords" => _passwordsView.Value,
            "Reminders" => _remindersView.Value,
            "Wallpaper" => _wallpapersView.Value,
            "DynamicInfo" => _dynamicInfoView.Value,
            "Settings" => _settingsView.Value,
            "Help" => _helpView.Value,
            _ => _homeView.Value
        };

        MainContentControl.Content = targetView;

        if (NavHomeRadio != null)
        {
            if (target == "Home") NavHomeRadio.IsChecked = true;
            else if (target == "Passwords" && NavPasswordsRadio != null) NavPasswordsRadio.IsChecked = true;
            else if (target == "Reminders" && NavRemindersRadio != null) NavRemindersRadio.IsChecked = true;
            else if (target == "Wallpaper" && NavWallpaperRadio != null) NavWallpaperRadio.IsChecked = true;
            else if (target == "DynamicInfo" && NavDynamicInfoRadio != null) NavDynamicInfoRadio.IsChecked = true;
            else if (target == "Settings" && NavSettingsRadio != null) NavSettingsRadio.IsChecked = true;
            else if (target == "Help" && NavHelpRadio != null) NavHelpRadio.IsChecked = true;
        }

        UpdateSidebarVaultStatus();

        if (target == "Home")
        {
            _homeView.Value.RefreshDashboard();
        }
        else if (target == "Passwords")
        {
            _passwordsView.Value.CheckVaultStateAndLoad();
            if (addPassword) _passwordsView.Value.ShowAddPasswordDialog();
        }
        else if (target == "Reminders")
        {
            _remindersView.Value.LoadReminders();
            if (addReminder) _remindersView.Value.ShowAddReminderDialog();
        }
        else if (target == "Wallpaper")
        {
            _wallpapersView.Value.RefreshData();
        }
    }

    public void UpdateSidebarVaultStatus()
    {
        if (SidebarLockIconText == null || SidebarLockStatusText == null) return;
        if (!string.IsNullOrEmpty(DataService.MasterPassword))
        {
            SidebarLockIconText.Text = "🔓";
            SidebarLockStatusText.Text = "密码库已解锁";
            SidebarLockStatusText.Foreground = (System.Windows.Media.Brush)FindResource("SuccessBrush");
        }
        else
        {
            SidebarLockIconText.Text = "🔒";
            SidebarLockStatusText.Text = "密码库已锁定";
            SidebarLockStatusText.Foreground = (System.Windows.Media.Brush)FindResource("WarningBrush");
        }
    }

    private void MainWindow_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.F1)
        {
#if DEBUG
            if (Keyboard.Modifiers == (ModifierKeys.Control | ModifierKeys.Shift))
            {
                ShowTutorialDiagnostics();
                e.Handled = true;
                return;
            }
#endif
            ShowContextTutorials();
            e.Handled = true;
            return;
        }
        if (Keyboard.Modifiers == ModifierKeys.Control)
        {
            if (e.Key == Key.F)
            {
                NavigateTo("Passwords");
                _passwordsView.Value.FocusSearch();
                e.Handled = true;
            }
            else if (e.Key == Key.N)
            {
                if (MainContentControl.Content == _passwordsView.Value) _passwordsView.Value.ShowAddPasswordDialog();
                else if (MainContentControl.Content == _remindersView.Value) _remindersView.Value.ShowAddReminderDialog();
                else if (MainContentControl.Content == _wallpapersView.Value) _wallpapersView.Value.ShowAddWallpaperDialog();
                e.Handled = true;
            }
            else if (e.Key == Key.OemComma)
            {
                NavigateTo("Settings");
                e.Handled = true;
            }
        }
        else if (e.Key == Key.Escape)
        {
            if (TutorialCoordinator.Current.IsActive)
            {
                TutorialCoordinator.Current.Stop();
                e.Handled = true;
                return;
            }
            if (_settings.CloseBehavior == CloseBehavior.Tray)
            {
                Hide();
            }
        }

        ResetAutoLockTimer();
    }

    public void RefreshFeatureVisibility()
    {
        _settings = SettingsService.LoadSettings();
        UpdateFeatureVisibility();
    }

    private void ShowContextTutorials()
    {
        var window = new TutorialCenterWindow { Owner = this };
        window.ShowDialog();
    }

#if DEBUG
    private void ShowTutorialDiagnostics()
    {
        TutorialCoordinator coordinator = TutorialCoordinator.Current;
        string diagnostics = $"Active: {coordinator.ActiveTutorial?.Id ?? "none"}\nStep: {coordinator.CurrentStep?.Id ?? "none"}\nTarget: {coordinator.CurrentStep?.TargetId ?? "none"}\nEvent: {coordinator.CurrentStep?.CompletionEvent ?? "none"}\nContext keys: {string.Join(", ", coordinator.SessionContextKeys)}";
        new MessageDialog("Tutorial Diagnostics", diagnostics) { Owner = this }.ShowDialog();
    }
#endif

    private void SystemEvents_SessionSwitch(object sender, SessionSwitchEventArgs e)
    {
        if (e.Reason == SessionSwitchReason.SessionLock && _settings.LockOnWindowsLock)
        {
            LockVault();
        }
    }

    private void ResetAutoLockTimer()
    {
        _autoLockTimer?.Stop();
        if (_settings.AutoLockMinutes > 0 && !string.IsNullOrEmpty(DataService.MasterPassword))
        {
            _autoLockTimer = new DispatcherTimer { Interval = TimeSpan.FromMinutes(_settings.AutoLockMinutes) };
            _autoLockTimer.Tick += (s, e) =>
            {
                _autoLockTimer?.Stop();
                LockVault();
                ToastManager.Show("安全提示", $"由于超过 {_settings.AutoLockMinutes} 分钟无操作，密码库已自动锁定。", ToastType.Info);
            };
            _autoLockTimer.Start();
        }
    }

    public void LockVault()
    {
        DataService.MasterPassword = null;
        UpdateSidebarVaultStatus();
        if (MainContentControl != null && _passwordsView.IsValueCreated && MainContentControl.Content == _passwordsView.Value)
        {
            _passwordsView.Value.CheckVaultStateAndLoad();
        }
    }

    private void StartWallpaperService()
    {
        try
        {
            string path = AppDataPath.WallpapersFile;
            if (File.Exists(path))
            {
                string json = File.ReadAllText(path);
                var wallpaperStates = System.Text.Json.JsonSerializer.Deserialize<System.Collections.Generic.List<WallpaperState>>(json);

                if (wallpaperStates != null && wallpaperStates.Count > 0)
                {
                    if (_settings.IsWallpaperRotationEnabled)
                    {
                        WallpaperService.StartRotation(wallpaperStates, _settings.WallpaperRotationIntervalMinutes, _settings.WallpaperRotationMode);
                    }
                    else if (!string.IsNullOrEmpty(_settings.CurrentWallpaperName))
                    {
                        var state = wallpaperStates.FirstOrDefault(w => w.Name == _settings.CurrentWallpaperName);
                        if (state != null)
                        {
                            _ = RestoreCurrentWallpaperAsync(state);
                        }
                    }
                }
            }
        }
        catch (Exception ex)
        {
            AppDataPath.LogError("StartWallpaperService", ex);
        }
    }

    private static async Task RestoreCurrentWallpaperAsync(WallpaperState state)
    {
        try
        {
            // A previous realtime-overlay build may have left a background-only
            // bitmap active. Recompose the configured text once at startup, then
            // return to the existing low-frequency minute-based refresh policy.
            var result = await WallpaperService.GenerateAndSetWallpaperAsync(state);
            if (result.IsSuccess)
                WallpaperService.StartAutoRefresh(state);
            else
                AppDataPath.LogError(
                    "RestoreCurrentWallpaperAsync",
                    result.Exception ?? new InvalidOperationException(result.Message));
        }
        catch (Exception ex)
        {
            AppDataPath.LogError("RestoreCurrentWallpaperAsync", ex);
        }
    }

    public void ShowWindow()
    {
        Dispatcher.BeginInvoke(new Action(() =>
        {
            if (!IsVisible) Show();
            if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;

            ShowInTaskbar = true;
            Topmost = true;
            Activate();
            Focus();
            Topmost = false;

            IntPtr handle = new WindowInteropHelper(this).Handle;
            if (handle != IntPtr.Zero) NativeMethods.SetForegroundWindow(handle);
        }), DispatcherPriority.Send);
    }

    public void ShowCommandPalette()
    {
        if (_commandPaletteWindow is { IsVisible: true })
        {
            _commandPaletteWindow.Close();
            return;
        }

        var window = new CommandPaletteWindow(this);
        _commandPaletteWindow = window;
        window.Closed += (_, _) =>
        {
            if (ReferenceEquals(_commandPaletteWindow, window))
                _commandPaletteWindow = null;
        };
        window.ShowDialog();
    }

    private void ShowWindow_Click(object sender, RoutedEventArgs e)
    {
        ShowWindow();
    }

    private void MyNotifyIcon_TrayMouseDoubleClick(object sender, RoutedEventArgs e)
    {
        ShowWindow();
        e.Handled = true;
    }

    private void TraySearchPassword_Click(object sender, RoutedEventArgs e)
    {
        ShowWindow();
        NavigateTo("Passwords");
        _passwordsView.Value.FocusSearch();
    }

    private void TrayAddReminder_Click(object sender, RoutedEventArgs e)
    {
        ShowWindow();
        NavigateTo("Reminders", addReminder: true);
    }

    private async void TrayNextWallpaper_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            OperationResult<WallpaperState> result = await WallpaperService.RotateNextAsync();
            ToastManager.Show(
                "壁纸",
                result.Message,
                result.IsSuccess ? ToastType.Success : ToastType.Error);
        }
        catch
        {
            // Ignore
        }
    }

    private void TrayLockVault_Click(object sender, RoutedEventArgs e)
    {
        LockVault();
        ToastManager.Show("已锁定", "密码库已锁定。", ToastType.Info);
    }

    private void TraySettings_Click(object sender, RoutedEventArgs e)
    {
        ShowWindow();
        NavigateTo("Settings");
    }

    private void MainWindow_Closing(object? sender, System.ComponentModel.CancelEventArgs e)
    {
        if (_settings.CloseBehavior == CloseBehavior.Tray)
        {
            e.Cancel = true;
            Hide();
        }
        else
        {
            ReminderService.Stop();
        }
    }

    private void LocalizationService_LanguageChanged(object? sender, EventArgs e)
    {
        UpdateNonVisualLocalizedText();
        UpdateLocalizedLayout();
        LocalizationService.LocalizeTree(TrayContextMenu);
    }

    private void UpdateNonVisualLocalizedText()
    {
        MyNotifyIcon.ToolTipText = LocalizationService.Translate("NewDesk 桌面助手");
        UpdateLocalizedLayout();
    }

    private void UpdateLocalizedLayout()
    {
        string language = LocalizationService.CurrentLanguage;
        NavigationColumn.Width = new GridLength(language is "zh-CN" or "zh-TW" or "ja-JP" or "ko-KR" ? 220 : 270);
    }

    private void Exit_Click(object sender, RoutedEventArgs e)
    {
        ReminderService.Stop();
        MyNotifyIcon.Dispose();
        Application.Current.Shutdown();
    }
}
