using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;
using NewDesk.Models;
using NewDesk.Models.Ai;
using NewDesk.Models.Ai.Configuration;
using NewDesk.Services;
using NewDesk.Services.Ai;
using NewDesk.Services.Ai.Configuration;

namespace NewDesk.Dialogs;

public partial class AiWallpaperDesignerDialog : Window
{
    private readonly WallpaperState? _originalWallpaper;
    private WallpaperState? _workingWallpaper;
    private readonly AiWallpaperDesignService _designService = new();
    private readonly AiConfigurationPreparationService _preparationService = new();
    private CancellationTokenSource? _cancellation;
    private AiConfigurationPlan? _configurationPlan;
    private PreparedAiConfiguration? _prepared;
    private string? _pendingLocalBackgroundPath;

    public WallpaperState? Draft { get; private set; }
    public bool SavedAndApplied { get; private set; }

    public AiWallpaperDesignerDialog(
        WallpaperState? currentWallpaper = null,
        string? initialPrompt = null,
        bool editorOnly = false)
    {
        InitializeComponent();
        if (!string.IsNullOrWhiteSpace(initialPrompt)) PromptTextBox.Text = initialPrompt;
        if (editorOnly) SaveDesktopButton.Visibility = Visibility.Collapsed;
        _originalWallpaper = currentWallpaper == null ? null : Clone(currentWallpaper);
        _workingWallpaper = currentWallpaper == null ? null : Clone(currentWallpaper);
        BackgroundStatusText.Text = currentWallpaper == null ? "没有当前背景，将生成本地渐变背景。" : "使用当前壁纸背景。";
        Closed += (_, _) => _cancellation?.Cancel();
    }

    private void StyleChip_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string style }) PromptTextBox.Text = $"{PromptTextBox.Text.Trim()}，{style}";
    }

    private void UseCurrentBackground_Click(object sender, RoutedEventArgs e)
    {
        _pendingLocalBackgroundPath = null;
        _workingWallpaper = _originalWallpaper == null ? null : Clone(_originalWallpaper);
        BackgroundStatusText.Text = _workingWallpaper == null ? "当前没有背景，将使用渐变背景。" : "使用当前壁纸背景。";
    }

    private void ChooseImage_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog { Filter = "图片文件|*.jpg;*.jpeg;*.png;*.bmp;*.webp" };
        if (dialog.ShowDialog(this) != true) return;
        _workingWallpaper ??= new WallpaperState { Name = "AI 桌面" };
        _workingWallpaper.BackgroundImagePath = dialog.FileName;
        _workingWallpaper.BackgroundAssetId = null;
        _workingWallpaper.BackgroundMode = WallpaperBackgroundMode.Image;
        _pendingLocalBackgroundPath = dialog.FileName;
        BackgroundStatusText.Text = "图片仅在本地降采样分析，不会上传文件、路径或文件名。";
    }

    private void UseGradient_Click(object sender, RoutedEventArgs e)
    {
        _pendingLocalBackgroundPath = null;
        _workingWallpaper ??= new WallpaperState { Name = "AI 桌面" };
        _workingWallpaper.BackgroundImagePath = null;
        _workingWallpaper.BackgroundAssetId = null;
        _workingWallpaper.BackgroundMode = WallpaperBackgroundMode.LinearGradient;
        PromptTextBox.Text = $"{PromptTextBox.Text.Trim()}，使用协调的本地线性渐变背景";
        BackgroundStatusText.Text = "使用本地线性渐变，不调用图片生成 API。";
    }

    private async void Generate_Click(object sender, RoutedEventArgs e) => await GenerateAsync(optimizeOnly: false);
    private async void OptimizeLayout_Click(object sender, RoutedEventArgs e) => await GenerateAsync(optimizeOnly: true);

    private async Task GenerateAsync(bool optimizeOnly)
    {
        if (!optimizeOnly && string.IsNullOrWhiteSpace(PromptTextBox.Text)) return;
        _cancellation?.Cancel();
        _cancellation = new CancellationTokenSource();
        SetGenerating(true);
        try
        {
            AiProviderConfig? provider = AiProviderRegistry.GetDefaultProvider();
            if (provider == null)
            {
                StatusText.Text = "尚未配置可用的 AI Provider。";
                return;
            }
            if (optimizeOnly)
            {
                if (_workingWallpaper == null)
                {
                    StatusText.Text = "当前没有可优化的壁纸。";
                    return;
                }
                WallpaperLayoutOptimizationResult optimized = await new WallpaperLayoutOptimizationService().OptimizeAsync(
                    _workingWallpaper,
                    provider,
                    preview => CloudConsentService.ShowInteractiveConsentAsync(this, preview),
                    _cancellation.Token);
                if (!optimized.IsSuccess || optimized.Draft == null)
                {
                    StatusText.Text = optimized.Error;
                    return;
                }
                Draft = optimized.Draft;
                _workingWallpaper = Clone(Draft);
                _configurationPlan = null;
                if (!PrepareExactDraft()) return;
                RenderPreview(Draft);
                DesignSummaryText.Text = optimized.Summary;
                StatusText.Text = optimized.UsedLocalFallback
                    ? $"已使用本地安全布局：{optimized.AiError}"
                    : "布局已优化；元素内容、ID 和数据源保持不变。";
                ApplyEditorButton.IsEnabled = SaveDesktopButton.IsEnabled = true;
                return;
            }

            string intent = optimizeOnly
                ? $"只优化排版并保留现有内容语义。{PromptTextBox.Text.Trim()}"
                : PromptTextBox.Text.Trim();
            var result = await _designService.CreateDraftAsync(
                intent,
                _workingWallpaper,
                provider,
                preview => CloudConsentService.ShowInteractiveConsentAsync(this, preview),
                _cancellation.Token,
                _pendingLocalBackgroundPath);
            if (!result.IsSuccess || result.Draft == null || result.ConfigurationPlan == null)
            {
                StatusText.Text = result.Error;
                return;
            }

            Draft = result.Draft;
            _workingWallpaper = Clone(Draft);
            _configurationPlan = result.ConfigurationPlan;
            if (!PrepareExactDraft()) return;
            RenderPreview(Draft);
            string summary = _configurationPlan.Wallpaper?.ReasoningSummary ?? _configurationPlan.Summary;
            DesignSummaryText.Text = result.Warnings.Count == 0
                ? summary
                : $"{summary}\n{string.Join("\n", result.Warnings.Select(warning => $"• {warning}"))}";
            StatusText.Text = "草稿已生成。当前真实壁纸配置尚未修改。";
            ApplyEditorButton.IsEnabled = SaveDesktopButton.IsEnabled = true;
        }
        catch (OperationCanceledException)
        {
            StatusText.Text = "已停止生成，真实配置未修改。";
        }
        catch (Exception ex)
        {
            StatusText.Text = $"生成失败：{ex.Message}";
        }
        finally
        {
            SetGenerating(false);
        }
    }

    private void RenderPreview(WallpaperState draft)
    {
        Size previewSize = WallpaperPreviewSizeCalculator.Fit(
            draft.DesignWidth,
            draft.DesignHeight,
            960,
            540);
        int width = (int)previewSize.Width;
        int height = (int)previewSize.Height;
        ImageSource? background = null;
        string path = WallpaperService.ResolveAssetPath(draft.BackgroundImagePath, draft.BackgroundAssetId);
        if (!string.IsNullOrEmpty(path))
            background = BitmapFrame.Create(new Uri(path), BitmapCreateOptions.IgnoreImageCache, BitmapCacheOption.OnLoad);
        var visual = new DrawingVisual();
        using (var context = visual.RenderOpen())
            WallpaperPreviewRenderer.DrawWallpaperPreview(context, draft, new Size(width, height), background);
        var bitmap = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(visual);
        bitmap.Freeze();
        PreviewImage.Source = bitmap;
    }

    private void ApplyToEditor_Click(object sender, RoutedEventArgs e)
    {
        if (Draft == null) return;
        DialogResult = true;
        Close();
    }

    private async void SaveDesktop_Click(object sender, RoutedEventArgs e)
    {
        if (Draft == null || _prepared == null) return;
        var result = await new AiConfigurationApplyService().ApplyPreparedAsync(
            _prepared,
            new AiConfigurationApplyOptions
            {
                UserApproved = true,
                SelectedComponents = _prepared.Diff.Select(item => item.SelectionKey).ToHashSet(StringComparer.Ordinal)
            });
        StatusText.Text = result.Message;
        if (!result.IsSuccess) return;
        SavedAndApplied = true;
        ToastManager.Show("AI 桌面", result.Message, ToastType.Success);
        DialogResult = true;
        Close();
    }

    private void Stop_Click(object sender, RoutedEventArgs e) => _cancellation?.Cancel();

    private void Cancel_Click(object sender, RoutedEventArgs e)
    {
        _cancellation?.Cancel();
        DialogResult = false;
        Close();
    }

    private void SetGenerating(bool generating)
    {
        GenerationProgress.Visibility = generating ? Visibility.Visible : Visibility.Collapsed;
        StopButton.Visibility = generating ? Visibility.Visible : Visibility.Collapsed;
        GenerateButton.IsEnabled = !generating;
    }

    private bool PrepareExactDraft()
    {
        if (Draft == null) return false;
        AiConfigurationPreparationResult result = _preparationService.PrepareExactWallpaper(
            Draft,
            new DefaultAiConfigurationBackend().CaptureState(),
            AiSetupMode.WallpaperOnly,
            _pendingLocalBackgroundPath);
        if (!result.IsSuccess || result.Prepared == null)
        {
            StatusText.Text = result.Error;
            return false;
        }
        _prepared = result.Prepared;
        return true;
    }

    private static WallpaperState Clone(WallpaperState state)
    {
        string json = JsonSerializer.Serialize(state);
        return JsonSerializer.Deserialize<WallpaperState>(json)!;
    }
}
