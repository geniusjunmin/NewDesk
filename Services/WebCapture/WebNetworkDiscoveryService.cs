using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Web.WebView2.Core;
using NewDesk.Models.DynamicData;

namespace NewDesk.Services.WebCapture;

public sealed class WebNetworkDiscoveryService : IDisposable
{
    public const int MaxCandidates = 100;
    public const int MaxResponseBodyBytes = 1024 * 1024;
    public const int MaxTotalBodyBytes = 16 * 1024 * 1024;

    private readonly CoreWebView2 _core;
    private readonly object _gate = new();
    private readonly Dictionary<string, string> _requestMethods = new(StringComparer.Ordinal);
    private readonly Dictionary<string, PendingResponse> _pendingResponses = new(StringComparer.Ordinal);
    private readonly List<WebNetworkResponseCandidate> _candidates = [];
    private CoreWebView2DevToolsProtocolEventReceiver? _requestReceiver;
    private CoreWebView2DevToolsProtocolEventReceiver? _responseReceiver;
    private CoreWebView2DevToolsProtocolEventReceiver? _loadingReceiver;
    private CancellationToken _lifetimeToken;
    private int _totalBodyBytes;
    private bool _disposed;

    public WebNetworkDiscoveryService(CoreWebView2 core)
    {
        _core = core ?? throw new ArgumentNullException(nameof(core));
    }

    public async Task StartAsync(CancellationToken cancellationToken = default)
    {
        _lifetimeToken = cancellationToken;
        await _core.CallDevToolsProtocolMethodAsync("Network.enable", "{}");
        cancellationToken.ThrowIfCancellationRequested();

        _requestReceiver = _core.GetDevToolsProtocolEventReceiver("Network.requestWillBeSent");
        _responseReceiver = _core.GetDevToolsProtocolEventReceiver("Network.responseReceived");
        _loadingReceiver = _core.GetDevToolsProtocolEventReceiver("Network.loadingFinished");
        _requestReceiver.DevToolsProtocolEventReceived += RequestReceiver_EventReceived;
        _responseReceiver.DevToolsProtocolEventReceived += ResponseReceiver_EventReceived;
        _loadingReceiver.DevToolsProtocolEventReceived += LoadingReceiver_EventReceived;
    }

    public IReadOnlyList<WebNetworkResponseCandidate> Snapshot()
    {
        lock (_gate) return _candidates.ToList();
    }

    private void RequestReceiver_EventReceived(
        object? sender,
        CoreWebView2DevToolsProtocolEventReceivedEventArgs e)
    {
        if (_disposed) return;
        try
        {
            using JsonDocument document = JsonDocument.Parse(e.ParameterObjectAsJson);
            JsonElement root = document.RootElement;
            string requestId = root.GetProperty("requestId").GetString() ?? string.Empty;
            JsonElement request = root.GetProperty("request");
            string method = request.TryGetProperty("method", out JsonElement methodElement)
                ? methodElement.GetString() ?? "GET"
                : "GET";
            if (requestId.Length > 0)
            {
                lock (_gate)
                {
                    if (_requestMethods.Count >= MaxCandidates * 2) _requestMethods.Clear();
                    _requestMethods[requestId] = method;
                }
            }
        }
        catch (JsonException)
        {
        }
    }

    private void ResponseReceiver_EventReceived(
        object? sender,
        CoreWebView2DevToolsProtocolEventReceivedEventArgs e)
    {
        if (_disposed) return;
        try
        {
            using JsonDocument document = JsonDocument.Parse(e.ParameterObjectAsJson);
            JsonElement root = document.RootElement;
            string requestId = root.GetProperty("requestId").GetString() ?? string.Empty;
            string resourceType = root.TryGetProperty("type", out JsonElement typeElement)
                ? typeElement.GetString() ?? string.Empty
                : string.Empty;
            JsonElement response = root.GetProperty("response");
            int status = response.TryGetProperty("status", out JsonElement statusElement)
                ? (int)statusElement.GetDouble()
                : 0;
            string url = response.TryGetProperty("url", out JsonElement urlElement)
                ? urlElement.GetString() ?? string.Empty
                : string.Empty;
            string mimeType = response.TryGetProperty("mimeType", out JsonElement mimeElement)
                ? mimeElement.GetString() ?? string.Empty
                : string.Empty;
            if (!ShouldConsider(url, status, mimeType, resourceType))
            {
                lock (_gate) _requestMethods.Remove(requestId);
                return;
            }

            lock (_gate)
            {
                if (_pendingResponses.Count >= MaxCandidates)
                {
                    _requestMethods.Remove(requestId);
                    return;
                }
                string method = _requestMethods.TryGetValue(requestId, out string? capturedMethod)
                    ? capturedMethod
                    : "GET";
                _pendingResponses[requestId] = new PendingResponse(url, method, status, mimeType, resourceType);
            }
        }
        catch (JsonException)
        {
        }
    }

    private async void LoadingReceiver_EventReceived(
        object? sender,
        CoreWebView2DevToolsProtocolEventReceivedEventArgs e)
    {
        if (_disposed) return;
        string requestId;
        double encodedLength;
        try
        {
            using JsonDocument document = JsonDocument.Parse(e.ParameterObjectAsJson);
            JsonElement root = document.RootElement;
            requestId = root.GetProperty("requestId").GetString() ?? string.Empty;
            encodedLength = root.TryGetProperty("encodedDataLength", out JsonElement lengthElement)
                ? lengthElement.GetDouble()
                : 0;
        }
        catch (JsonException)
        {
            return;
        }

        PendingResponse? pending;
        lock (_gate)
        {
            _requestMethods.Remove(requestId);
            if (!_pendingResponses.Remove(requestId, out pending)) return;
            if (_candidates.Count >= MaxCandidates || _totalBodyBytes >= MaxTotalBodyBytes) return;
        }
        if (encodedLength > MaxResponseBodyBytes || _lifetimeToken.IsCancellationRequested) return;

        try
        {
            string parameters = JsonSerializer.Serialize(new { requestId });
            string responseJson = await _core.CallDevToolsProtocolMethodAsync("Network.getResponseBody", parameters);
            if (_disposed || _lifetimeToken.IsCancellationRequested) return;
            using JsonDocument bodyDocument = JsonDocument.Parse(responseJson);
            string body = bodyDocument.RootElement.GetProperty("body").GetString() ?? string.Empty;
            bool base64 = bodyDocument.RootElement.TryGetProperty("base64Encoded", out JsonElement base64Element) &&
                base64Element.GetBoolean();
            byte[] bytes = base64 ? Convert.FromBase64String(body) : Encoding.UTF8.GetBytes(body);
            if (bytes.Length > MaxResponseBodyBytes) return;
            string decodedBody = base64 ? Encoding.UTF8.GetString(bytes) : body;
            if (!IsJson(decodedBody)) return;

            lock (_gate)
            {
                if (_candidates.Count >= MaxCandidates || _totalBodyBytes + bytes.Length > MaxTotalBodyBytes) return;
                _candidates.Add(new WebNetworkResponseCandidate
                {
                    RequestUrl = pending.RequestUrl,
                    Method = pending.Method,
                    StatusCode = pending.StatusCode,
                    MimeType = pending.MimeType,
                    ResourceType = pending.ResourceType,
                    ResponseBody = decodedBody,
                    ResponseSize = bytes.Length,
                    ResponseTimestamp = DateTime.UtcNow
                });
                _totalBodyBytes += bytes.Length;
            }
        }
        catch
        {
            // Some responses cannot be read by the DevTools protocol. They are
            // ignored without logging URL, body, or browser session metadata.
        }
    }

    public static bool ShouldConsider(string url, int status, string mimeType, string resourceType)
    {
        if (status is < 200 or > 299) return false;
        if (resourceType is not ("XHR" or "Fetch" or "Document")) return false;
        if (!WebNavigationPolicy.IsAllowed(url) || LooksLikeAnalytics(url)) return false;
        if (resourceType == "Document" && !LooksLikeJsonMimeType(mimeType)) return false;
        return !IsExcludedMimeType(mimeType);
    }

    private static bool LooksLikeJsonMimeType(string mimeType) =>
        mimeType.Contains("json", StringComparison.OrdinalIgnoreCase);

    private static bool IsExcludedMimeType(string mimeType) =>
        mimeType.StartsWith("image/", StringComparison.OrdinalIgnoreCase) ||
        mimeType.StartsWith("font/", StringComparison.OrdinalIgnoreCase) ||
        mimeType.StartsWith("video/", StringComparison.OrdinalIgnoreCase) ||
        mimeType.StartsWith("audio/", StringComparison.OrdinalIgnoreCase) ||
        mimeType.Contains("text/css", StringComparison.OrdinalIgnoreCase) ||
        mimeType.Contains("javascript", StringComparison.OrdinalIgnoreCase);

    private static bool LooksLikeAnalytics(string url)
    {
        string hostAndPath;
        try
        {
            var uri = new Uri(url);
            hostAndPath = uri.Host + uri.AbsolutePath;
        }
        catch
        {
            return true;
        }
        string[] fragments = ["google-analytics", "googletagmanager", "/analytics", "/telemetry", "/beacon", "/collect", "segment.io"];
        return fragments.Any(fragment => hostAndPath.Contains(fragment, StringComparison.OrdinalIgnoreCase));
    }

    private static bool IsJson(string body)
    {
        try
        {
            using JsonDocument _ = JsonDocument.Parse(body, new JsonDocumentOptions { MaxDepth = 64 });
            return true;
        }
        catch (JsonException)
        {
            return false;
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        if (_requestReceiver != null) _requestReceiver.DevToolsProtocolEventReceived -= RequestReceiver_EventReceived;
        if (_responseReceiver != null) _responseReceiver.DevToolsProtocolEventReceived -= ResponseReceiver_EventReceived;
        if (_loadingReceiver != null) _loadingReceiver.DevToolsProtocolEventReceived -= LoadingReceiver_EventReceived;
        lock (_gate)
        {
            _requestMethods.Clear();
            _pendingResponses.Clear();
            _candidates.Clear();
            _totalBodyBytes = 0;
        }
    }

    private sealed record PendingResponse(
        string RequestUrl,
        string Method,
        int StatusCode,
        string MimeType,
        string ResourceType);
}
