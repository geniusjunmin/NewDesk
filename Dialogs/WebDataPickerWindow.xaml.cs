using System;
using System.IO;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using Microsoft.Web.WebView2.Core;
using NewDesk.Models.DynamicData;
using NewDesk.Services;
using NewDesk.Services.WebCapture;
using NewDesk.Services.Tutorials;

namespace NewDesk.Dialogs;

public partial class WebDataPickerWindow : Window
{
    private readonly CancellationTokenSource _lifetime = new();
    private string? _currentTopLevelUrl;
    private bool _initialized;
    private WebNetworkDiscoveryService? _networkDiscovery;
    private readonly WebDataDiscoveryService _dataDiscovery = new();

    public WebElementSelection? SelectedElement { get; private set; }
    public DynamicDataDiscoveryResult? DiscoveryResult { get; private set; }

    public WebDataPickerWindow(string? initialUrl = null)
    {
        InitializeComponent();
        if (TryFindResource("WindowBackground") is SolidColorBrush windowBrush)
        {
            Color color = windowBrush.Color;
            Browser.DefaultBackgroundColor = System.Drawing.Color.FromArgb(color.A, color.R, color.G, color.B);
        }
        LocalizationService.SetExclude(SelectedValueText, true);
        LocalizationService.SetExclude(SelectedPageText, true);
        LocalizationService.SetExclude(NearbyText, true);
        if (!string.IsNullOrWhiteSpace(initialUrl)) UrlTextBox.Text = initialUrl;
        Loaded += WebDataPickerWindow_Loaded;
        Closed += WebDataPickerWindow_Closed;
    }

    private async void WebDataPickerWindow_Loaded(object sender, RoutedEventArgs e)
    {
        Loaded -= WebDataPickerWindow_Loaded;
        await InitializeBrowserAsync(_lifetime.Token);
    }

    private async Task InitializeBrowserAsync(CancellationToken cancellationToken)
    {
        try
        {
            string profileFolder = Path.Combine(AppDataPath.DataFolder, "WebView2", "DataPicker");
            Directory.CreateDirectory(profileFolder);
            CoreWebView2Environment environment = await CoreWebView2Environment.CreateAsync(
                userDataFolder: profileFolder);
            cancellationToken.ThrowIfCancellationRequested();
            await Browser.EnsureCoreWebView2Async(environment);
            cancellationToken.ThrowIfCancellationRequested();

            ConfigureBrowser(Browser.CoreWebView2);
            string script = WebSelectionScriptProvider.LoadFixedScript();
            await Browser.CoreWebView2.AddScriptToExecuteOnDocumentCreatedAsync(script);
            _networkDiscovery = new WebNetworkDiscoveryService(Browser.CoreWebView2);
            await _networkDiscovery.StartAsync(cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();

            _initialized = true;
            BrowserLoadingOverlay.Visibility = Visibility.Collapsed;
            StartSelectionButton.IsEnabled = true;
            StatusText.Text = "浏览器已就绪。打开页面后点击“开始选取”。";
            NavigateFromAddressBar();
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
        }
        catch (Exception ex)
        {
            BrowserLoadingText.Text = "无法启动 WebView2。请安装或修复 Microsoft Edge WebView2 Runtime，然后重试。";
            StatusText.Text = $"网页选择器启动失败：{ex.Message}";
            AppDataPath.LogError("WebDataPickerWindow.InitializeBrowserAsync", ex);
        }
    }

    private void ConfigureBrowser(CoreWebView2 core)
    {
        core.Settings.AreDevToolsEnabled = false;
        core.Settings.AreBrowserAcceleratorKeysEnabled = false;
        core.Settings.IsStatusBarEnabled = false;
        core.Settings.IsZoomControlEnabled = true;

        core.NavigationStarting += Core_NavigationStarting;
        core.NavigationCompleted += Core_NavigationCompleted;
        core.NewWindowRequested += Core_NewWindowRequested;
        core.DownloadStarting += Core_DownloadStarting;
        core.PermissionRequested += Core_PermissionRequested;
        core.WebMessageReceived += Core_WebMessageReceived;
    }

    private void Core_NavigationStarting(object? sender, CoreWebView2NavigationStartingEventArgs e)
    {
        if (WebNavigationPolicy.IsAllowed(e.Uri)) return;
        e.Cancel = true;
        StatusText.Text = WebNavigationPolicy.RejectionMessage;
    }

    private void Core_NavigationCompleted(object? sender, CoreWebView2NavigationCompletedEventArgs e)
    {
        if (!e.IsSuccess)
        {
            _currentTopLevelUrl = null;
            StatusText.Text = $"页面加载失败：{e.WebErrorStatus}";
            return;
        }

        _currentTopLevelUrl = Browser.Source?.AbsoluteUri;
        if (_currentTopLevelUrl != null) UrlTextBox.Text = _currentTopLevelUrl;
        StatusText.Text = "页面已加载。点击“开始选取”，然后点击目标文字。";
        if (Uri.TryCreate(_currentTopLevelUrl, UriKind.Absolute, out Uri? uri))
            TutorialEventHub.Publish(TutorialEvents.WebNavigationCompleted,
                new Dictionary<string, string> { ["Host"] = uri.Host });
    }

    private void Core_NewWindowRequested(object? sender, CoreWebView2NewWindowRequestedEventArgs e)
    {
        e.Handled = true;
        if (WebNavigationPolicy.TryNormalizeHttpUrl(e.Uri, out Uri? uri) && uri != null)
            Browser.CoreWebView2.Navigate(uri.AbsoluteUri);
        else
            StatusText.Text = WebNavigationPolicy.RejectionMessage;
    }

    private void Core_DownloadStarting(object? sender, CoreWebView2DownloadStartingEventArgs e)
    {
        e.Cancel = true;
        StatusText.Text = "数据选择器不允许下载文件。";
    }

    private void Core_PermissionRequested(object? sender, CoreWebView2PermissionRequestedEventArgs e)
    {
        e.State = CoreWebView2PermissionState.Deny;
        e.Handled = true;
    }

    private async void Core_WebMessageReceived(object? sender, CoreWebView2WebMessageReceivedEventArgs e)
    {
        string json = e.WebMessageAsJson;
        WebSelectionParseResult result = WebSelectionMessageParser.Parse(json, e.Source, _currentTopLevelUrl);
        if (!result.IsSuccess || result.Selection == null)
        {
            StatusText.Text = result.Error;
            return;
        }

        SelectedElement = result.Selection;
        TutorialEventHub.Publish(TutorialEvents.WebElementSelected);
        SelectedValueText.Text = string.IsNullOrWhiteSpace(result.Selection.SelectedText)
            ? $"<{result.Selection.TagName}>"
            : result.Selection.SelectedText;
        SelectedPageText.Text = string.IsNullOrWhiteSpace(result.Selection.PageTitle)
            ? result.Selection.PageUrl
            : result.Selection.PageTitle;
        NearbyText.Text = result.Selection.NearbyText;
        SelectionDetailsPanel.Visibility = Visibility.Visible;
        ContinueButton.IsEnabled = false;
        StatusText.Text = "已安全接收选取结果。NewDesk 正在寻找最佳获取方式…";

        try
        {
            DiscoveryResult = await _dataDiscovery.DiscoverAsync(
                result.Selection,
                _networkDiscovery?.Snapshot() ?? [],
                _lifetime.Token);
            if (DiscoveryResult.RecommendedCandidate == null)
            {
                StatusText.Text = DiscoveryResult.Message;
                return;
            }

            DynamicDataDiscoveryCandidate recommended = DiscoveryResult.RecommendedCandidate;
            string method = recommended.AcquisitionKind switch
            {
                DynamicDataAcquisitionKind.HttpApi => "后台 JSON 数据",
                DynamicDataAcquisitionKind.StaticHtml => "网页文本",
                _ => "浏览器读取"
            };
            string ambiguity = DiscoveryResult.IsAmbiguous ? " 发现多个可能来源，可在下一步查看。" : string.Empty;
            StatusText.Text = $"{DiscoveryResult.Message} 获取方式：{method}；稳定性：{(int)recommended.StabilityRating}/5。{ambiguity}";
            ContinueButton.IsEnabled = true;
            TutorialEventHub.Publish(TutorialEvents.WebDiscoveryCompleted,
                new Dictionary<string, string> { ["SelectedAcquisitionKind"] = recommended.AcquisitionKind.ToString() });
        }
        catch (OperationCanceledException) when (_lifetime.IsCancellationRequested)
        {
        }
        catch (Exception ex)
        {
            StatusText.Text = $"自动分析失败：{ex.Message}";
        }
    }

    private void NavigateFromAddressBar()
    {
        if (!_initialized) return;
        if (!WebNavigationPolicy.TryNormalizeHttpUrl(UrlTextBox.Text, out Uri? uri) || uri == null)
        {
            StatusText.Text = WebNavigationPolicy.RejectionMessage;
            return;
        }
        Browser.CoreWebView2.Navigate(uri.AbsoluteUri);
    }

    private void OpenButton_Click(object sender, RoutedEventArgs e) => NavigateFromAddressBar();

    private void UrlTextBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter) return;
        NavigateFromAddressBar();
        e.Handled = true;
    }

    private void BackButton_Click(object sender, RoutedEventArgs e)
    {
        if (_initialized && Browser.CanGoBack) Browser.GoBack();
    }

    private void ForwardButton_Click(object sender, RoutedEventArgs e)
    {
        if (_initialized && Browser.CanGoForward) Browser.GoForward();
    }

    private void ReloadButton_Click(object sender, RoutedEventArgs e)
    {
        if (_initialized) Browser.Reload();
    }

    private void StartSelectionButton_Click(object sender, RoutedEventArgs e)
    {
        if (!_initialized || string.IsNullOrWhiteSpace(_currentTopLevelUrl)) return;
        Browser.CoreWebView2.PostWebMessageAsJson(JsonSerializer.Serialize(new { command = "startSelection" }));
        StatusText.Text = "选取模式已开启：请点击网页中希望显示的数据。";
        TutorialEventHub.Publish(TutorialEvents.WebSelectionStarted);
    }

    private void ContinueButton_Click(object sender, RoutedEventArgs e)
    {
        if (SelectedElement == null) return;
        TutorialEventHub.Publish(TutorialEvents.WebContinue);
        DialogResult = true;
        Close();
    }

    private void WebDataPickerWindow_Closed(object? sender, EventArgs e)
    {
        _lifetime.Cancel();
        _networkDiscovery?.Dispose();
        if (_initialized)
        {
            CoreWebView2 core = Browser.CoreWebView2;
            core.NavigationStarting -= Core_NavigationStarting;
            core.NavigationCompleted -= Core_NavigationCompleted;
            core.NewWindowRequested -= Core_NewWindowRequested;
            core.DownloadStarting -= Core_DownloadStarting;
            core.PermissionRequested -= Core_PermissionRequested;
            core.WebMessageReceived -= Core_WebMessageReceived;
        }
        Browser.Dispose();
        _lifetime.Dispose();
    }
}
