using System.Windows;
using System.Windows.Controls;
using NewDesk.Models;
using NewDesk.Models.DynamicData;
using NewDesk.Services;
using NewDesk.Services.DynamicData;

namespace NewDesk.Dialogs;

public partial class DynamicDataReviewDialog : Window
{
    private readonly WebElementSelection _selection;
    private readonly List<DynamicDataDiscoveryCandidate> _candidates;
    private bool _initialized;

    public DynamicDataSource? ResultSource { get; private set; }
    public bool AddToDesktop { get; private set; }

    public DynamicDataReviewDialog(WebElementSelection selection, DynamicDataDiscoveryResult discovery)
    {
        _selection = selection;
        _candidates = discovery.Candidates.Where(candidate => candidate.ValidationResult.IsValid).ToList();
        InitializeComponent();
        NameTextBox.Text = DynamicDataSourceFactory.SuggestName(selection);
        CandidateComboBox.ItemsSource = _candidates.Select(CandidateItem.Create).ToList();
        int recommendedIndex = Math.Max(0, _candidates.IndexOf(discovery.RecommendedCandidate!));
        CandidateComboBox.SelectedIndex = _candidates.Count == 0 ? -1 : recommendedIndex;
        _initialized = true;
        UpdateCandidate();
        UpdatePreview();
    }

    private DynamicDataDiscoveryCandidate? SelectedCandidate =>
        CandidateComboBox.SelectedItem is CandidateItem item ? item.Candidate : null;

    private void CandidateComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!_initialized) return;
        UpdateCandidate();
        UpdatePreview();
    }

    private void FormatControl_Changed(object sender, EventArgs e)
    {
        if (_initialized) UpdatePreview();
    }

    private void UpdateCandidate()
    {
        DynamicDataDiscoveryCandidate? candidate = SelectedCandidate;
        if (candidate == null) return;
        MethodText.Text = "方式：" + MethodLabel(candidate.AcquisitionKind);
        StabilityText.Text = $"稳定性：{(int)candidate.StabilityRating}/5";
        CostText.Text = "资源占用：" + candidate.ResourceCost switch
        {
            DynamicDataResourceCost.Low => "低",
            DynamicDataResourceCost.Medium => "中",
            _ => "较高"
        };
        DynamicExtractionRecipe recipe = candidate.Recipe;
        string selector = recipe.JsonPath ?? recipe.RegexPattern ??
                          string.Join(Environment.NewLine + "  ", recipe.CssSelectors);
        TechnicalDetailsText.Text = $"URL: {recipe.RequestUrl}\nMethod: {recipe.Method}\nExtraction: {recipe.ExtractionKind}\nRule / Selectors: {selector}";
    }

    private void UpdatePreview()
    {
        DynamicDataDiscoveryCandidate? candidate = SelectedCandidate;
        if (candidate == null) return;
        DynamicValuePresentationResult result = DynamicValuePresentationService.Build(
            candidate.DisplayValue,
            ReadPresentation());
        PreviewText.Text = result.IsValid ? result.Preview : candidate.DisplayValue;
        FormatErrorBorder.Visibility = result.IsValid ? Visibility.Collapsed : Visibility.Visible;
        FormatErrorText.Text = result.Error;
    }

    private DynamicValuePresentation ReadPresentation()
    {
        string kindText = (FormatComboBox.SelectedItem as ComboBoxItem)?.Tag?.ToString() ?? "Raw";
        _ = Enum.TryParse(kindText, out DynamicValuePresentationKind kind);
        int decimals = DecimalsComboBox.SelectedIndex < 0 ? 2 : DecimalsComboBox.SelectedIndex;
        return new DynamicValuePresentation
        {
            Kind = kind,
            DecimalPlaces = decimals,
            Prefix = PrefixTextBox.Text ?? string.Empty,
            Suffix = SuffixTextBox.Text ?? string.Empty
        };
    }

    private void SaveButton_Click(object sender, RoutedEventArgs e) => Complete(addToDesktop: false);
    private void SaveAndDesktopButton_Click(object sender, RoutedEventArgs e) => Complete(addToDesktop: true);

    private void Complete(bool addToDesktop)
    {
        DynamicDataDiscoveryCandidate? candidate = SelectedCandidate;
        if (candidate == null)
        {
            ShowError("没有可保存的获取方式。");
            return;
        }
        if (string.IsNullOrWhiteSpace(NameTextBox.Text))
        {
            ShowError("请输入动态信息名称。");
            return;
        }
        DynamicValuePresentationResult presentation = DynamicValuePresentationService.Build(
            candidate.DisplayValue,
            ReadPresentation());
        if (!presentation.IsValid)
        {
            ShowError(presentation.Error);
            return;
        }

        DynamicDataSource source = DynamicDataSourceFactory.FromSelection(_selection, candidate, NameTextBox.Text);
        int requested = int.TryParse((RefreshComboBox.SelectedItem as ComboBoxItem)?.Tag?.ToString(), out int minutes)
            ? minutes
            : 15;
        source.RefreshIntervalMinutes = DynamicDataRefreshPolicy.Normalize(source, requested);
        source.CacheTtlMinutes = source.RefreshIntervalMinutes > 0 ? source.RefreshIntervalMinutes : 15;
        DynamicValuePresentationService.ApplyTo(source, presentation);
        ResultSource = source;
        AddToDesktop = addToDesktop;
        DialogResult = true;
        Close();
    }

    private void ShowError(string error)
    {
        FormatErrorText.Text = error;
        FormatErrorBorder.Visibility = Visibility.Visible;
    }

    private static string MethodLabel(DynamicDataAcquisitionKind kind) => kind switch
    {
        DynamicDataAcquisitionKind.HttpApi => "稳定后台数据接口",
        DynamicDataAcquisitionKind.StaticHtml => "网页静态文本",
        DynamicDataAcquisitionKind.BrowserDom => "浏览器读取",
        _ => "未知方式"
    };

    private sealed class CandidateItem
    {
        public required DynamicDataDiscoveryCandidate Candidate { get; init; }
        public required string Label { get; init; }

        public static CandidateItem Create(DynamicDataDiscoveryCandidate candidate) => new()
        {
            Candidate = candidate,
            Label = $"{MethodLabel(candidate.AcquisitionKind)} · 稳定性 {(int)candidate.StabilityRating}/5 · {candidate.SourceDescription}"
        };
    }
}
