using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using NewDesk.Models;
using NewDesk.Models.Ai.Configuration;
using NewDesk.Services;
using NewDesk.Services.Ai;
using NewDesk.Services.Ai.Configuration;

namespace NewDesk.Dialogs;

public partial class AiSmartSetupDialog : Window
{
    private readonly AiSetupMode _mode;
    private readonly AiConfigurationPlanner _planner = new();
    private readonly AiConfigurationPreparationService _preparationService = new();
    private readonly AiConfigurationApplyService _applyService = new();
    private CancellationTokenSource? _cancellation;
    private AiConfigurationPlan? _plan;
    private PreparedAiConfiguration? _prepared;
    private List<ConfigurationDiffItem> _diff = new();

    public AiSmartSetupDialog(AiSetupMode mode, string? initialPrompt = null)
    {
        _mode = mode;
        InitializeComponent();
        WallpaperAnalysisCheckBox.IsChecked = mode == AiSetupMode.WallpaperOnly;
        DynamicDataAnalysisCheckBox.IsChecked = false;
        IntentTextBox.Text = initialPrompt ?? string.Empty;
        Loaded += (_, _) => RefreshProviderStatus();
        Closed += (_, _) => _cancellation?.Cancel();
    }

    private void RefreshProviderStatus()
    {
        var provider = AiProviderRegistry.GetDefaultProvider();
        if (provider == null)
        {
            ProviderText.Text = "尚未配置 AI。请先在设置中自动寻找本地 AI 或配置 AI 服务。";
            AnalyzeButton.IsEnabled = false;
            return;
        }

        bool isLocal = Services.Security.NetworkEndpointClassifier.IsLocalEndpoint(provider.BaseUrl);
        ProviderText.Text = $"{provider.Name} / {provider.SelectedModel}  ·  {(isLocal ? "🏠 本地" : "☁ Cloud")}";
        AnalyzeButton.IsEnabled = true;
    }

    private void QuickChip_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: string text }) return;
        IntentTextBox.Text = string.IsNullOrWhiteSpace(IntentTextBox.Text)
            ? text
            : $"{IntentTextBox.Text.Trim()}，{text}";
        IntentTextBox.CaretIndex = IntentTextBox.Text.Length;
        IntentTextBox.Focus();
    }

    private async void Analyze_Click(object sender, RoutedEventArgs e) => await GeneratePlanAsync();

    private async Task GeneratePlanAsync()
    {
        if (string.IsNullOrWhiteSpace(IntentTextBox.Text))
        {
            StatusText.Text = "请先描述你希望 NewDesk 如何工作。";
            return;
        }

        _cancellation?.Cancel();
        _cancellation = new CancellationTokenSource();
        bool includeWallpaper = WallpaperAnalysisCheckBox.IsChecked == true;
        bool includeDynamicData = DynamicDataAnalysisCheckBox.IsChecked == true;
        LoadingScopeText.Text = "✓ 应用设置摘要" +
                                (includeWallpaper ? "\n✓ 当前桌面布局摘要\n✓ 显示器尺寸" : string.Empty) +
                                (includeDynamicData ? "\n✓ 动态数据元数据" : string.Empty);
        ShowStep(2);
        try
        {
            var request = new AiConfigurationRequest
            {
                UserIntent = IntentTextBox.Text.Trim(),
                Mode = _mode,
                IncludeWallpaper = includeWallpaper,
                IncludeDynamicData = includeDynamicData,
                Snapshot = AiConfigurationSnapshotFilter.ForRequest(
                    AiConfigurationSnapshotBuilder.Build(),
                    includeWallpaper,
                    includeDynamicData)
            };
            var provider = AiProviderRegistry.GetDefaultProvider();
            var result = await _planner.PlanAsync(
                request,
                provider,
                preview => CloudConsentService.ShowInteractiveConsentAsync(this, preview),
                _cancellation.Token);
            if (!result.IsSuccess || result.Plan == null)
            {
                ShowStep(1);
                StatusText.Text = result.Error;
                return;
            }

            _plan = result.Plan;
            AiConfigurationState current = new DefaultAiConfigurationBackend().CaptureState();
            AiConfigurationPreparationResult preparation = _preparationService.Prepare(
                _plan,
                current,
                _mode,
                AiProviderRegistry.GetAllProviders());
            if (!preparation.IsSuccess || preparation.Prepared == null)
            {
                ShowStep(1);
                StatusText.Text = preparation.Error;
                return;
            }

            _prepared = preparation.Prepared;
            _diff = _prepared.Diff.ToList();
            if (_mode == AiSetupMode.FullSafeAuto)
            {
                foreach (ConfigurationDiffItem item in _diff)
                    item.IsSelected = item.RiskLevel == ConfigurationRiskLevel.Low;
            }
            DiffItemsControl.ItemsSource = _diff;
            PlanTitleText.Text = _plan.Title;
            PlanSummaryText.Text = _prepared.Warnings.Count == 0
                ? _plan.Summary
                : $"{_plan.Summary}\n\n布局提示：\n{string.Join("\n", _prepared.Warnings.Select(warning => $"• {warning}"))}";
            RenderWallpaperPreview(_prepared.PreparedWallpaper);
            PrivacyApprovalCheckBox.Visibility = _diff.Any(item => item.RiskLevel == ConfigurationRiskLevel.High)
                ? Visibility.Visible
                : Visibility.Collapsed;
            ClarificationPanel.Visibility = _plan.NeedsClarification ? Visibility.Visible : Visibility.Collapsed;
            QuestionsText.Text = string.Join(Environment.NewLine, _plan.Questions.Select(question => $"• {question}"));
            ShowStep(3);
            if (_mode == AiSetupMode.FullSafeAuto &&
                !_plan.NeedsClarification &&
                !_diff.Any(item => item.RiskLevel is ConfigurationRiskLevel.Medium or ConfigurationRiskLevel.High))
            {
                await ApplyPlanAsync(applyOnlyLowRisk: true);
            }
        }
        catch (OperationCanceledException)
        {
            ShowStep(1);
            StatusText.Text = "已停止生成，没有修改任何设置。";
        }
        catch (Exception ex)
        {
            ShowStep(1);
            StatusText.Text = $"生成失败：{ex.Message}";
        }
    }

    private void RenderWallpaperPreview(WallpaperState? wallpaper)
    {
        WallpaperPreviewImage.Source = null;
        WallpaperPreviewText.Visibility = Visibility.Visible;
        if (wallpaper == null)
        {
            WallpaperPreviewText.Text = "该方案不包含壁纸修改";
            return;
        }

        Size previewSize = WallpaperPreviewSizeCalculator.Fit(
            wallpaper.DesignWidth,
            wallpaper.DesignHeight,
            640,
            360);
        int width = (int)previewSize.Width;
        int height = (int)previewSize.Height;
        ImageSource? background = null;
        string path = WallpaperService.ResolveAssetPath(wallpaper.BackgroundImagePath, wallpaper.BackgroundAssetId);
        if (!string.IsNullOrEmpty(path))
            background = BitmapFrame.Create(new Uri(path), BitmapCreateOptions.IgnoreImageCache, BitmapCacheOption.OnLoad);
        var visual = new DrawingVisual();
        using (var context = visual.RenderOpen())
            WallpaperPreviewRenderer.DrawWallpaperPreview(context, wallpaper, new Size(width, height), background);
        var bitmap = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(visual);
        bitmap.Freeze();
        WallpaperPreviewImage.Source = bitmap;
        WallpaperPreviewText.Visibility = Visibility.Collapsed;
    }

    private async void AnswerClarification_Click(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(ClarificationAnswerTextBox.Text)) return;
        IntentTextBox.Text += $"\n\n补充回答：{ClarificationAnswerTextBox.Text.Trim()}";
        await GeneratePlanAsync();
    }

    private async void Regenerate_Click(object sender, RoutedEventArgs e) => await GeneratePlanAsync();

    private async void SafeApply_Click(object sender, RoutedEventArgs e)
    {
        await ApplyPlanAsync(applyOnlyLowRisk: true);
    }

    private async void Apply_Click(object sender, RoutedEventArgs e)
    {
        await ApplyPlanAsync(applyOnlyLowRisk: false);
    }

    private async Task ApplyPlanAsync(bool applyOnlyLowRisk)
    {
        if (_plan == null || _prepared == null || _plan.NeedsClarification) return;
        ApplyButton.IsEnabled = SafeApplyButton.IsEnabled = false;
        try
        {
            var selected = _diff.Where(item => item.IsSelected).Select(item => item.SelectionKey).ToHashSet(StringComparer.Ordinal);
            var result = await _applyService.ApplyPreparedAsync(
                _prepared,
                new AiConfigurationApplyOptions
                {
                    UserApproved = true,
                    ApplyOnlyLowRisk = applyOnlyLowRisk,
                    PrivacyChangesApproved = PrivacyApprovalCheckBox.IsChecked == true,
                    SelectedComponents = selected
                });
            StatusText.Text = result.Message;
            if (result.IsSuccess)
            {
                ToastManager.Show("AI 智能设置", result.Message, ToastType.Success);
                DialogResult = true;
                Close();
            }
        }
        finally
        {
            ApplyButton.IsEnabled = SafeApplyButton.IsEnabled = true;
        }
    }

    private void Stop_Click(object sender, RoutedEventArgs e) => _cancellation?.Cancel();

    private void Cancel_Click(object sender, RoutedEventArgs e)
    {
        _cancellation?.Cancel();
        DialogResult = false;
        Close();
    }

    private void ShowStep(int step)
    {
        IntentStepPanel.Visibility = step == 1 ? Visibility.Visible : Visibility.Collapsed;
        LoadingStepPanel.Visibility = step == 2 ? Visibility.Visible : Visibility.Collapsed;
        ReviewStepPanel.Visibility = step == 3 ? Visibility.Visible : Visibility.Collapsed;
        AnalyzeButton.Visibility = step == 1 ? Visibility.Visible : Visibility.Collapsed;
        StopButton.Visibility = step == 2 ? Visibility.Visible : Visibility.Collapsed;
        RegenerateButton.Visibility = step == 3 ? Visibility.Visible : Visibility.Collapsed;
        SafeApplyButton.Visibility = step == 3 && _mode != AiSetupMode.SuggestOnly ? Visibility.Visible : Visibility.Collapsed;
        ApplyButton.Visibility = step == 3 && _mode != AiSetupMode.SuggestOnly ? Visibility.Visible : Visibility.Collapsed;
        StepSubtitleText.Text = step switch
        {
            1 => "告诉 NewDesk 你希望怎么使用电脑",
            2 => "正在生成安全、可撤销的配置方案",
            _ => "AI 推荐方案：确认后才会一次性应用"
        };
    }
}
