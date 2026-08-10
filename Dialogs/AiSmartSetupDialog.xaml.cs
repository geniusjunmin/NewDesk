using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using NewDesk.Models.Ai.Configuration;
using NewDesk.Services;
using NewDesk.Services.Ai;
using NewDesk.Services.Ai.Configuration;

namespace NewDesk.Dialogs;

public partial class AiSmartSetupDialog : Window
{
    private readonly AiSetupMode _mode;
    private readonly AiConfigurationPlanner _planner = new();
    private readonly AiConfigurationApplyService _applyService = new();
    private CancellationTokenSource? _cancellation;
    private AiConfigurationPlan? _plan;
    private List<ConfigurationDiffItem> _diff = new();

    public AiSmartSetupDialog(AiSetupMode mode, string? initialPrompt = null)
    {
        _mode = mode;
        InitializeComponent();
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
        ShowStep(2);
        try
        {
            var request = new AiConfigurationRequest
            {
                UserIntent = IntentTextBox.Text.Trim(),
                Mode = _mode,
                IncludeWallpaper = true,
                IncludeDynamicData = true,
                Snapshot = AiConfigurationSnapshotBuilder.Build()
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
            var current = SettingsService.LoadSettings();
            _diff = ConfigurationDiffService.Create(current, WindowsStartupService.IsEnabled(), _plan).ToList();
            DiffItemsControl.ItemsSource = _diff;
            PlanTitleText.Text = _plan.Title;
            PlanSummaryText.Text = _plan.Summary;
            RenderWallpaperPreview(_plan);
            PrivacyApprovalCheckBox.Visibility = _diff.Any(item => item.RiskLevel == ConfigurationRiskLevel.High)
                ? Visibility.Visible
                : Visibility.Collapsed;
            ClarificationPanel.Visibility = _plan.NeedsClarification ? Visibility.Visible : Visibility.Collapsed;
            QuestionsText.Text = string.Join(Environment.NewLine, _plan.Questions.Select(question => $"• {question}"));
            ShowStep(3);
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

    private void RenderWallpaperPreview(AiConfigurationPlan plan)
    {
        WallpaperPreviewImage.Source = null;
        WallpaperPreviewText.Visibility = Visibility.Visible;
        if (plan.Wallpaper == null)
        {
            WallpaperPreviewText.Text = "该方案不包含壁纸修改";
            return;
        }

        var settings = SettingsService.LoadSettings();
        var current = WallpaperService.LoadWallpapers().FirstOrDefault(wallpaper =>
            string.Equals(wallpaper.Name, settings.CurrentWallpaperName, StringComparison.Ordinal));
        var sourceIds = DynamicDataService.LoadSources().Select(source => source.Id)
            .Concat(plan.DynamicDataDrafts.Select(draft => draft.DraftRef))
            .Where(id => !string.IsNullOrWhiteSpace(id))
            .Select(id => id!)
            .ToList();
        var layout = WallpaperLayoutEngine.CreateDraft(
            plan.Wallpaper,
            current,
            dataSourceIds: sourceIds);
        if (!layout.IsValid)
        {
            WallpaperPreviewText.Text = $"壁纸预览未通过布局检查：{string.Join("；", layout.Errors)}";
            return;
        }

        const int width = 640;
        const int height = 360;
        ImageSource? background = null;
        string path = WallpaperService.ResolveAssetPath(layout.Draft.BackgroundImagePath, layout.Draft.BackgroundAssetId);
        if (!string.IsNullOrEmpty(path))
            background = BitmapFrame.Create(new Uri(path), BitmapCreateOptions.IgnoreImageCache, BitmapCacheOption.OnLoad);
        var visual = new DrawingVisual();
        using (var context = visual.RenderOpen())
            WallpaperPreviewRenderer.DrawWallpaperPreview(context, layout.Draft, new Size(width, height), background);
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
        if (_plan == null || _plan.NeedsClarification) return;
        ApplyButton.IsEnabled = SafeApplyButton.IsEnabled = false;
        try
        {
            var selected = _diff.Where(item => item.IsSelected).Select(item => item.PropertyName).ToHashSet(StringComparer.Ordinal);
            var result = await _applyService.ApplyAsync(
                _plan,
                _mode,
                new AiConfigurationApplyOptions
                {
                    UserApproved = true,
                    ApplyOnlyLowRisk = applyOnlyLowRisk,
                    PrivacyChangesApproved = PrivacyApprovalCheckBox.IsChecked == true,
                    SelectedProperties = selected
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
