using System.Collections.Generic;
using System.Windows;
using NewDesk.Models;
using NewDesk.Models.DynamicData;
using NewDesk.Services;

namespace NewDesk.Dialogs;

public sealed class DynamicDataSourcePickerItem
{
    internal DynamicDataSource Source { get; }
    public string Name => Source.Name;
    public string SourceDisplayName => string.IsNullOrWhiteSpace(Source.SourceDisplayName)
        ? "已配置的动态信息"
        : Source.SourceDisplayName;
    public string? LastCachedValue => Source.LastCachedValue;
    public string HealthText => Source.Health switch
    {
        DynamicDataSourceHealth.Healthy => "正常",
        DynamicDataSourceHealth.Degraded => "暂时不稳定",
        DynamicDataSourceHealth.Broken => "需要修复",
        DynamicDataSourceHealth.NeedsLogin => "需要登录",
        _ => "等待检查"
    };

    private DynamicDataSourcePickerItem(DynamicDataSource source) => Source = source;

    public static DynamicDataSourcePickerItem Create(DynamicDataSource source) => new(source);
}

public partial class DynamicDataSourcePickerDialog : Window
{
    public DynamicDataSource? SelectedDataSource { get; private set; }

    public DynamicDataSourcePickerDialog()
    {
        InitializeComponent();
        Loaded += DynamicDataSourcePickerDialog_Loaded;
    }

    private void DynamicDataSourcePickerDialog_Loaded(object sender, RoutedEventArgs e)
    {
        ReloadSources();
    }

    private void ReloadSources(DynamicDataSource? select = null)
    {
        List<DynamicDataSource> sources = DynamicDataService.LoadSources();
        List<DynamicDataSourcePickerItem> items = CreateItems(sources);
        DataSourcesListBox.ItemsSource = items;
        bool hasSources = items.Count > 0;
        DataSourcesListBox.Visibility = hasSources ? Visibility.Visible : Visibility.Collapsed;
        EmptyStateBorder.Visibility = hasSources ? Visibility.Collapsed : Visibility.Visible;
        ConfirmButton.IsEnabled = hasSources;
        if (hasSources)
        {
            DataSourcesListBox.SelectedItem = select == null
                ? items[0]
                : items.FirstOrDefault(item => item.Source.Id == select.Id) ?? items[0];
        }
    }

    internal static List<DynamicDataSourcePickerItem> CreateItems(IEnumerable<DynamicDataSource> sources) =>
        sources.Select(DynamicDataSourcePickerItem.Create).ToList();

    private void AddNewButton_Click(object sender, RoutedEventArgs e)
    {
        var picker = new WebDataPickerWindow { Owner = this };
        if (picker.ShowDialog() != true || picker.SelectedElement == null ||
            picker.DiscoveryResult?.RecommendedCandidate == null) return;

        var review = new DynamicDataReviewDialog(picker.SelectedElement, picker.DiscoveryResult) { Owner = this };
        if (review.ShowDialog() != true || review.ResultSource == null) return;
        List<DynamicDataSource> sources = DynamicDataService.LoadSources();
        sources.Add(review.ResultSource);
        OperationResult result = DynamicDataService.SaveSources(sources);
        if (!result.IsSuccess)
        {
            ToastManager.Show("保存失败", result.Message, ToastType.Error);
            return;
        }
        ReloadSources(review.ResultSource);
    }

    private void ConfirmButton_Click(object sender, RoutedEventArgs e)
    {
        if (DataSourcesListBox.SelectedItem is DynamicDataSourcePickerItem item)
        {
            SelectedDataSource = item.Source;
            DialogResult = true;
            Close();
        }
        else
        {
            ToastManager.Show("提示", "请先选择一个数据源。", ToastType.Warning);
        }
    }
}
