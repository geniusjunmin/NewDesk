using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;
using NewDesk.Models.DynamicData;
using NewDesk.Services.DynamicData;

namespace NewDesk.Services.WebCapture;

internal sealed class WebView2BrowserDomExtractionBackend : IBrowserDomExtractionBackend
{
    private readonly Lazy<Task<BrowserExtractionHost>> _host;

    public WebView2BrowserDomExtractionBackend()
    {
        _host = new Lazy<Task<BrowserExtractionHost>>(CreateHostAsync);
    }

    public async Task<BrowserDomExtractionResult> ExtractAsync(
        DynamicExtractionRecipe recipe,
        CancellationToken cancellationToken)
    {
        BrowserExtractionHost host = await _host.Value.WaitAsync(cancellationToken);
        DispatcherOperation<Task<BrowserDomExtractionResult>> operation = host.Dispatcher.InvokeAsync(
            () => host.ExtractOnDispatcherAsync(recipe, cancellationToken));
        return await (await operation.Task).WaitAsync(cancellationToken);
    }

    private static Task<BrowserExtractionHost> CreateHostAsync()
    {
        var completion = new TaskCompletionSource<BrowserExtractionHost>(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(() =>
        {
            Dispatcher dispatcher = Dispatcher.CurrentDispatcher;
            dispatcher.InvokeAsync(async () =>
            {
                try
                {
                    BrowserExtractionHost host = await BrowserExtractionHost.CreateAsync(dispatcher);
                    completion.TrySetResult(host);
                }
                catch (Exception ex)
                {
                    completion.TrySetException(ex);
                    dispatcher.BeginInvokeShutdown(DispatcherPriority.Normal);
                }
            });
            Dispatcher.Run();
        })
        {
            IsBackground = true,
            Name = "NewDesk Browser DOM Extractor"
        };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        return completion.Task;
    }

    private sealed class BrowserExtractionHost
    {
        private readonly Window _window;
        private readonly WebView2 _browser;
        private readonly Dictionary<string, TaskCompletionSource<ScriptExtractionResponse>> _pending = new();
        private string? _currentTopLevelUrl;

        public Dispatcher Dispatcher { get; }

        private BrowserExtractionHost(Dispatcher dispatcher, Window window, WebView2 browser)
        {
            Dispatcher = dispatcher;
            _window = window;
            _browser = browser;
        }

        public static async Task<BrowserExtractionHost> CreateAsync(Dispatcher dispatcher)
        {
            var browser = new WebView2();
            var window = new Window
            {
                Width = 2,
                Height = 2,
                Left = -20_000,
                Top = -20_000,
                Opacity = 0.01,
                ShowInTaskbar = false,
                ShowActivated = false,
                WindowStyle = WindowStyle.None,
                ResizeMode = ResizeMode.NoResize,
                Content = browser
            };
            window.Show();

            string profileFolder = Path.Combine(AppDataPath.DataFolder, "WebView2", "BrowserExtractor");
            Directory.CreateDirectory(profileFolder);
            CoreWebView2Environment environment = await CoreWebView2Environment.CreateAsync(userDataFolder: profileFolder);
            await browser.EnsureCoreWebView2Async(environment);
            var host = new BrowserExtractionHost(dispatcher, window, browser);
            host.ConfigureCore(browser.CoreWebView2);
            await browser.CoreWebView2.AddScriptToExecuteOnDocumentCreatedAsync(
                WebSelectionScriptProvider.LoadFixedDomExtractionScript());
            return host;
        }

        private void ConfigureCore(CoreWebView2 core)
        {
            core.Settings.AreDevToolsEnabled = false;
            core.Settings.AreBrowserAcceleratorKeysEnabled = false;
            core.Settings.AreDefaultContextMenusEnabled = false;
            core.Settings.IsStatusBarEnabled = false;
            core.NavigationStarting += (_, args) =>
            {
                if (!WebNavigationPolicy.IsAllowed(args.Uri)) args.Cancel = true;
            };
            core.NewWindowRequested += (_, args) => args.Handled = true;
            core.DownloadStarting += (_, args) => args.Cancel = true;
            core.PermissionRequested += (_, args) =>
            {
                args.State = CoreWebView2PermissionState.Deny;
                args.Handled = true;
            };
            core.WebMessageReceived += Core_WebMessageReceived;
        }

        public async Task<BrowserDomExtractionResult> ExtractOnDispatcherAsync(
            DynamicExtractionRecipe recipe,
            CancellationToken cancellationToken)
        {
            if (!WebNavigationPolicy.IsAllowed(recipe.RequestUrl))
                return Failure(WebNavigationPolicy.RejectionMessage);
            DynamicExtractionRecipeValidationResult validation = DynamicExtractionRecipeValidator.Validate(recipe);
            if (!validation.IsValid) return Failure(string.Join(" ", validation.Errors));

            var navigation = new TaskCompletionSource<CoreWebView2NavigationCompletedEventArgs>(TaskCreationOptions.RunContinuationsAsynchronously);
            void OnNavigationCompleted(object? sender, CoreWebView2NavigationCompletedEventArgs args) =>
                navigation.TrySetResult(args);
            _browser.CoreWebView2.NavigationCompleted += OnNavigationCompleted;
            try
            {
                _browser.CoreWebView2.Navigate(recipe.RequestUrl);
                CoreWebView2NavigationCompletedEventArgs completed = await navigation.Task.WaitAsync(cancellationToken);
                if (!completed.IsSuccess) return Failure($"浏览器页面加载失败：{completed.WebErrorStatus}。");
                _currentTopLevelUrl = _browser.Source?.AbsoluteUri;
            }
            finally
            {
                _browser.CoreWebView2.NavigationCompleted -= OnNavigationCompleted;
            }

            int elementTimeout = Math.Clamp(recipe.BrowserDomWaitPolicy.ElementTimeoutSeconds, 1, 60);
            var stopwatch = Stopwatch.StartNew();
            while (stopwatch.Elapsed < TimeSpan.FromSeconds(elementTimeout))
            {
                ScriptExtractionResponse response = await QueryOnceAsync(recipe, cancellationToken);
                if (response.Success)
                {
                    int delay = Math.Clamp(recipe.BrowserDomWaitPolicy.StabilizationMilliseconds, 0, 5000);
                    if (delay > 0) await Task.Delay(delay, cancellationToken);
                    ScriptExtractionResponse confirmed = await QueryOnceAsync(recipe, cancellationToken);
                    if (confirmed.Success)
                    {
                        return new BrowserDomExtractionResult
                        {
                            Success = true,
                            Value = confirmed.Value,
                            LastWorkingSelectorIndex = confirmed.SelectorIndex,
                            RecoveredDeterministically = confirmed.Recovered,
                            Health = DynamicDataSourceHealth.Healthy
                        };
                    }
                }
                await Task.Delay(100, cancellationToken);
            }
            return Failure("所有浏览器 DOM 选择器均未找到可用数据。");
        }

        private async Task<ScriptExtractionResponse> QueryOnceAsync(
            DynamicExtractionRecipe recipe,
            CancellationToken cancellationToken)
        {
            string requestId = Guid.NewGuid().ToString("N");
            var completion = new TaskCompletionSource<ScriptExtractionResponse>(TaskCreationOptions.RunContinuationsAsynchronously);
            _pending[requestId] = completion;
            try
            {
                string message = JsonSerializer.Serialize(new
                {
                    command = "extract",
                    requestId,
                    selectors = recipe.CssSelectors.Take(20),
                    extractionKind = recipe.ExtractionKind.ToString(),
                    attributeName = recipe.AttributeName,
                    fingerprint = recipe.ElementFingerprint == null ? null : new
                    {
                        tagName = recipe.ElementFingerprint.TagName,
                        stableAttributes = recipe.ElementFingerprint.StableAttributes,
                        nearbyText = recipe.ElementFingerprint.NearbyText,
                        parentTag = recipe.ElementFingerprint.ParentTag
                    }
                });
                _browser.CoreWebView2.PostWebMessageAsJson(message);
                return await completion.Task.WaitAsync(cancellationToken);
            }
            finally
            {
                _pending.Remove(requestId);
            }
        }

        private void Core_WebMessageReceived(object? sender, CoreWebView2WebMessageReceivedEventArgs args)
        {
            string? expectedOrigin = WebNavigationPolicy.GetOrigin(_currentTopLevelUrl);
            string? actualOrigin = WebNavigationPolicy.GetOrigin(args.Source);
            if (expectedOrigin == null || !string.Equals(expectedOrigin, actualOrigin, StringComparison.OrdinalIgnoreCase)) return;
            string json = args.WebMessageAsJson;
            if (Encoding.UTF8.GetByteCount(json) > 64 * 1024) return;
            try
            {
                using JsonDocument document = JsonDocument.Parse(json, new JsonDocumentOptions { MaxDepth = 12 });
                JsonElement root = document.RootElement;
                if (root.GetProperty("type").GetString() != "extractionResult") return;
                string requestId = root.GetProperty("requestId").GetString() ?? string.Empty;
                if (!_pending.TryGetValue(requestId, out TaskCompletionSource<ScriptExtractionResponse>? completion)) return;
                string value = root.TryGetProperty("value", out JsonElement valueElement)
                    ? valueElement.GetString() ?? string.Empty
                    : string.Empty;
                if (value.Length > 4096) return;
                int? selectorIndex = root.TryGetProperty("selectorIndex", out JsonElement indexElement) &&
                    indexElement.ValueKind == JsonValueKind.Number
                    ? indexElement.GetInt32()
                    : null;
                completion.TrySetResult(new ScriptExtractionResponse(
                    root.TryGetProperty("success", out JsonElement successElement) && successElement.GetBoolean(),
                    value,
                    selectorIndex,
                    root.TryGetProperty("recovered", out JsonElement recoveredElement) && recoveredElement.GetBoolean()));
            }
            catch (JsonException)
            {
            }
        }

        private static BrowserDomExtractionResult Failure(string error) => new()
        {
            Error = error,
            Health = DynamicDataSourceHealth.Broken
        };

        private sealed record ScriptExtractionResponse(
            bool Success,
            string Value,
            int? SelectorIndex,
            bool Recovered);
    }
}
