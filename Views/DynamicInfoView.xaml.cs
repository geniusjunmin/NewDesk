using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using NewDesk.Models;
using NewDesk.Services;
using NewDesk.Dialogs;
using NewDesk.Services.Ai;
using NewDesk.Services.Ai.Configuration;
using NewDesk.Services.Security;

namespace NewDesk.Views;

public partial class DynamicInfoView : UserControl
{
    private List<DynamicDataSource> _sources = new();
    private DynamicDataSource? _selectedSource;
    private string _selectedPreset = "Weather";
    private readonly string? _initialSourceId;

    public DynamicInfoView() : this(null)
    {
    }

    public DynamicInfoView(string? initialSourceId)
    {
        _initialSourceId = initialSourceId;
        InitializeComponent();
        Loaded += DynamicInfoView_Loaded;
    }

    private void DynamicInfoView_Loaded(object sender, RoutedEventArgs e)
    {
        LoadSources();
    }

    private void LoadSources()
    {
        _sources = DynamicDataService.LoadSources();
        AiTextProviderComboBox.ItemsSource = AiProviderRegistry.GetAllProviders().Where(provider => provider.IsEnabled).ToList();
        if (_sources.Count == 0)
        {
            _sources = DynamicDataService.GetDefaultPresets();
            DynamicDataService.SaveSources(_sources);
        }

        if (_sources.Count > 0)
        {
            _selectedSource = _sources.FirstOrDefault(source =>
                string.Equals(source.Id, _initialSourceId, StringComparison.Ordinal)) ?? _sources[0];
            SourceListBox.ItemsSource = _sources;
            SourceListBox.SelectedItem = _selectedSource;
            PopulateSourceToUI(_selectedSource);
        }
    }

    private void PopulateSourceToUI(DynamicDataSource source)
    {
        _selectedPreset = "Custom";
        SourceTypeComboBox.SelectedIndex = source.Type == DynamicDataSourceType.AiText ? 1 : 0;
        SourceNameTextBox.Text = source.Name;
        ApiUrlTextBox.Text = source.Url;
        UpdateModeComboBox.SelectedIndex = source.UpdateMode switch
        {
            DynamicDataUpdateMode.HttpPolling => 1,
            DynamicDataUpdateMode.ServerSentEvents => 2,
            DynamicDataUpdateMode.WebSocket => 3,
            _ => 0
        };
        HttpRefreshSecondsTextBox.Text = Math.Max(2, source.RefreshIntervalSeconds).ToString();
        WebSocketSubscribeMessageTextBox.Text = source.WebSocketSubscribeMessage;
        ApiRegexTextBox.Text = source.ExtractionRule;
        ExtractionTypeComboBox.SelectedIndex = source.ExtractionType switch
        {
            "Regex" => 1,
            "Raw" => 2,
            _ => 0
        };
        ApiPrefixTextBox.Text = source.FormatPrefix;
        ApiSuffixTextBox.Text = source.FormatSuffix;
        TransformModeComboBox.SelectedIndex = source.TransformMode switch
        {
            DynamicDataTransformMode.ByteSize => 1,
            DynamicDataTransformMode.Script => 2,
            _ => 0
        };
        ApiFormattingTextBox.Text = source.TransformScript;
        AiTextProviderComboBox.SelectedValue = source.AiProviderId;
        AiTextModelTextBox.Text = source.AiModelId ?? string.Empty;
        AiTextPromptTextBox.Text = source.AiPrompt ?? string.Empty;
        AiTextRefreshTextBox.Text = source.RefreshIntervalMinutes.ToString();
        AiTextCacheTtlTextBox.Text = source.CacheTtlMinutes.ToString();
        AiTextAllowBackgroundCloudCheckBox.IsChecked = source.AllowBackgroundCloudRequests;
        UpdateSourceTypePanels();
        PreviewResultText.Text = !string.IsNullOrEmpty(source.LastCachedValue) ? source.LastCachedValue : "点击“测试连接”查看 API 返回数据";
    }

    private void SyncUIToSource(DynamicDataSource source)
    {
        source.Name = string.IsNullOrWhiteSpace(SourceNameTextBox.Text) ? "未命名数据源" : SourceNameTextBox.Text.Trim();
        source.Type = SourceTypeComboBox.SelectedIndex == 1 ? DynamicDataSourceType.AiText : DynamicDataSourceType.Http;
        source.Url = ApiUrlTextBox.Text.Trim();
        source.UpdateMode = UpdateModeComboBox.SelectedIndex switch
        {
            1 => DynamicDataUpdateMode.HttpPolling,
            2 => DynamicDataUpdateMode.ServerSentEvents,
            3 => DynamicDataUpdateMode.WebSocket,
            _ => DynamicDataUpdateMode.Auto
        };
        source.RefreshIntervalSeconds = int.TryParse(HttpRefreshSecondsTextBox.Text, out int refreshSeconds)
            ? Math.Max(2, refreshSeconds)
            : 60;
        source.WebSocketSubscribeMessage = WebSocketSubscribeMessageTextBox.Text.Trim();
        source.ExtractionRule = ApiRegexTextBox.Text.Trim();
        source.ExtractionType = (ExtractionTypeComboBox.SelectedItem as ComboBoxItem)?.Tag as string ?? "JsonPath";
        source.FormatPrefix = ApiPrefixTextBox.Text;
        source.FormatSuffix = ApiSuffixTextBox.Text;
        source.TransformMode = GetSelectedTransformMode();
        source.TransformScript = ApiFormattingTextBox.Text.Trim();
        source.AiProviderId = AiTextProviderComboBox.SelectedValue as string;
        source.AiModelId = string.IsNullOrWhiteSpace(AiTextModelTextBox.Text) ? null : AiTextModelTextBox.Text.Trim();
        source.AiPrompt = string.IsNullOrWhiteSpace(AiTextPromptTextBox.Text) ? null : AiTextPromptTextBox.Text.Trim();
        source.RefreshIntervalMinutes = int.TryParse(AiTextRefreshTextBox.Text, out int refresh) ? Math.Max(0, refresh) : 0;
        source.CacheTtlMinutes = int.TryParse(AiTextCacheTtlTextBox.Text, out int ttl) ? Math.Max(1, ttl) : 15;
        source.AllowBackgroundCloudRequests = AiTextAllowBackgroundCloudCheckBox.IsChecked == true;
    }

    private void PresetCard_Click(object sender, MouseButtonEventArgs e)
    {
        if (sender is Border border && border.Tag is string tag)
        {
            _selectedPreset = tag;
            if (tag == "Weather")
            {
                var weather = BuiltInDynamicDataPresetFactory.CreateWeather("Beijing");
                ApiUrlTextBox.Text = weather.Url;
                ApiRegexTextBox.Text = weather.ExtractionRule;
                ExtractionTypeComboBox.SelectedIndex = 0;
                ApiPrefixTextBox.Text = "北京：";
                ApiSuffixTextBox.Text = "°C";
            }
            else if (tag == "Crypto")
            {
                ApiUrlTextBox.Text = "https://api.coindesk.com/v1/bpi/currentprice.json";
                ApiRegexTextBox.Text = "$.bpi.USD.rate";
                ExtractionTypeComboBox.SelectedIndex = 0;
                ApiPrefixTextBox.Text = "BTC: $";
                ApiSuffixTextBox.Text = "";
            }
            else
            {
                SimpleModePanel.Visibility = Visibility.Visible;
            }
        }
    }

    private async void TestApiButton_Click(object sender, RoutedEventArgs e)
    {
        TestApiButton.IsEnabled = false;
        TestApiButton.Content = "⟳ 正在测试...";
        PreviewResultText.Text = "正在连接 API 服务...";

        try
        {
            string city = CityTextBox.Text.Trim();
            if (string.IsNullOrEmpty(city)) city = "Beijing";

            string url = _selectedPreset == "Weather"
                ? $"https://wttr.in/{city}?format=j1"
                : ApiUrlTextBox.Text.Trim();

            if (string.IsNullOrEmpty(url))
            {
                ToastManager.Show("提示", "请输入有效的 API URL。", ToastType.Warning);
                return;
            }

            var tempSource = new DynamicDataSource
            {
                Name = "Test Source",
                Url = url,
                UpdateMode = _selectedSource?.UpdateMode ?? DynamicDataUpdateMode.Auto,
                RefreshIntervalSeconds = int.TryParse(HttpRefreshSecondsTextBox.Text, out int refreshSeconds)
                    ? Math.Max(2, refreshSeconds)
                    : 60,
                WebSocketSubscribeMessage = WebSocketSubscribeMessageTextBox.Text.Trim(),
                ExtractionType = (ExtractionTypeComboBox.SelectedItem as ComboBoxItem)?.Tag as string ?? "JsonPath",
                ExtractionRule = ApiRegexTextBox.Text.Trim(),
                FormatPrefix = ApiPrefixTextBox.Text,
                FormatSuffix = ApiSuffixTextBox.Text,
                TransformMode = GetSelectedTransformMode(),
                TransformScript = ApiFormattingTextBox.Text.Trim(),
                Method = _selectedSource?.Method ?? "GET",
                Headers = _selectedSource != null ? new Dictionary<string, string>(_selectedSource.Headers) : new(),
                SecretHeaders = _selectedSource != null ? new Dictionary<string, string>(_selectedSource.SecretHeaders) : new()
            };

            DynamicDataUpdateMode resolvedMode = DynamicDataRefreshCoordinator.ResolveUpdateMode(tempSource);
            var result = resolvedMode is DynamicDataUpdateMode.ServerSentEvents or DynamicDataUpdateMode.WebSocket
                ? await DynamicDataService.TestPushSourceAsync(tempSource)
                : await DynamicDataService.TestSourceAsync(tempSource);
            PreviewResultText.Text = result.Success ? result.Value : result.Error;
            if (!result.Success)
            {
                JsonSelectorBorder.Visibility = Visibility.Collapsed;
                ToastManager.Show("连接失败", result.Error, ToastType.Error);
                return;
            }

            try
            {
                if (string.IsNullOrWhiteSpace(result.RawContent))
                {
                    JsonSelectorBorder.Visibility = Visibility.Collapsed;
                    ToastManager.Show("连接成功", "已收到第一条实时推送数据。", ToastType.Success);
                    return;
                }
                using var doc = JsonDocument.Parse(result.RawContent);
                PopulateJsonTree(doc.RootElement);
                JsonSelectorBorder.Visibility = Visibility.Visible;
            }
            catch
            {
                JsonSelectorBorder.Visibility = Visibility.Collapsed;
            }

            ToastManager.Show("连接成功", "已成功提取 API 数据！", ToastType.Success);
        }
        catch (Exception ex)
        {
            PreviewResultText.Text = "无法连接 API，请检查网络或 URL 拼写。";
            ToastManager.Show("错误", $"API 连接异常: {ex.Message}", ToastType.Error);
        }
        finally
        {
            TestApiButton.IsEnabled = true;
            TestApiButton.Content = "测试连接";
        }
    }

    private void PopulateJsonTree(JsonElement element)
    {
        JsonTreeView.Items.Clear();
        var rootItem = CreateJsonTreeNode("$", "$", element);
        JsonTreeView.Items.Add(rootItem);
        rootItem.IsExpanded = true;
    }

    private TreeViewItem CreateJsonTreeNode(string keyName, string fullPath, JsonElement element)
    {
        var item = new TreeViewItem
        {
            Header = $"{keyName} ({element.ValueKind})",
            Tag = fullPath
        };

        if (element.ValueKind == JsonValueKind.Object)
        {
            foreach (var prop in element.EnumerateObject())
            {
                string childPath = fullPath == "$" ? $"$.{prop.Name}" : $"{fullPath}.{prop.Name}";
                item.Items.Add(CreateJsonTreeNode(prop.Name, childPath, prop.Value));
            }
        }
        else if (element.ValueKind == JsonValueKind.Array)
        {
            int index = 0;
            foreach (var arrElem in element.EnumerateArray())
            {
                string childPath = $"{fullPath}[{index}]";
                item.Items.Add(CreateJsonTreeNode($"[{index++}]", childPath, arrElem));
            }
        }
        else
        {
            item.Header = $"{keyName}: {element}";
        }

        return item;
    }

    private void JsonTreeView_SelectedItemChanged(object sender, RoutedPropertyChangedEventArgs<object> e)
    {
        if (JsonTreeView.SelectedItem is TreeViewItem item && item.Tag is string jsonPath)
        {
            ApiRegexTextBox.Text = jsonPath;
            ExtractionTypeComboBox.SelectedIndex = 0;
            ToastManager.Show("自动提取规则", $"已自动填充 JsonPath 提取规则: {jsonPath}", ToastType.Info);
        }
    }

    private void SaveApiConfigButton_Click(object sender, RoutedEventArgs e)
    {
        if (_selectedSource == null)
        {
            _selectedSource = new DynamicDataSource { Name = "未命名数据源" };
            _sources.Add(_selectedSource);
        }

        SyncUIToSource(_selectedSource);

        var res = DynamicDataService.SaveSources(_sources);
        if (res.IsSuccess)
        {
            SourceListBox.ItemsSource = null;
            SourceListBox.ItemsSource = _sources;
            SourceListBox.SelectedItem = _selectedSource;
            ToastManager.Show("配置已保存", "动态信息与 API 规则已成功保存！", ToastType.Success);
        }
        else
        {
            ToastManager.Show("保存失败", $"动态信息保存失败: {res.Message}", ToastType.Error);
        }
    }

    private void SourceTypeComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (HttpSettingsPanel == null) return;
        UpdateSourceTypePanels();
    }

    private void UpdateSourceTypePanels()
    {
        bool isAiText = SourceTypeComboBox.SelectedIndex == 1;
        HttpSettingsPanel.Visibility = isAiText ? Visibility.Collapsed : Visibility.Visible;
        AiTextSettingsPanel.Visibility = isAiText ? Visibility.Visible : Visibility.Collapsed;
        if (isAiText) UpdateAiTextCloudStatus();
    }

    private void AiTextProvider_SelectionChanged(object sender, SelectionChangedEventArgs e) => UpdateAiTextCloudStatus();

    private void UpdateAiTextCloudStatus()
    {
        if (AiTextCloudPermissionStatusText == null) return;
        if (AiTextProviderComboBox.SelectedItem is not NewDesk.Models.Ai.AiProviderConfig provider)
        {
            AiTextCloudPermissionStatusText.Text = "请选择 AI Provider。这里不会显示或读取 API Key。";
            return;
        }
        bool isLocal = NetworkEndpointClassifier.IsLocalEndpoint(provider.BaseUrl);
        var settings = SettingsService.LoadSettings();
        AiTextCloudPermissionStatusText.Text = isLocal
            ? "🏠 本地 AI：最短刷新间隔 1 分钟。"
            : settings.AllowBackgroundCloudRequests
                ? "☁ Cloud：仍需该数据源单独允许后台请求，建议最短 15 分钟。"
                : "⚠ 需要用户授权后台 Cloud AI；保存数据源不会自动开启授权。";
    }

    private async void AiConfigureButton_Click(object sender, RoutedEventArgs e)
    {
        if (_selectedSource == null) return;
        var source = CloneSource(_selectedSource);
        SyncUIToSource(source);
        if (source.Type != DynamicDataSourceType.Http)
        {
            ToastManager.Show("AI 配置", "AI 提取助手仅用于 HTTP API 数据源。", ToastType.Info);
            return;
        }
        var intentDialog = new InputDialog("AI 帮我配置", "描述要提取的数据以及如何转换、计算或格式化：") { Owner = Window.GetWindow(this) };
        if (intentDialog.ShowDialog() != true || string.IsNullOrWhiteSpace(intentDialog.InputText)) return;

        PreviewResultText.Text = "正在获取一次 API 响应并交给 AI 分析...";
        var result = await new DynamicDataAiConfigurationService().ConfigureAsync(
            source,
            intentDialog.InputText,
            AiProviderRegistry.GetDefaultProvider(),
            preview => CloudConsentService.ShowInteractiveConsentAsync(Window.GetWindow(this), preview));
        if (!result.IsSuccess || result.Draft == null)
        {
            PreviewResultText.Text = result.Error;
            ToastManager.Show("AI 配置失败", result.Error, ToastType.Error);
            return;
        }

        SourceNameTextBox.Text = result.Draft.Name;
        ExtractionTypeComboBox.SelectedIndex = result.Draft.ExtractionType switch { "Regex" => 1, "Raw" => 2, _ => 0 };
        ApiRegexTextBox.Text = result.Draft.ExtractionRule;
        ApiPrefixTextBox.Text = result.Draft.FormatPrefix;
        ApiSuffixTextBox.Text = result.Draft.FormatSuffix;
        TransformModeComboBox.SelectedIndex = result.Draft.TransformMode switch
        {
            DynamicDataTransformMode.ByteSize => 1,
            DynamicDataTransformMode.Script => 2,
            _ => 0
        };
        ApiFormattingTextBox.Text = result.Draft.TransformScript;
        PreviewResultText.Text = $"Current: {result.CurrentPreview}\nAI Recommended: {result.RecommendedPreview}\n\n尚未保存，请确认后点击“保存动态信息配置”。";
    }

    private DynamicDataTransformMode GetSelectedTransformMode() => TransformModeComboBox.SelectedIndex switch
    {
        1 => DynamicDataTransformMode.ByteSize,
        2 => DynamicDataTransformMode.Script,
        _ => DynamicDataTransformMode.None
    };

    private void TransformModeComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (TransformScriptPanel == null) return;
        bool showScript = GetSelectedTransformMode() == DynamicDataTransformMode.Script;
        TransformScriptPanel.Visibility = showScript ? Visibility.Visible : Visibility.Collapsed;
    }

    private void UseTransformTemplateButton_Click(object sender, RoutedEventArgs e)
    {
        string template = (TransformTemplateComboBox.SelectedItem as ComboBoxItem)?.Tag as string ?? "unit";
        TransformModeComboBox.SelectedIndex = 2;
        ApiFormattingTextBox.Text = DynamicValueTransformService.GetTemplate(template);
        ToastManager.Show("已插入转换模板", "请根据数据含义修改参数，然后点击“测试连接”验证结果。", ToastType.Info);
    }

    private static DynamicDataSource CloneSource(DynamicDataSource source)
    {
        string json = JsonSerializer.Serialize(source);
        return JsonSerializer.Deserialize<DynamicDataSource>(json)!;
    }

    private void SourceListBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (SourceListBox.SelectedItem is not DynamicDataSource source || ReferenceEquals(source, _selectedSource)) return;
        _selectedSource = source;
        PopulateSourceToUI(source);
    }

    private void NewSourceButton_Click(object sender, RoutedEventArgs e)
    {
        var source = new DynamicDataSource { Name = "新数据源", ExtractionType = "JsonPath" };
        _sources.Add(source);
        SourceListBox.ItemsSource = null;
        SourceListBox.ItemsSource = _sources;
        SourceListBox.SelectedItem = source;
    }

    private void DeleteSourceButton_Click(object sender, RoutedEventArgs e)
    {
        if (_selectedSource == null) return;
        var removed = _selectedSource;
        int removedIndex = _sources.IndexOf(removed);
        _sources.Remove(removed);
        _selectedSource = null;
        var result = DynamicDataService.SaveSources(_sources);
        if (!result.IsSuccess)
        {
            _sources.Insert(Math.Max(0, removedIndex), removed);
            _selectedSource = removed;
            ToastManager.Show("删除失败", result.Message, ToastType.Error);
            return;
        }

        SourceListBox.ItemsSource = null;
        SourceListBox.ItemsSource = _sources;
        if (_sources.Count > 0) SourceListBox.SelectedIndex = 0;
    }
}
