using System.Windows;
using System.Windows.Controls;
using NewDesk.Models;
using NewDesk.Models.DynamicData;
using NewDesk.Services;

namespace NewDesk.Dialogs;

public enum EditDynamicDataChoice { None, BrowserSelection, Basic, Advanced }

public partial class EditDynamicDataDialog : Window
{
    public EditDynamicDataChoice SelectedChoice { get; private set; }

    public EditDynamicDataDialog(DynamicDataSource source)
    {
        ArgumentNullException.ThrowIfNull(source);
        InitializeComponent();
        LocalizationService.SetExclude(SourceNameText, true);
        LocalizationService.SetExclude(SourceValueText, true);
        SourceNameText.Text = string.IsNullOrWhiteSpace(source.Name) ? "未命名动态信息" : source.Name;
        SourceValueText.Text = string.IsNullOrWhiteSpace(source.LastCachedValue) ? "尚未获取数据" : source.LastCachedValue;
        SourceDetailText.Text = $"状态：{HealthText(source.Health)}    来源：{ResolveHost(source)}";
    }

    private void ChoiceButton_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: string tag } || !Enum.TryParse(tag, out EditDynamicDataChoice choice)) return;
        SelectedChoice = choice;
        DialogResult = true;
        Close();
    }

    private static string HealthText(DynamicDataSourceHealth health) => health switch
    {
        DynamicDataSourceHealth.Healthy => "正常",
        DynamicDataSourceHealth.Degraded => "暂用缓存",
        DynamicDataSourceHealth.Broken => "需要修复",
        DynamicDataSourceHealth.NeedsLogin => "需要登录",
        _ => "尚未验证"
    };

    private static string ResolveHost(DynamicDataSource source)
    {
        string? url = source.SourcePageUrl;
        if (string.IsNullOrWhiteSpace(url)) url = source.Recipe?.RequestUrl;
        if (string.IsNullOrWhiteSpace(url)) url = source.Url;
        return Uri.TryCreate(url, UriKind.Absolute, out Uri? uri) ? uri.Host : "本地配置";
    }
}
