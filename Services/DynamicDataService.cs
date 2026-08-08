using System;
using System.Collections.Generic;
using System.Collections.Concurrent;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using NewDesk.Models;
using NewDesk.Models.Ai;
using NewDesk.Models.Security;
using NewDesk.Services.Ai;
using NewDesk.Services.Security;

namespace NewDesk.Services;

public class OperationResult
{
    public bool IsSuccess { get; set; } = true;
    public string Message { get; set; } = string.Empty;
    public Exception? Exception { get; set; }

    public static OperationResult Success(string msg = "") => new OperationResult { IsSuccess = true, Message = msg };
    public static OperationResult Fail(string msg, Exception? ex = null) => new OperationResult { IsSuccess = false, Message = msg, Exception = ex };
}

public class OperationResult<T> : OperationResult
{
    public T? Value { get; set; }
    public static OperationResult<T> Success(T value, string message = "") => new() { IsSuccess = true, Value = value, Message = message };
    public new static OperationResult<T> Fail(string message, Exception? ex = null) => new() { IsSuccess = false, Message = message, Exception = ex };
}

public class ExtractionResult
{
    public bool IsSuccess { get; set; }
    public string Value { get; set; } = string.Empty;
    public string ErrorMessage { get; set; } = string.Empty;

    public static ExtractionResult Success(string val) => new ExtractionResult { IsSuccess = true, Value = val };
    public static ExtractionResult Fail(string msg) => new ExtractionResult { IsSuccess = false, ErrorMessage = msg };
}

public sealed class DynamicDataTestResult
{
    public bool Success { get; init; }
    public string Value { get; init; } = string.Empty;
    public string RawContent { get; init; } = string.Empty;
    public string Error { get; init; } = string.Empty;
}

public sealed class DynamicDataRuntimeResult
{
    public bool Success { get; init; }
    public bool NotModified { get; init; }
    public string Value { get; init; } = string.Empty;
    public string Error { get; init; } = string.Empty;
}

public static class DynamicDataService
{
    private const int MaxPushMessageBytes = 1024 * 1024;
    private static readonly HttpClient HttpClient = new() { Timeout = TimeSpan.FromSeconds(10) };
    internal static Func<HttpRequestMessage, Task<HttpResponseMessage>>? HttpSenderOverride { get; set; }
    private static List<DynamicDataSource> _sources = new();
    private static readonly object PersistenceLock = new();
    private static readonly ConcurrentDictionary<string, HttpValidationState> HttpValidationStates =
        new(StringComparer.OrdinalIgnoreCase);

    public static event EventHandler? SourcesChanged;

    private sealed class HttpValidationState
    {
        public string? ETag { get; set; }
        public DateTimeOffset? LastModified { get; set; }
    }

    private static readonly HashSet<string> SensitiveHeaders = new(StringComparer.OrdinalIgnoreCase)
    {
        "Authorization", "Proxy-Authorization", "X-API-Key", "Api-Key", "X-Auth-Token"
    };

    public static List<DynamicDataSource> LoadSources()
    {
        try
        {
            string path = AppDataPath.DynamicDataFile;
            if (File.Exists(path))
            {
                string json = File.ReadAllText(path);
                _sources = JsonSerializer.Deserialize<List<DynamicDataSource>>(json) ?? GetDefaultPresets();
            }
            else
            {
                _sources = GetDefaultPresets();
                SaveSources(_sources);
            }

            MigrateSensitiveHeaders();
        }
        catch (Exception ex)
        {
            AppDataPath.LogError("DynamicDataService.LoadSources", ex);
            _sources = GetDefaultPresets();
        }
        return _sources;
    }

    private static void MigrateSensitiveHeaders()
    {
        bool hasChanges = false;
        foreach (var src in _sources)
        {
            var keysToMove = src.Headers.Keys.Where(k => SensitiveHeaders.Contains(k)).ToList();
            foreach (var k in keysToMove)
            {
                string rawVal = src.Headers[k];
                if (!string.IsNullOrEmpty(rawVal) && !rawVal.StartsWith("secret://"))
                {
                    string secretId = $"dyn_header_{src.Id}_{k.ToLowerInvariant()}";
                    try
                    {
                        SecretStorageService.SaveSecret(secretId, rawVal);
                        src.SecretHeaders[k] = secretId;
                        src.Headers.Remove(k);
                        hasChanges = true;
                    }
                    catch (Exception ex)
                    {
                        AppDataPath.LogError($"DynamicDataService.MigrateSensitiveHeaders failed for key {k}", ex);
                    }
                }
            }
        }

        if (hasChanges)
        {
            SaveSourcesInternal(_sources);
        }
    }

    public static OperationResult SaveSources(List<DynamicDataSource> sources)
    {
        try
        {
            foreach (var src in sources)
            {
                var keysToMove = src.Headers.Keys.Where(k => SensitiveHeaders.Contains(k)).ToList();
                foreach (var k in keysToMove)
                {
                    string rawVal = src.Headers[k];
                    if (!string.IsNullOrEmpty(rawVal) && !rawVal.StartsWith("secret://"))
                    {
                        string secretId = $"dyn_header_{src.Id}_{k.ToLowerInvariant()}";
                        SecretStorageService.SaveSecret(secretId, rawVal);
                        src.SecretHeaders[k] = secretId;
                        src.Headers.Remove(k);
                    }
                }
            }

            _sources = sources;
            var result = SaveSourcesInternal(_sources);
            if (result.IsSuccess) SourcesChanged?.Invoke(null, EventArgs.Empty);
            return result;
        }
        catch (Exception ex)
        {
            AppDataPath.LogError("DynamicDataService.SaveSources", ex);
            return OperationResult.Fail($"动态数据源保存失败: {ex.Message}", ex);
        }
    }

    private static OperationResult SaveSourcesInternal(List<DynamicDataSource> sources)
    {
        try
        {
            lock (PersistenceLock)
            {
                string json = JsonSerializer.Serialize(sources, new JsonSerializerOptions { WriteIndented = true });
                SafeFileWriter.WriteAllText(AppDataPath.DynamicDataFile, json);
            }
            return OperationResult.Success("保存成功。");
        }
        catch (Exception ex)
        {
            return OperationResult.Fail($"写入数据文件失败: {ex.Message}", ex);
        }
    }

    internal static OperationResult PersistRuntimeCache() => SaveSourcesInternal(_sources);

    public static async Task<string> FetchValueAsync(DynamicDataSource source, bool forceRefresh = false)
    {
        if (!forceRefresh && source.LastCachedTime.HasValue && source.CacheTtlMinutes > 0)
        {
            if (DateTime.Now - source.LastCachedTime.Value < TimeSpan.FromMinutes(source.CacheTtlMinutes))
            {
                if (!string.IsNullOrEmpty(source.LastCachedValue))
                {
                    return source.LastCachedValue;
                }
            }
        }

        try
        {
            if (source.Type == DynamicDataSourceType.AiText)
            {
                return await FetchAiTextSourceAsync(source);
            }
            else
            {
                return await FetchHttpSourceAsync(source);
            }
        }
        catch (Exception ex)
        {
            source.LastError = ex.Message;
            source.LastErrorTime = DateTime.Now;
            AppDataPath.LogError($"DynamicDataService.FetchValueAsync ({source.Name})", ex);

            return !string.IsNullOrEmpty(source.LastCachedValue) ? source.LastCachedValue : "——";
        }
    }

    private static async Task<string> FetchHttpSourceAsync(DynamicDataSource source)
    {
        var testResult = await TestSourceAsync(source);
        if (!testResult.Success)
        {
            source.LastError = testResult.Error;
            source.LastErrorTime = DateTime.Now;
            return !string.IsNullOrEmpty(source.LastCachedValue) ? source.LastCachedValue : "——";
        }

        source.LastCachedValue = testResult.Value;
        source.LastCachedTime = DateTime.Now;
        source.LastSuccessfulTime = DateTime.Now;
        source.LastError = null;
        SaveSourcesInternal(_sources);
        return testResult.Value;
    }

    public static async Task<DynamicDataRuntimeResult> FetchRuntimeValueAsync(
        DynamicDataSource source,
        CancellationToken cancellationToken = default)
    {
        if (source.Type == DynamicDataSourceType.AiText)
        {
            try
            {
                string value = await FetchAiTextSourceAsync(source);
                return new DynamicDataRuntimeResult
                {
                    Success = string.IsNullOrWhiteSpace(source.LastError),
                    Value = value,
                    Error = source.LastError ?? string.Empty
                };
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                MarkRuntimeError(source, ex.Message);
                return new DynamicDataRuntimeResult { Value = source.LastCachedValue ?? "——", Error = ex.Message };
            }
        }

        try
        {
            bool hasSecrets = source.SecretHeaders.Count > 0;
            EndpointSecurityPolicy.ValidateEndpoint(source.Url, hasSecrets);
            using var request = CreateHttpRequest(source);
            string validationKey = string.Join("\u001f", source.Id, source.Url);
            var validation = HttpValidationStates.GetOrAdd(validationKey, _ => new HttpValidationState());
            if (!string.IsNullOrWhiteSpace(validation.ETag))
                request.Headers.TryAddWithoutValidation("If-None-Match", validation.ETag);
            if (validation.LastModified.HasValue)
                request.Headers.IfModifiedSince = validation.LastModified;

            using var response = HttpSenderOverride != null
                ? await HttpSenderOverride(request)
                : await HttpClient.SendAsync(request, HttpCompletionOption.ResponseContentRead, cancellationToken);
            if (response.StatusCode == HttpStatusCode.NotModified && !string.IsNullOrEmpty(source.LastCachedValue))
            {
                source.LastSuccessfulTime = DateTime.Now;
                source.LastError = null;
                return new DynamicDataRuntimeResult
                {
                    Success = true,
                    NotModified = true,
                    Value = source.LastCachedValue
                };
            }

            response.EnsureSuccessStatusCode();
            string rawContent = await response.Content.ReadAsStringAsync(cancellationToken);
            var result = ProcessRuntimePayload(source, rawContent);
            if (!result.Success) return result;

            validation.ETag = response.Headers.ETag?.ToString();
            validation.LastModified = response.Content.Headers.LastModified;
            return result;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            MarkRuntimeError(source, ex.Message);
            AppDataPath.LogError($"DynamicDataService.FetchRuntimeValueAsync ({source.Name})", ex);
            return new DynamicDataRuntimeResult
            {
                Value = source.LastCachedValue ?? "——",
                Error = ex.Message
            };
        }
    }

    public static DynamicDataRuntimeResult ProcessRuntimePayload(DynamicDataSource source, string rawContent)
    {
        var extraction = ExtractValue(rawContent, source.ExtractionType, source.ExtractionRule);
        if (!extraction.IsSuccess)
        {
            MarkRuntimeError(source, extraction.ErrorMessage);
            return new DynamicDataRuntimeResult { Value = source.LastCachedValue ?? "——", Error = extraction.ErrorMessage };
        }

        var transformed = DynamicValueTransformService.Apply(
            extraction.Value,
            source.TransformMode,
            source.TransformScript);
        if (!transformed.IsSuccess)
        {
            MarkRuntimeError(source, transformed.Error);
            return new DynamicDataRuntimeResult { Value = source.LastCachedValue ?? "——", Error = transformed.Error };
        }

        string value = (source.FormatPrefix ?? "") + transformed.Value + (source.FormatSuffix ?? "");
        source.LastCachedValue = value;
        source.LastCachedTime = DateTime.Now;
        source.LastSuccessfulTime = DateTime.Now;
        source.LastError = null;
        return new DynamicDataRuntimeResult { Success = true, Value = value };
    }

    public static async Task RunPushStreamAsync(
        DynamicDataSource source,
        Func<DynamicDataRuntimeResult, Task> onValue,
        CancellationToken cancellationToken)
    {
        if (source.UpdateMode == DynamicDataUpdateMode.WebSocket ||
            (source.UpdateMode == DynamicDataUpdateMode.Auto &&
             Uri.TryCreate(source.Url, UriKind.Absolute, out var autoUri) &&
             (autoUri.Scheme == "ws" || autoUri.Scheme == "wss")))
        {
            await RunWebSocketStreamAsync(source, onValue, cancellationToken);
            return;
        }

        await RunServerSentEventsAsync(source, onValue, cancellationToken);
    }

    public static async Task<DynamicDataTestResult> TestPushSourceAsync(
        DynamicDataSource source,
        TimeSpan? timeout = null)
    {
        using var cancellation = new CancellationTokenSource(timeout ?? TimeSpan.FromSeconds(10));
        DynamicDataRuntimeResult? captured = null;
        try
        {
            await RunPushStreamAsync(source, result =>
            {
                captured = result;
                cancellation.Cancel();
                return Task.CompletedTask;
            }, cancellation.Token);
        }
        catch (OperationCanceledException) when (captured != null || cancellation.IsCancellationRequested)
        {
            // Expected after the first message or when the test timeout expires.
        }
        catch (Exception ex)
        {
            return new DynamicDataTestResult { Error = ex.Message };
        }

        return captured == null
            ? new DynamicDataTestResult { Error = "等待实时数据超时，未收到 SSE/WebSocket 消息。" }
            : new DynamicDataTestResult
            {
                Success = captured.Success,
                Value = captured.Value,
                Error = captured.Error
            };
    }

    private static async Task RunServerSentEventsAsync(
        DynamicDataSource source,
        Func<DynamicDataRuntimeResult, Task> onValue,
        CancellationToken cancellationToken)
    {
        EndpointSecurityPolicy.ValidateEndpoint(source.Url, source.SecretHeaders.Count > 0);
        using var request = CreateHttpRequest(source);
        request.Headers.Accept.ParseAdd("text/event-stream");
        using var response = await HttpClient.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
        response.EnsureSuccessStatusCode();
        await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
        using var reader = new StreamReader(stream);
        var payload = new StringBuilder();
        while (!cancellationToken.IsCancellationRequested)
        {
            string? line = await reader.ReadLineAsync(cancellationToken);
            if (line == null) break;
            if (line.Length == 0)
            {
                if (payload.Length > 0)
                {
                    var result = ProcessRuntimePayload(source, payload.ToString());
                    payload.Clear();
                    await onValue(result);
                }
                continue;
            }
            if (line.StartsWith("data:", StringComparison.OrdinalIgnoreCase))
            {
                if (payload.Length + line.Length > MaxPushMessageBytes)
                    throw new InvalidOperationException("SSE 单条消息超过 1 MB 安全限制。");
                if (payload.Length > 0) payload.Append('\n');
                payload.Append(line[5..].TrimStart());
            }
        }
    }

    private static async Task RunWebSocketStreamAsync(
        DynamicDataSource source,
        Func<DynamicDataRuntimeResult, Task> onValue,
        CancellationToken cancellationToken)
    {
        EndpointSecurityPolicy.ValidateEndpoint(source.Url, source.SecretHeaders.Count > 0);
        using var socket = new ClientWebSocket();
        foreach (var pair in GetResolvedHeaders(source))
            socket.Options.SetRequestHeader(pair.Key, pair.Value);
        socket.Options.KeepAliveInterval = TimeSpan.FromSeconds(20);
        await socket.ConnectAsync(new Uri(source.Url), cancellationToken);
        if (!string.IsNullOrWhiteSpace(source.WebSocketSubscribeMessage))
        {
            byte[] subscription = Encoding.UTF8.GetBytes(source.WebSocketSubscribeMessage);
            await socket.SendAsync(subscription, WebSocketMessageType.Text, endOfMessage: true, cancellationToken);
        }

        byte[] buffer = new byte[8192];
        using var message = new MemoryStream();
        while (socket.State == WebSocketState.Open && !cancellationToken.IsCancellationRequested)
        {
            WebSocketReceiveResult received = await socket.ReceiveAsync(buffer, cancellationToken);
            if (received.MessageType == WebSocketMessageType.Close) break;
            if (received.MessageType != WebSocketMessageType.Text) continue;
            if (message.Length + received.Count > MaxPushMessageBytes)
                throw new InvalidOperationException("WebSocket 单条消息超过 1 MB 安全限制。");
            message.Write(buffer, 0, received.Count);
            if (!received.EndOfMessage) continue;

            string payload = Encoding.UTF8.GetString(message.GetBuffer(), 0, checked((int)message.Length));
            message.SetLength(0);
            await onValue(ProcessRuntimePayload(source, payload));
        }
    }

    private static Dictionary<string, string> GetResolvedHeaders(DynamicDataSource source)
    {
        var result = new Dictionary<string, string>(source.Headers, StringComparer.OrdinalIgnoreCase);
        foreach (var pair in source.SecretHeaders)
        {
            string? value = SecretStorageService.GetSecret(pair.Value);
            if (!string.IsNullOrEmpty(value)) result[pair.Key] = value;
        }
        return result;
    }

    private static void MarkRuntimeError(DynamicDataSource source, string error)
    {
        source.LastError = error;
        source.LastErrorTime = DateTime.Now;
    }

    public static async Task<DynamicDataTestResult> TestSourceAsync(DynamicDataSource source)
    {
        try
        {
            bool hasSecrets = source.SecretHeaders.Count > 0;
            EndpointSecurityPolicy.ValidateEndpoint(source.Url, hasSecrets);
            using var request = CreateHttpRequest(source);
            using var response = HttpSenderOverride != null
                ? await HttpSenderOverride(request)
                : await HttpClient.SendAsync(request);
            response.EnsureSuccessStatusCode();

            string rawContent = await response.Content.ReadAsStringAsync();
            var extraction = ExtractValue(rawContent, source.ExtractionType, source.ExtractionRule);
            if (!extraction.IsSuccess)
            {
                return new DynamicDataTestResult { RawContent = rawContent, Error = extraction.ErrorMessage };
            }

            var transformed = DynamicValueTransformService.Apply(
                extraction.Value,
                source.TransformMode,
                source.TransformScript);
            if (!transformed.IsSuccess)
            {
                return new DynamicDataTestResult { RawContent = rawContent, Error = transformed.Error };
            }

            return new DynamicDataTestResult
            {
                Success = true,
                RawContent = rawContent,
                Value = (source.FormatPrefix ?? "") + transformed.Value + (source.FormatSuffix ?? "")
            };
        }
        catch (Exception ex)
        {
            return new DynamicDataTestResult { Error = ex.Message };
        }
    }

    private static HttpRequestMessage CreateHttpRequest(DynamicDataSource source)
    {
        var request = new HttpRequestMessage(
            source.Method.Equals("POST", StringComparison.OrdinalIgnoreCase) ? HttpMethod.Post : HttpMethod.Get,
            source.Url);
        request.Headers.UserAgent.ParseAdd($"NewDesk/{AppVersionService.Version}");

        foreach (var pair in source.Headers)
        {
            request.Headers.TryAddWithoutValidation(pair.Key, pair.Value);
        }
        foreach (var pair in source.SecretHeaders)
        {
            string? value = SecretStorageService.GetSecret(pair.Value);
            if (!string.IsNullOrEmpty(value))
            {
                request.Headers.TryAddWithoutValidation(pair.Key, value);
            }
        }

        return request;
    }

    private static async Task<string> FetchAiTextSourceAsync(DynamicDataSource source)
    {
        if (string.IsNullOrWhiteSpace(source.AiPrompt))
        {
            return source.LastCachedValue ?? "——";
        }

        AiProviderConfig? provider = null;
        if (!string.IsNullOrEmpty(source.AiProviderId))
        {
            provider = AiProviderRegistry.GetAllProviders().FirstOrDefault(p => p.ProviderId == source.AiProviderId);
        }

        provider ??= AiProviderRegistry.GetDefaultProvider();
        if (provider == null)
        {
            source.LastError = "No AI Provider available";
            source.LastErrorTime = DateTime.Now;
            return source.LastCachedValue ?? "——";
        }

        bool isLocal = NetworkEndpointClassifier.IsLocalEndpoint(provider.BaseUrl);
        var settings = SettingsService.LoadSettings();

        if (!isLocal)
        {
            if (!source.AllowBackgroundCloudRequests || !settings.AllowBackgroundCloudRequests)
            {
                source.LastError = "后台云端 AI 请求未获持久授权";
                source.LastErrorTime = DateTime.Now;
                return source.LastCachedValue ?? "——";
            }
        }

        var req = new AiTurnRequest
        {
            UserPrompt = source.AiPrompt,
            TaskProfile = AiTaskProfile.WallpaperGeneration,
            PreferredProvider = provider,
            ModelOverride = source.AiModelId,
            CloudRequestMode = CloudRequestMode.PreAuthorizedBackground,
            DataCategories = AiDataCategory.DynamicData,
            DataSensitivity = DataSensitivity.Personal,
            EnableTools = false
        };

        var resp = await AiOrchestrator.ExecuteTurnAsync(req);
        string result = (source.FormatPrefix ?? "") + (resp.Content ?? "").Trim() + (source.FormatSuffix ?? "");

        if (!string.IsNullOrEmpty(resp.Content))
        {
            source.LastCachedValue = result;
            source.LastCachedTime = DateTime.Now;
            source.LastSuccessfulTime = DateTime.Now;
            source.LastError = null;
            SaveSourcesInternal(_sources);
            return result;
        }

        return source.LastCachedValue ?? "——";
    }

    public static ExtractionResult Extract(string rawContent, string extractionType, string rule)
    {
        if (string.IsNullOrEmpty(rule) || extractionType == "Raw") return ExtractionResult.Success(rawContent);

        if (extractionType == "JsonPath" || extractionType == "JSONPath" || extractionType == "Json")
        {
            if (JsonPathExtractor.TryExtract(rawContent, rule, out string val))
            {
                return ExtractionResult.Success(val);
            }
            return ExtractionResult.Fail($"JsonPath extraction failed for rule '{rule}'.");
        }

        if (extractionType == "Regex")
        {
            try
            {
                var match = Regex.Match(rawContent, rule);
                if (match.Success)
                {
                    string res = match.Groups.Count > 1 ? match.Groups[1].Value : match.Value;
                    return ExtractionResult.Success(res);
                }
            }
            catch (Exception ex)
            {
                return ExtractionResult.Fail($"Regex evaluation error: {ex.Message}");
            }
            return ExtractionResult.Fail($"Regex match failed for rule '{rule}'.");
        }

        return ExtractionResult.Success(rawContent);
    }

    private static ExtractionResult ExtractValue(string rawContent, string extractionType, string rule) =>
        Extract(rawContent, extractionType, rule);

    public static List<DynamicDataSource> GetDefaultPresets()
    {
        return new List<DynamicDataSource>
        {
            new DynamicDataSource
            {
                Id = "preset_weather",
                Name = "北京实时天气",
                Type = DynamicDataSourceType.Http,
                Url = "https://wttr.in/Beijing?format=j1",
                ExtractionType = "Regex",
                ExtractionRule = "\"temp_C\":\\s*\"(\\d+)\"",
                FormatPrefix = "北京：",
                FormatSuffix = "°C",
                CacheTtlMinutes = 30
            },
            new DynamicDataSource
            {
                Id = "preset_crypto",
                Name = "Bitcoin 比特币价格",
                Type = DynamicDataSourceType.Http,
                Url = "https://api.coindesk.com/v1/bpi/currentprice.json",
                ExtractionType = "JsonPath",
                ExtractionRule = "$.bpi.USD.rate",
                FormatPrefix = "BTC: $",
                FormatSuffix = "",
                CacheTtlMinutes = 10
            }
        };
    }
}
