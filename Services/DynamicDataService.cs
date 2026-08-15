using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using NewDesk.Models;
using NewDesk.Models.DynamicData;
using NewDesk.Models.Security;
using NewDesk.Services.DynamicData;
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

public static class DynamicDataService
{
    private static readonly HttpClient HttpClient = new() { Timeout = TimeSpan.FromSeconds(10) };
    internal static Func<HttpRequestMessage, Task<HttpResponseMessage>>? HttpSenderOverride { get; set; }
    private static List<DynamicDataSource> _sources = new();
    private static readonly DynamicDataFetcherRouter FetcherRouter = new(new IDynamicDataFetcher[]
    {
        new HttpApiDynamicDataFetcher(),
        new StaticHtmlDynamicDataFetcher(),
        new BrowserDomDynamicDataFetcher()
    });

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
                bool requiresSave = false;
                // Generated-text sources from older releases are intentionally ignored.
                // Numeric checks preserve compatibility without retaining the removed
                // enum members or network implementation.
                if (_sources.RemoveAll(source =>
                        (int)source.Type == 1 ||
                        source.Recipe != null && (int)source.Recipe.AcquisitionKind == 3) > 0)
                {
                    requiresSave = true;
                }
                foreach (DynamicDataSource source in _sources)
                    requiresSave |= DynamicValuePresentationService.EnsureCachedPreviewHasAffixes(source);
                if (requiresSave) SaveSources(_sources);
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
                DynamicValuePresentationService.EnsureCachedPreviewHasAffixes(src);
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
            return SaveSourcesInternal(_sources);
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
            string json = JsonSerializer.Serialize(sources, new JsonSerializerOptions { WriteIndented = true });
            SafeFileWriter.WriteAllText(AppDataPath.DynamicDataFile, json);
            return OperationResult.Success("保存成功。");
        }
        catch (Exception ex)
        {
            return OperationResult.Fail($"写入数据文件失败: {ex.Message}", ex);
        }
    }

    public static async Task<string> FetchValueAsync(DynamicDataSource source, bool forceRefresh = false)
    {
        return await FetchValueAsync(source, forceRefresh, CancellationToken.None);
    }

    public static async Task<string> FetchValueAsync(
        DynamicDataSource source,
        bool forceRefresh,
        CancellationToken cancellationToken)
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
            DynamicFetchResult result = await FetcherRouter.FetchAsync(source, cancellationToken);
            DynamicFetchResult resolved = DynamicDataFetchStateResolver.Apply(source, result, DateTime.Now);
            SaveSourcesInternal(_sources);
            return resolved.Success ? resolved.Value : "——";
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            source.LastError = ex.Message;
            source.LastErrorTime = DateTime.Now;
            source.Health = string.IsNullOrEmpty(source.LastCachedValue)
                ? DynamicDataSourceHealth.Broken
                : DynamicDataSourceHealth.Degraded;
            AppDataPath.LogError($"DynamicDataService.FetchValueAsync ({source.Name})", ex);
            SaveSourcesInternal(_sources);

            return !string.IsNullOrEmpty(source.LastCachedValue) ? source.LastCachedValue : "——";
        }
    }

    internal static async Task<DynamicFetchResult> FetchHttpRecipeAsync(
        DynamicDataSource source,
        CancellationToken cancellationToken)
    {
        var testResult = await TestSourceAsync(source, cancellationToken);
        if (!testResult.Success)
            return DynamicFetchResult.Failed(testResult.Error, rawContent: testResult.RawContent);

        return DynamicFetchResult.Succeeded(testResult.Value, testResult.RawContent);
    }

    public static async Task<OperationResult<ApiResponseInspectionResult>> InspectHttpResponseAsync(
        DynamicDataSource source,
        CancellationToken cancellationToken = default)
    {
        try
        {
            DynamicExtractionRecipe configured = LegacyDynamicDataRecipeAdapter.Resolve(source);
            var requestRecipe = new DynamicExtractionRecipe
            {
                AcquisitionKind = DynamicDataAcquisitionKind.HttpApi,
                ExtractionKind = DynamicDataExtractionKind.Raw,
                RequestUrl = configured.RequestUrl,
                Method = configured.Method
            };
            DynamicExtractionRecipeValidationResult validation = DynamicExtractionRecipeValidator.Validate(
                requestRecipe,
                allowLegacyPost: source.Recipe == null);
            if (!validation.IsValid)
                return OperationResult<ApiResponseInspectionResult>.Fail(string.Join(" ", validation.Errors));

            EndpointSecurityPolicy.ValidateEndpoint(requestRecipe.RequestUrl, source.SecretHeaders.Count > 0);
            using var request = CreateHttpRequest(source, requestRecipe);
            using HttpResponseMessage response = HttpSenderOverride != null
                ? await HttpSenderOverride(request)
                : await HttpClient.SendAsync(request, cancellationToken);
            response.EnsureSuccessStatusCode();
            if (response.Content.Headers.ContentLength > 4 * 1024 * 1024L)
                return OperationResult<ApiResponseInspectionResult>.Fail("响应内容超过 4 MB，无法安全预览。");
            string content = await response.Content.ReadAsStringAsync(cancellationToken);
            if (content.Length > 4 * 1024 * 1024)
                return OperationResult<ApiResponseInspectionResult>.Fail("响应内容超过 4 MB，无法安全预览。");
            return OperationResult<ApiResponseInspectionResult>.Success(
                ApiResponseInspector.Inspect(content, response.Content.Headers.ContentType?.MediaType));
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            return OperationResult<ApiResponseInspectionResult>.Fail(ex.Message, ex);
        }
    }

    public static async Task<DynamicDataTestResult> TestSourceAsync(
        DynamicDataSource source,
        CancellationToken cancellationToken = default)
    {
        try
        {
            DynamicExtractionRecipe recipe = LegacyDynamicDataRecipeAdapter.Resolve(source);
            DynamicExtractionRecipeValidationResult validation = DynamicExtractionRecipeValidator.Validate(
                recipe,
                allowLegacyPost: source.Recipe == null);
            if (!validation.IsValid)
                return new DynamicDataTestResult { Error = string.Join(" ", validation.Errors) };
            if (recipe.AcquisitionKind != DynamicDataAcquisitionKind.HttpApi)
                return new DynamicDataTestResult { Error = "该数据源不是 HTTP API 获取方案。" };

            bool hasSecrets = source.SecretHeaders.Count > 0;
            EndpointSecurityPolicy.ValidateEndpoint(recipe.RequestUrl, hasSecrets);
            using var request = CreateHttpRequest(source, recipe);
            using var response = HttpSenderOverride != null
                ? await HttpSenderOverride(request)
                : await HttpClient.SendAsync(request, cancellationToken);
            response.EnsureSuccessStatusCode();

            string rawContent = await response.Content.ReadAsStringAsync(cancellationToken);
            var extraction = Extract(rawContent, recipe);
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
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            return new DynamicDataTestResult { Error = ex.Message };
        }
    }

    private static HttpRequestMessage CreateHttpRequest(
        DynamicDataSource source,
        DynamicExtractionRecipe recipe)
    {
        var request = new HttpRequestMessage(
            source.Recipe == null && string.Equals(recipe.Method, "POST", StringComparison.OrdinalIgnoreCase)
                ? HttpMethod.Post
                : HttpMethod.Get,
            recipe.RequestUrl);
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

        if (extractionType is "XmlPath" or "XPath" or "Xml")
        {
            return ApiResponseInspector.TryExtractXml(rawContent, rule, out string val)
                ? ExtractionResult.Success(val)
                : ExtractionResult.Fail($"XPath extraction failed for rule '{rule}'.");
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

    public static ExtractionResult Extract(string rawContent, DynamicExtractionRecipe recipe)
    {
        ArgumentNullException.ThrowIfNull(recipe);
        return recipe.ExtractionKind switch
        {
            DynamicDataExtractionKind.Raw => ExtractionResult.Success(rawContent),
            DynamicDataExtractionKind.JsonPath => Extract(rawContent, "JsonPath", recipe.JsonPath ?? string.Empty),
            DynamicDataExtractionKind.XmlPath => Extract(rawContent, "XmlPath", recipe.XmlPath ?? string.Empty),
            DynamicDataExtractionKind.Regex => Extract(rawContent, "Regex", recipe.RegexPattern ?? string.Empty),
            DynamicDataExtractionKind.CssText => ApiResponseInspector.TryExtractHtml(rawContent, recipe.CssSelectors, null, out string text)
                ? ExtractionResult.Success(text)
                : ExtractionResult.Fail("CSS 选择器未找到可用文字。"),
            DynamicDataExtractionKind.CssAttribute => ApiResponseInspector.TryExtractHtml(rawContent, recipe.CssSelectors, recipe.AttributeName, out string attribute)
                ? ExtractionResult.Success(attribute)
                : ExtractionResult.Fail("CSS 选择器未找到可用属性。"),
            _ => ExtractionResult.Fail($"{recipe.ExtractionKind} 不能用于 HTTP API 响应提取。")
        };
    }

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
