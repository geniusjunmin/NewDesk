using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using NewDesk.Dialogs;
using NewDesk.Models;
using NewDesk.Services;

namespace NewDesk.Views;

public partial class WallpapersView : UserControl
{
    private List<WallpaperState> _wallpapers = new();
    private AppSettings _settings = new();
    private bool _isInitializing = true;
    private bool _hasLoaded;
    private CancellationTokenSource? _thumbnailLoadCancellation;
    private IReadOnlyList<WallpaperGalleryItem> _galleryItems = [];

    public WallpapersView()
    {
        InitializeComponent();
        Unloaded += (_, _) => CancelThumbnailLoading();
    }

    public void LoadData()
    {
        _isInitializing = true;
        try
        {
            _settings = SettingsService.LoadSettings();

            // Rotation settings UI
            EnableRotationCheckBox.IsChecked = _settings.IsWallpaperRotationEnabled;
            SequentialRadio.IsChecked = _settings.WallpaperRotationMode == WallpaperRotationMode.Sequential;
            RandomRadio.IsChecked = _settings.WallpaperRotationMode == WallpaperRotationMode.Random;

            int index = _settings.WallpaperRotationIntervalMinutes switch
            {
                5 => 0,
                10 => 1,
                15 => 2,
                30 => 3,
                60 => 4,
                120 => 5,
                _ => 3
            };
            IntervalComboBox.SelectedIndex = index;

            _wallpapers = WallpaperService.LoadWallpapers();
            RefreshGallery();
            _hasLoaded = true;
        }
        catch (Exception ex)
        {
            AppDataPath.LogError("WallpapersView.LoadData", ex);
        }
        finally
        {
            _isInitializing = false;
        }
    }

    public void EnsureLoaded()
    {
        if (!_hasLoaded)
        {
            LoadData();
            return;
        }

        StartThumbnailLoading(_galleryItems.Where(item => item.PreviewImage == null).ToList());
    }

    public void RefreshData()
    {
        LoadData();
    }

    private void RefreshGallery()
    {
        _galleryItems = WallpaperGalleryPresentationService.CreateItems(
            _wallpapers,
            _settings.CurrentWallpaperName);
        WallpaperGalleryItemsControl.ItemsSource = _galleryItems;
        EmptyStateBorder.Visibility = _wallpapers.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        StartThumbnailLoading(_galleryItems);
    }

    private void StartThumbnailLoading(IReadOnlyList<WallpaperGalleryItem> items)
    {
        CancelThumbnailLoading();
        _thumbnailLoadCancellation = new CancellationTokenSource();
        CancellationToken token = _thumbnailLoadCancellation.Token;

        Dispatcher.BeginInvoke(async () =>
        {
            try
            {
                await Task.WhenAll(items.Select(async item =>
                {
                    ImageSource? thumbnail = await WallpaperThumbnailService.GetAsync(item.PreviewImagePath, 640, token);
                    if (!token.IsCancellationRequested) item.PreviewImage = thumbnail;
                }));
            }
            catch (OperationCanceledException) { }
        }, DispatcherPriority.Background);
    }

    private void CancelThumbnailLoading()
    {
        _thumbnailLoadCancellation?.Cancel();
        _thumbnailLoadCancellation?.Dispose();
        _thumbnailLoadCancellation = null;
    }

    private bool SaveWallpapers()
    {
        var result = WallpaperService.SaveWallpapers(_wallpapers);
        if (!result.IsSuccess)
        {
            ToastManager.Show("保存失败", result.Message, ToastType.Error);
            return false;
        }
        return true;
    }

    private void RotationSettings_Changed(object sender, RoutedEventArgs e)
    {
        if (_isInitializing) return;

        _settings.IsWallpaperRotationEnabled = EnableRotationCheckBox.IsChecked == true;
        _settings.WallpaperRotationMode = SequentialRadio.IsChecked == true ? WallpaperRotationMode.Sequential : WallpaperRotationMode.Random;

        int interval = IntervalComboBox.SelectedIndex switch
        {
            0 => 5,
            1 => 10,
            2 => 15,
            3 => 30,
            4 => 60,
            5 => 120,
            _ => 30
        };
        _settings.WallpaperRotationIntervalMinutes = interval;

        SettingsService.SaveSettings(_settings);

        if (_settings.IsWallpaperRotationEnabled)
        {
            WallpaperService.StartRotation(_wallpapers, _settings.WallpaperRotationIntervalMinutes, _settings.WallpaperRotationMode);
            ToastManager.Show("轮播已开启", $"每 {_settings.WallpaperRotationIntervalMinutes} 分钟自动切换壁纸。", ToastType.Success);
        }
        else
        {
            WallpaperService.StopRotation();
            ToastManager.Show("轮播已暂停", "壁纸自动轮播已停用。", ToastType.Info);
        }
    }

    private async void NextWallpaperButton_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            OperationResult<WallpaperState> result = await WallpaperService.RotateNextAsync();
            if (result.IsSuccess)
            {
                _settings = SettingsService.LoadSettings();
                RefreshGallery();
            }
            ToastManager.Show(
                result.IsSuccess ? "壁纸已切换" : "切换失败",
                result.Message,
                result.IsSuccess ? ToastType.Success : ToastType.Error);
        }
        catch (Exception ex)
        {
            ToastManager.Show("错误", $"切换壁纸失败: {ex.Message}", ToastType.Error);
        }
    }

    public void ShowAddWallpaperDialog()
    {
        var newState = new WallpaperState
        {
            Name = $"壁纸 {_wallpapers.Count + 1}",
            DesignWidth = 1920,
            DesignHeight = 1080
        };

        var editor = new WallpaperEditorWindow(newState) { Owner = Window.GetWindow(this) };
        editor.ShowDialog();
        RefreshData();
        if (editor.HasSavedChanges && _wallpapers.Any(item =>
                string.Equals(item.Name, newState.Name, StringComparison.Ordinal)))
        {
            ToastManager.Show("成功", "新壁纸模板创建成功。", ToastType.Success);
        }
    }

    private void AddWallpaperButton_Click(object sender, RoutedEventArgs e)
    {
        ShowAddWallpaperDialog();
    }

    private async void ApplyWallpaper_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button btn && btn.Tag is WallpaperState state)
        {
            var result = await WallpaperService.GenerateAndSetWallpaperAsync(state);
            if (!result.IsSuccess)
            {
                ToastManager.Show("壁纸应用失败", result.Message, ToastType.Error);
                return;
            }

            _settings.CurrentWallpaperName = state.Name;
            SettingsService.SaveSettings(_settings);
            WallpaperService.StartAutoRefresh(state);
            RefreshGallery();
            ToastManager.Show("壁纸应用成功", $"已成功将“{state.Name}”设为当前壁纸。", ToastType.Success);
        }
    }

    private void EditWallpaper_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button btn && btn.Tag is WallpaperState state)
        {
            var editor = new WallpaperEditorWindow(state) { Owner = Window.GetWindow(this) };
            editor.ShowDialog();
            RefreshData();
        }
    }

    private void DeleteWallpaper_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button btn && btn.Tag is WallpaperState state)
        {
            var dialog = new ConfirmDialog("删除壁纸模板", $"确定要删除壁纸“{state.Name}”吗？", isDanger: true)
            {
                Owner = Window.GetWindow(this)
            };

            if (dialog.ShowDialog() == true)
            {
                bool deletingCurrentWallpaper = string.Equals(
                    _settings.CurrentWallpaperName,
                    state.Name,
                    StringComparison.Ordinal);
                _wallpapers.Remove(state);
                if (!SaveWallpapers())
                {
                    LoadData();
                    return;
                }

                if (deletingCurrentWallpaper)
                {
                    _settings.CurrentWallpaperName = null;
                    SettingsService.SaveSettings(_settings);
                }
                WallpaperService.RemoveWallpaperFromRuntime(state);
                LoadData();
                ToastManager.Show("已删除", $"已删除壁纸“{state.Name}”。", ToastType.Info);
            }
        }
    }
}
