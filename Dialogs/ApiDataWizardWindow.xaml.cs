using System.Windows;
using NewDesk.Models;
using NewDesk.Services;

namespace NewDesk.Dialogs;

public partial class ApiDataWizardWindow : Window
{
    private readonly TextElementState _element;

    public ApiDataWizardWindow(TextElementState element)
    {
        InitializeComponent();
        _element = element;
        LegacyUrlText.Text = string.IsNullOrWhiteSpace(element.ApiUrl) ? "未配置地址" : element.ApiUrl;
    }

    private void UseNewPickerButton_Click(object sender, RoutedEventArgs e)
    {
        var picker = new WebDataPickerWindow(_element.ApiUrl) { Owner = this };
        if (picker.ShowDialog() != true || picker.SelectedElement == null ||
            picker.DiscoveryResult?.RecommendedCandidate == null) return;

        var review = new DynamicDataReviewDialog(picker.SelectedElement, picker.DiscoveryResult) { Owner = this };
        if (review.ShowDialog() != true || review.ResultSource == null) return;

        List<DynamicDataSource> sources = DynamicDataService.LoadSources();
        sources.Add(review.ResultSource);
        OperationResult save = DynamicDataService.SaveSources(sources);
        if (!save.IsSuccess)
        {
            StatusText.Text = $"保存失败：{save.Message}";
            return;
        }

        // Only mutate the wallpaper element after the new source is durably saved.
        _element.DynamicType = "DataSource";
        _element.DataSourceId = review.ResultSource.Id;
        _element.Text = $"{{{review.ResultSource.Name}}}";
        _element.ApiUrl = null;
        _element.ApiRegex = null;
        _element.ApiFormatting = null;
        _element.ApiTransformScript = null;
        _element.ApiPrefix = null;
        _element.ApiSuffix = null;
        DialogResult = true;
        Close();
    }
}
