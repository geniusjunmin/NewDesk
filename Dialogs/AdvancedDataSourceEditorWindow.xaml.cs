using System.Text;
using System.Windows.Input;
using System.Windows;
using System.Windows.Controls;
using NewDesk.Models;
using NewDesk.Models.DynamicData;
using NewDesk.Services;
using NewDesk.Services.DynamicData;

namespace NewDesk.Dialogs;

public partial class AdvancedDataSourceEditorWindow : Window
{
    private readonly DynamicDataSource _original;
    private CancellationTokenSource? _analysisCancellation;
    public DynamicDataSource? ResultSource { get; private set; }

    public AdvancedDataSourceEditorWindow(DynamicDataSource? source = null)
    {
        InitializeComponent();
        LocalizationService.SetExclude(GeneratedCodeTextBox, true);
        _original = source ?? new DynamicDataSource { Name = "新动态信息", Type = DynamicDataSourceType.Http };
        LoadSource(_original);
    }

    private void LoadSource(DynamicDataSource source)
    {
        DynamicExtractionRecipe recipe = LegacyDynamicDataRecipeAdapter.Resolve(source);
        NameTextBox.Text = source.Name;
        SelectTag(AcquisitionComboBox, recipe.AcquisitionKind.ToString());
        SelectTag(ExtractionComboBox, recipe.ExtractionKind.ToString());
        SelectTag(TransformComboBox, source.TransformMode.ToString());
        UrlTextBox.Text = recipe.RequestUrl;
        RuleTextBox.Text = recipe.ExtractionKind switch
        {
            DynamicDataExtractionKind.JsonPath => recipe.JsonPath,
            DynamicDataExtractionKind.XmlPath => recipe.XmlPath,
            DynamicDataExtractionKind.Regex => recipe.RegexPattern,
            DynamicDataExtractionKind.CssText or DynamicDataExtractionKind.CssAttribute => string.Join(Environment.NewLine, recipe.CssSelectors),
            _ => string.Empty
        } ?? string.Empty;
        AttributeTextBox.Text = recipe.AttributeName ?? string.Empty;
        HeadersTextBox.Text = JoinMap(source.Headers);
        SecretHeadersTextBox.Text = JoinMap(source.SecretHeaders);
        TransformScriptTextBox.Text = source.TransformScript;
        PrefixTextBox.Text = source.FormatPrefix;
        SuffixTextBox.Text = source.FormatSuffix;
        RefreshTextBox.Text = source.RefreshIntervalMinutes.ToString();
        CacheTextBox.Text = source.CacheTtlMinutes.ToString();
        UpdateAcquisitionPanels(recipe.AcquisitionKind);
        UpdateExtractionPanels(recipe.ExtractionKind);
    }

    private void AcquisitionComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!IsLoaded) return;
        UpdateAcquisitionPanels(ReadEnumTag(AcquisitionComboBox, DynamicDataAcquisitionKind.HttpApi));
    }

    private void UpdateAcquisitionPanels(DynamicDataAcquisitionKind kind)
    {
        RequestPanel.Visibility = Visibility.Visible;
    }

    private void ExtractionComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!IsLoaded) return;
        UpdateExtractionPanels(ReadEnumTag(ExtractionComboBox, DynamicDataExtractionKind.Raw));
    }

    private void UpdateExtractionPanels(DynamicDataExtractionKind kind)
    {
        AttributePanel.Visibility = kind == DynamicDataExtractionKind.CssAttribute
            ? Visibility.Visible
            : Visibility.Collapsed;
    }

    private async void AnalyzeButton_Click(object sender, RoutedEventArgs e) => await AnalyzeResponseAsync();

    private async void UrlTextBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter) return;
        e.Handled = true;
        await AnalyzeResponseAsync();
    }

    private async Task AnalyzeResponseAsync()
    {
        ErrorBorder.Visibility = Visibility.Collapsed;
        AnalysisPanel.Visibility = Visibility.Collapsed;
        if (!Uri.TryCreate(UrlTextBox.Text.Trim(), UriKind.Absolute, out Uri? uri) ||
            uri.Scheme is not ("http" or "https"))
        {
            ShowError("请先输入有效的 HTTP 或 HTTPS 数据链接。");
            return;
        }

        _analysisCancellation?.Cancel();
        _analysisCancellation?.Dispose();
        _analysisCancellation = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        AnalyzeButton.IsEnabled = false;
        AnalyzeButton.Content = LocalizationService.Translate("正在分析…");
        try
        {
            DynamicDataSource source = BuildRequestSource();
            OperationResult<ApiResponseInspectionResult> result = await DynamicDataService.InspectHttpResponseAsync(
                source,
                _analysisCancellation.Token);
            if (!result.IsSuccess || result.Value == null)
            {
                ShowError($"分析失败：{result.Message}");
                return;
            }

            ApiResponseInspectionResult inspection = result.Value;
            ResponseTypeText.Text = inspection.FormatName;
            ResponseTree.ItemsSource = inspection.Fields;
            RawPreviewTextBox.Text = inspection.RawPreview;
            SelectedFieldBorder.Visibility = Visibility.Collapsed;
            AnalysisHintText.Text = inspection.Fields.Count == 0
                ? LocalizationService.Translate("没有发现可点选字段，可使用原始响应或手动规则。")
                : LocalizationService.Translate("单击一个字段即可使用");
            AnalysisPanel.Visibility = Visibility.Visible;
        }
        catch (OperationCanceledException)
        {
            ShowError("分析超时，请检查链接或网络后重试。");
        }
        catch (FormatException ex)
        {
            ShowError(ex.Message);
        }
        finally
        {
            AnalyzeButton.IsEnabled = true;
            AnalyzeButton.Content = LocalizationService.Translate("分析并选择字段");
        }
    }

    private DynamicDataSource BuildRequestSource()
    {
        Dictionary<string, string> headers = ParseMap(HeadersTextBox.Text, "普通 Header");
        Dictionary<string, string> secretHeaders = ParseMap(SecretHeadersTextBox.Text, "秘密 Header 引用");
        return new DynamicDataSource
        {
            Name = NameTextBox.Text.Trim(),
            Url = UrlTextBox.Text.Trim(),
            Method = "GET",
            Headers = headers,
            SecretHeaders = secretHeaders,
            Recipe = new DynamicExtractionRecipe
            {
                AcquisitionKind = DynamicDataAcquisitionKind.HttpApi,
                ExtractionKind = DynamicDataExtractionKind.Raw,
                RequestUrl = UrlTextBox.Text.Trim(),
                Method = "GET"
            }
        };
    }

    private void ResponseTree_SelectedItemChanged(object sender, RoutedPropertyChangedEventArgs<object> e)
    {
        if (e.NewValue is not ApiResponseField { IsSelectable: true } field) return;
        SelectTag(AcquisitionComboBox, DynamicDataAcquisitionKind.HttpApi.ToString());
        SelectTag(ExtractionComboBox, field.ExtractionKind.ToString());
        RuleTextBox.Text = field.Rule;
        UpdateExtractionPanels(field.ExtractionKind);
        SelectedFieldText.Text = $"{LocalizationService.Translate("已选择")}：{field.Name} = {field.Preview}";
        SelectedRuleText.Text = $"{LocalizationService.Translate("提取规则")}：{field.Rule}";
        SelectedFieldBorder.Visibility = Visibility.Visible;
    }

    private void SaveButton_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            DynamicDataSource draft = Clone(_original);
            if (string.IsNullOrWhiteSpace(NameTextBox.Text)) throw new FormatException("名称不能为空。");
            draft.Name = NameTextBox.Text.Trim();
            var acquisition = ReadEnumTag(AcquisitionComboBox, DynamicDataAcquisitionKind.HttpApi);
            var extraction = ReadEnumTag(ExtractionComboBox, DynamicDataExtractionKind.Raw);
            var recipe = new DynamicExtractionRecipe
            {
                AcquisitionKind = acquisition,
                ExtractionKind = extraction,
                RequestUrl = UrlTextBox.Text.Trim(),
                Method = "GET",
                JsonPath = extraction == DynamicDataExtractionKind.JsonPath ? RuleTextBox.Text.Trim() : null,
                XmlPath = extraction == DynamicDataExtractionKind.XmlPath ? RuleTextBox.Text.Trim() : null,
                RegexPattern = extraction == DynamicDataExtractionKind.Regex ? RuleTextBox.Text.Trim() : null,
                CssSelectors = extraction is DynamicDataExtractionKind.CssText or DynamicDataExtractionKind.CssAttribute
                    ? Lines(RuleTextBox.Text)
                    : [],
                AttributeName = extraction == DynamicDataExtractionKind.CssAttribute ? AttributeTextBox.Text.Trim() : null
            };
            DynamicExtractionRecipeValidationResult validation = DynamicExtractionRecipeValidator.Validate(recipe);
            if (!validation.IsValid) throw new FormatException(string.Join(" ", validation.Errors));

            draft.Type = acquisition is DynamicDataAcquisitionKind.StaticHtml or DynamicDataAcquisitionKind.BrowserDom
                ? DynamicDataSourceType.WebPage
                : DynamicDataSourceType.Http;
            draft.Recipe = recipe;
            draft.Url = recipe.RequestUrl;
            draft.Method = "GET";
            draft.Headers = ParseMap(HeadersTextBox.Text, "普通 Header");
            draft.SecretHeaders = ParseMap(SecretHeadersTextBox.Text, "秘密 Header 引用");
            draft.ExtractionType = extraction.ToString();
            draft.ExtractionRule = recipe.JsonPath ?? recipe.RegexPattern ?? string.Join(Environment.NewLine, recipe.CssSelectors);
            draft.TransformMode = ReadEnumTag(TransformComboBox, DynamicDataTransformMode.None);
            draft.TransformScript = TransformScriptTextBox.Text.Trim();
            DynamicValueTransformResult transformed = DynamicValueTransformService.Apply(
                string.IsNullOrWhiteSpace(draft.LastCachedValue) ? "100" : draft.LastCachedValue,
                draft.TransformMode,
                draft.TransformScript);
            if (!transformed.IsSuccess) throw new FormatException(transformed.Error);
            draft.FormatPrefix = PrefixTextBox.Text;
            draft.FormatSuffix = SuffixTextBox.Text;
            if (!int.TryParse(RefreshTextBox.Text, out int refresh)) throw new FormatException("刷新分钟必须是整数。");
            draft.RefreshIntervalMinutes = DynamicDataRefreshPolicy.Normalize(draft, refresh, advancedMode: true);
            if (!int.TryParse(CacheTextBox.Text, out int cache) || cache < 0) throw new FormatException("缓存分钟必须是非负整数。");
            draft.CacheTtlMinutes = cache;
            ResultSource = draft;
            DialogResult = true;
            Close();
        }
        catch (Exception ex) when (ex is FormatException or ArgumentException)
        {
            ErrorText.Text = ex.Message;
            ErrorBorder.Visibility = Visibility.Visible;
        }
    }

    private void GeneratedCodeExpander_Expanded(object sender, RoutedEventArgs e)
    {
        string url = UrlTextBox.Text.Replace("\"", "\\\"");
        string introduction = LocalizationService.Translate("仅供理解；NewDesk 运行时使用经过验证的 Recipe DTO。");
        string conclusion = LocalizationService.Translate("然后按界面中的提取规则读取值。");
        GeneratedCodeTextBox.Text = $"// {introduction}\nusing var client = new HttpClient();\nstring content = await client.GetStringAsync(\"{url}\");\n// {conclusion}";
    }

    private void CopyGeneratedCodeButton_Click(object sender, RoutedEventArgs e)
    {
        if (!string.IsNullOrWhiteSpace(GeneratedCodeTextBox.Text)) Clipboard.SetText(GeneratedCodeTextBox.Text);
    }

    private static DynamicDataSource Clone(DynamicDataSource source) => new()
    {
        Id = source.Id, Name = source.Name, Type = source.Type, Recipe = source.Recipe,
        SourcePageUrl = source.SourcePageUrl, SourceDisplayName = source.SourceDisplayName,
        LastValidatedTime = source.LastValidatedTime, Health = source.Health,
        Url = source.Url, Method = source.Method,
        Headers = new(source.Headers), SecretHeaders = new(source.SecretHeaders),
        ExtractionType = source.ExtractionType, ExtractionRule = source.ExtractionRule,
        FormatPrefix = source.FormatPrefix, FormatSuffix = source.FormatSuffix,
        TransformMode = source.TransformMode, TransformScript = source.TransformScript,
        RefreshIntervalMinutes = source.RefreshIntervalMinutes, CacheTtlMinutes = source.CacheTtlMinutes,
        LastCachedValue = source.LastCachedValue, LastCachedTime = source.LastCachedTime,
        LastSuccessfulTime = source.LastSuccessfulTime, LastError = source.LastError, LastErrorTime = source.LastErrorTime
    };

    private static void SelectTag(ComboBox combo, string tag)
    {
        foreach (ComboBoxItem item in combo.Items)
            if (string.Equals(item.Tag?.ToString(), tag, StringComparison.OrdinalIgnoreCase)) { combo.SelectedItem = item; return; }
        combo.SelectedIndex = 0;
    }

    private static T ReadEnumTag<T>(ComboBox combo, T fallback) where T : struct, Enum =>
        Enum.TryParse((combo.SelectedItem as ComboBoxItem)?.Tag?.ToString(), true, out T value) ? value : fallback;
    private static List<string> Lines(string text) => text.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries).Select(value => value.Trim()).Where(value => value.Length > 0).ToList();
    private static string JoinMap(Dictionary<string, string> map) => string.Join(Environment.NewLine, map.Select(pair => $"{pair.Key}={pair.Value}"));
    private static Dictionary<string, string> ParseMap(string text, string label)
    {
        var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (string line in Lines(text))
        {
            int separator = line.IndexOf('=');
            if (separator <= 0 || separator == line.Length - 1) throw new FormatException($"{label} 必须使用 名称=值 格式。");
            result[line[..separator].Trim()] = line[(separator + 1)..].Trim();
        }
        return result;
    }

    private void ShowError(string message)
    {
        ErrorText.Text = message;
        ErrorBorder.Visibility = Visibility.Visible;
    }
}
