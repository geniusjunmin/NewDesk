using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using NewDesk.Dialogs;
using NewDesk.Models;
using NewDesk.Models.DynamicData;
using NewDesk.Services;
using NewDesk.Services.Ai;
using NewDesk.Services.DynamicData;

namespace NewDesk.Views;

public partial class DynamicInfoView : UserControl
{
    private List<DynamicDataSource> _sources = [];
    private readonly string? _initialSourceId;

    public DynamicInfoView() : this(null)
    {
    }

    public DynamicInfoView(string? initialSourceId)
    {
        _initialSourceId = initialSourceId;
        InitializeComponent();
        Loaded += (_, _) => LoadSources();
    }

    private void LoadSources()
    {
        _sources = DynamicDataService.LoadSources();
        RefreshCards();
    }

    private void RefreshCards()
    {
        var cards = _sources
            .OrderByDescending(source => string.Equals(source.Id, _initialSourceId, StringComparison.Ordinal))
            .Select(SourceCardViewModel.Create)
            .ToList();
        SourceCardsItemsControl.ItemsSource = cards;
        bool isEmpty = cards.Count == 0;
        EmptyStateBorder.Visibility = isEmpty ? Visibility.Visible : Visibility.Collapsed;
        SavedSourcesPanel.Visibility = isEmpty ? Visibility.Collapsed : Visibility.Visible;
    }

    private void AddDynamicDataButton_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new AddDynamicDataDialog { Owner = Window.GetWindow(this) };
        if (dialog.ShowDialog() == true)
            HandleAddChoice(dialog.SelectedChoice);
    }

    private void EmptyWebSelectionButton_Click(object sender, RoutedEventArgs e) =>
        OpenWebDataPickerReview();

    private void EmptyAiButton_Click(object sender, RoutedEventArgs e) =>
        HandleAddChoice(AddDynamicDataChoice.AiText);

    private void HandleAddChoice(AddDynamicDataChoice choice)
    {
        if (choice == AddDynamicDataChoice.AdvancedApi)
        {
            OpenNewAdvancedSource();
            return;
        }
        switch (choice)
        {
            case AddDynamicDataChoice.Weather:
                AddWeatherSource();
                break;
            case AddDynamicDataChoice.WebSelection:
                OpenWebDataPickerReview();
                break;
            case AddDynamicDataChoice.AiText:
                AddAiTextSource();
                break;
            case AddDynamicDataChoice.AdvancedApi:
                ToastManager.Show("高级 API", "高级数据源编辑器将在这里打开。", ToastType.Info);
                break;
        }
    }

    private void OpenWebDataPicker()
    {
        var picker = new WebDataPickerWindow { Owner = Window.GetWindow(this) };
        if (picker.ShowDialog() != true || picker.SelectedElement == null) return;
        ToastManager.Show(
            "已选取网页数据",
            string.IsNullOrWhiteSpace(picker.SelectedElement.SelectedText)
                ? "已选取网页元素，下一步将自动分析稳定获取方式。"
                : $"已选取：{picker.SelectedElement.SelectedText}",
            ToastType.Success);
    }

    private void AddWeatherSource()
    {
        var input = new InputDialog("快捷添加天气", "输入城市名称：", "London")
        {
            Owner = Window.GetWindow(this)
        };
        if (input.ShowDialog() != true) return;

        DynamicDataSource source = BuiltInDynamicDataPresetFactory.CreateWeather(input.InputText);
        _sources.Add(source);
        if (!SaveSources("天气动态信息已添加。"))
            _sources.Remove(source);
    }

    private void AddAiTextSource()
    {
        var input = new InputDialog("AI 生成信息", "描述希望 AI 定期生成的内容：", "给我一句简短的今日专注提示")
        {
            Owner = Window.GetWindow(this)
        };
        if (input.ShowDialog() != true) return;

        var provider = AiProviderRegistry.GetDefaultProvider();
        var source = new DynamicDataSource
        {
            Name = "AI 信息",
            Type = DynamicDataSourceType.AiText,
            Recipe = new DynamicExtractionRecipe
            {
                AcquisitionKind = DynamicDataAcquisitionKind.AiText,
                ExtractionKind = DynamicDataExtractionKind.Raw
            },
            AiProviderId = provider?.ProviderId,
            AiPrompt = input.InputText.Trim(),
            RefreshIntervalMinutes = 15,
            CacheTtlMinutes = 15
        };
        _sources.Add(source);
        if (!SaveSources("AI 动态信息已添加。后台 Cloud 请求仍需在高级设置中明确授权。"))
            _sources.Remove(source);
    }

    private async void RefreshSourceButton_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: DynamicDataSource source } button) return;
        button.IsEnabled = false;
        string originalContent = button.Content?.ToString() ?? "刷新";
        button.Content = "刷新中…";
        try
        {
            string value = await DynamicDataService.FetchValueAsync(source, forceRefresh: true);
            RefreshCards();
            ToastManager.Show(
                value == "——" ? "刷新失败" : "刷新成功",
                value == "——" ? source.LastError ?? "未能获取数据。" : $"{source.Name}：{value}",
                value == "——" ? ToastType.Error : ToastType.Success);
        }
        catch (Exception ex)
        {
            ToastManager.Show("刷新失败", ex.Message, ToastType.Error);
        }
        finally
        {
            button.IsEnabled = true;
            button.Content = originalContent;
        }
    }

    private void AddToDesktopButton_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: DynamicDataSource source }) return;
        ToastManager.Show("添加到桌面", $"已选择“{source.Name}”，将在壁纸集成阶段打开当前桌面编辑器。", ToastType.Info);
    }

    private void EditSourceButton_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: DynamicDataSource source }) return;
        if (ShouldRepair(source))
        {
            RepairSource(source);
            return;
        }
        ToastManager.Show("编辑动态信息", $"将打开“{source.Name}”的高级设置。", ToastType.Info);
    }

    private void MoreSourceButton_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: DynamicDataSource source } button) return;

        var menu = new ContextMenu { PlacementTarget = button, Placement = PlacementMode.Bottom };
        var advanced = new MenuItem { Header = ShouldRepair(source) ? "重新选择" : "高级设置", Tag = source };
        advanced.Click += (_, _) =>
        {
            if (ShouldRepair(source)) RepairSource(source);
            else OpenAdvancedEditor(source);
        };
        var delete = new MenuItem { Header = "删除", Tag = source };
        delete.Click += (_, _) => DeleteSource(source);
        menu.Items.Add(advanced);
        menu.Items.Add(new Separator());
        menu.Items.Add(delete);
        menu.IsOpen = true;
    }

    private void EditSource(DynamicDataSource source) =>
        ToastManager.Show("高级设置", $"将打开“{source.Name}”的高级数据源编辑器。", ToastType.Info);

    private void RepairSource(DynamicDataSource source)
    {
        string? initialUrl = source.SourcePageUrl;
        if (string.IsNullOrWhiteSpace(initialUrl)) initialUrl = source.Recipe?.RequestUrl;
        if (string.IsNullOrWhiteSpace(initialUrl)) initialUrl = source.Url;
        var picker = new WebDataPickerWindow(initialUrl) { Owner = Window.GetWindow(this) };
        if (picker.ShowDialog() != true || picker.SelectedElement == null ||
            picker.DiscoveryResult?.RecommendedCandidate == null) return;

        DynamicDataDiscoveryCandidate candidate = picker.DiscoveryResult.RecommendedCandidate;
        DynamicDataSourceRepairService.ApplyVerifiedRepair(
            source,
            picker.SelectedElement,
            candidate,
            DateTime.Now);
        SaveSources("动态信息获取方式已更新，桌面绑定保持不变。");
    }

    private static bool ShouldRepair(DynamicDataSource source) =>
        source.Health is DynamicDataSourceHealth.Broken or DynamicDataSourceHealth.Degraded &&
        (source.Recipe?.AcquisitionKind is DynamicDataAcquisitionKind.StaticHtml or DynamicDataAcquisitionKind.BrowserDom ||
         !string.IsNullOrWhiteSpace(source.SourcePageUrl));

    private void DeleteSource(DynamicDataSource source)
    {
        var confirm = new ConfirmDialog("删除动态信息", $"确定删除“{source.Name}”吗？", isDanger: true)
        {
            Owner = Window.GetWindow(this)
        };
        if (confirm.ShowDialog() != true) return;

        int index = _sources.IndexOf(source);
        if (index < 0) return;
        _sources.RemoveAt(index);
        if (!SaveSources("动态信息已删除。"))
            _sources.Insert(index, source);
    }

    private bool SaveSources(string successMessage)
    {
        OperationResult result = DynamicDataService.SaveSources(_sources);
        if (!result.IsSuccess)
        {
            ToastManager.Show("保存失败", result.Message, ToastType.Error);
            RefreshCards();
            return false;
        }

        RefreshCards();
        ToastManager.Show("已保存", successMessage, ToastType.Success);
        return true;
    }

    private void OpenWebDataPickerReview()
    {
        var picker = new WebDataPickerWindow { Owner = Window.GetWindow(this) };
        if (picker.ShowDialog() != true || picker.SelectedElement == null ||
            picker.DiscoveryResult?.RecommendedCandidate == null) return;

        var review = new DynamicDataReviewDialog(picker.SelectedElement, picker.DiscoveryResult)
        {
            Owner = Window.GetWindow(this)
        };
        if (review.ShowDialog() != true || review.ResultSource == null) return;

        DynamicDataSource source = review.ResultSource;
        _sources.Add(source);
        if (!SaveSources("动态信息已保存。"))
        {
            _sources.Remove(source);
            return;
        }
        if (review.AddToDesktop) AddSourceToDesktop(source);
    }

    private void AddToDesktopReviewButton_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: DynamicDataSource source }) AddSourceToDesktop(source);
    }

    private void EditAdvancedButton_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: DynamicDataSource source }) return;
        if (ShouldRepair(source)) RepairSource(source);
        else OpenAdvancedEditor(source);
    }

    private void OpenNewAdvancedSource()
    {
        var editor = new AdvancedDataSourceEditorWindow { Owner = Window.GetWindow(this) };
        if (editor.ShowDialog() != true || editor.ResultSource == null) return;
        _sources.Add(editor.ResultSource);
        if (!SaveSources("高级动态信息已保存。")) _sources.Remove(editor.ResultSource);
    }

    private void OpenAdvancedEditor(DynamicDataSource source)
    {
        var editor = new AdvancedDataSourceEditorWindow(source) { Owner = Window.GetWindow(this) };
        if (editor.ShowDialog() != true || editor.ResultSource == null) return;
        int index = _sources.IndexOf(source);
        if (index < 0) return;
        _sources[index] = editor.ResultSource;
        if (!SaveSources("动态信息设置已更新。")) _sources[index] = source;
    }

    private void AddSourceToDesktop(DynamicDataSource source)
    {
        List<WallpaperState> wallpapers = WallpaperService.LoadWallpapers();
        var settings = SettingsService.LoadSettings();
        WallpaperDynamicDataIntegrationResult integration = WallpaperDynamicDataIntegrationService.Add(
            wallpapers,
            settings.CurrentWallpaperName,
            source);
        if (!integration.IsSuccess || integration.Wallpaper == null)
        {
            ToastManager.Show("无法添加到桌面", integration.Error, ToastType.Error);
            return;
        }

        OperationResult saveResult = WallpaperService.SaveWallpapers(wallpapers);
        if (!saveResult.IsSuccess)
        {
            integration.Wallpaper.TextElements.Remove(integration.Element!);
            ToastManager.Show("无法保存壁纸", saveResult.Message, ToastType.Error);
            return;
        }

        ToastManager.Show("已添加到桌面", $"“{source.Name}”已绑定到当前壁纸。", ToastType.Success);
        var editor = new WallpaperEditorWindow(integration.Wallpaper)
        {
            Owner = Window.GetWindow(this)
        };
        editor.ShowDialog();
    }

    public sealed class SourceCardViewModel
    {
        public required DynamicDataSource Source { get; init; }
        public required string Icon { get; init; }
        public required string Name { get; init; }
        public required string Value { get; init; }
        public required string Domain { get; init; }
        public required string UpdatedText { get; init; }
        public required string StatusText { get; init; }
        public required Brush StatusBrush { get; init; }
        public required string PrimaryActionText { get; init; }

        public static SourceCardViewModel Create(DynamicDataSource source)
        {
            DynamicDataSourceHealth health = ResolveHealth(source);
            return new SourceCardViewModel
            {
                Source = source,
                Icon = ResolveIcon(source),
                Name = string.IsNullOrWhiteSpace(source.Name) ? "未命名动态信息" : source.Name,
                Value = string.IsNullOrWhiteSpace(source.LastCachedValue) ? "等待首次刷新" : source.LastCachedValue,
                Domain = ResolveDomain(source),
                UpdatedText = FormatRelativeTime(source.LastSuccessfulTime ?? source.LastCachedTime),
                StatusText = health switch
                {
                    DynamicDataSourceHealth.Healthy => "正常",
                    DynamicDataSourceHealth.Degraded => "暂用缓存",
                    DynamicDataSourceHealth.Broken => "需要修复",
                    DynamicDataSourceHealth.NeedsLogin => "需要登录",
                    _ => "尚未验证"
                },
                StatusBrush = health switch
                {
                    DynamicDataSourceHealth.Healthy => Brushes.MediumSeaGreen,
                    DynamicDataSourceHealth.Degraded => Brushes.Goldenrod,
                    DynamicDataSourceHealth.Broken => Brushes.IndianRed,
                    DynamicDataSourceHealth.NeedsLogin => Brushes.DarkOrange,
                    _ => Brushes.SlateGray
                },
                PrimaryActionText = health is DynamicDataSourceHealth.Broken or DynamicDataSourceHealth.Degraded &&
                    (source.Recipe?.AcquisitionKind is DynamicDataAcquisitionKind.StaticHtml or DynamicDataAcquisitionKind.BrowserDom ||
                     !string.IsNullOrWhiteSpace(source.SourcePageUrl))
                    ? "重新选择"
                    : "编辑"
            };
        }

        private static DynamicDataSourceHealth ResolveHealth(DynamicDataSource source)
        {
            if (source.Health != DynamicDataSourceHealth.Unknown) return source.Health;
            if (!string.IsNullOrWhiteSpace(source.LastError))
                return string.IsNullOrWhiteSpace(source.LastCachedValue)
                    ? DynamicDataSourceHealth.Broken
                    : DynamicDataSourceHealth.Degraded;
            return source.LastSuccessfulTime.HasValue
                ? DynamicDataSourceHealth.Healthy
                : DynamicDataSourceHealth.Unknown;
        }

        private static string ResolveIcon(DynamicDataSource source)
        {
            if (source.Type == DynamicDataSourceType.AiText ||
                source.Recipe?.AcquisitionKind == DynamicDataAcquisitionKind.AiText) return "✨";
            if (source.Name.Contains("天气", StringComparison.OrdinalIgnoreCase)) return "🌤";
            if (source.Recipe?.AcquisitionKind is DynamicDataAcquisitionKind.StaticHtml or DynamicDataAcquisitionKind.BrowserDom)
                return "🌐";
            return "📊";
        }

        private static string ResolveDomain(DynamicDataSource source)
        {
            string? url = source.Recipe?.RequestUrl;
            if (string.IsNullOrWhiteSpace(url)) url = source.SourcePageUrl;
            if (string.IsNullOrWhiteSpace(url)) url = source.Url;
            if (Uri.TryCreate(url, UriKind.Absolute, out Uri? uri)) return uri.Host;
            return source.Type == DynamicDataSourceType.AiText ? "AI" : "本地配置";
        }

        private static string FormatRelativeTime(DateTime? time)
        {
            if (!time.HasValue) return "尚未更新";
            TimeSpan age = DateTime.Now - time.Value;
            if (age.TotalSeconds < 60) return "刚刚";
            if (age.TotalMinutes < 60) return $"{Math.Max(1, (int)age.TotalMinutes)} 分钟前";
            if (age.TotalHours < 24) return $"{Math.Max(1, (int)age.TotalHours)} 小时前";
            if (age.TotalDays < 7) return $"{Math.Max(1, (int)age.TotalDays)} 天前";
            return time.Value.ToString("yyyy-MM-dd");
        }
    }
}
