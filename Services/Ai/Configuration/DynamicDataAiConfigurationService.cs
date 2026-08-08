using System.Text.Json;
using System.Text.Json.Serialization;
using NewDesk.Models;
using NewDesk.Models.Ai;
using NewDesk.Models.Ai.Configuration;

namespace NewDesk.Services.Ai.Configuration;

public interface IDynamicDataAiModelClient
{
    Task<string> CompleteAsync(AiTurnRequest request, CancellationToken cancellationToken);
}

public sealed class OrchestratorDynamicDataAiModelClient : IDynamicDataAiModelClient
{
    public async Task<string> CompleteAsync(AiTurnRequest request, CancellationToken cancellationToken) =>
        (await AiOrchestrator.ExecuteTurnAsync(request, cancellationToken: cancellationToken)).Content;
}

public sealed class DynamicDataAiConfigurationResult
{
    public bool IsSuccess => Draft != null;
    public DynamicDataSource? Draft { get; init; }
    public string CurrentPreview { get; init; } = string.Empty;
    public string RecommendedPreview { get; init; } = string.Empty;
    public string Error { get; init; } = string.Empty;
    public int ModelRequestCount { get; init; }
}

public sealed class DynamicDataAiConfigurationService
{
    private const int MaxRawContentLength = 16 * 1024;
    private readonly IDynamicDataAiModelClient _modelClient;
    private static readonly JsonSerializerOptions StrictOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase, allowIntegerValues: false) }
    };

    public DynamicDataAiConfigurationService(IDynamicDataAiModelClient? modelClient = null)
    {
        _modelClient = modelClient ?? new OrchestratorDynamicDataAiModelClient();
    }

    public async Task<DynamicDataAiConfigurationResult> ConfigureAsync(
        DynamicDataSource source,
        string userIntent,
        AiProviderConfig? provider = null,
        Func<CloudSendPreview, Task<bool>>? cloudConsentCallback = null,
        CancellationToken cancellationToken = default)
    {
        var testResult = await DynamicDataService.TestSourceAsync(source);
        if (string.IsNullOrEmpty(testResult.RawContent))
            return new DynamicDataAiConfigurationResult { Error = testResult.Error };
        return await ConfigureFromRawAsync(
            source,
            userIntent,
            testResult.RawContent,
            provider,
            cloudConsentCallback,
            cancellationToken);
    }

    public async Task<DynamicDataAiConfigurationResult> ConfigureFromRawAsync(
        DynamicDataSource source,
        string userIntent,
        string rawContent,
        AiProviderConfig? provider = null,
        Func<CloudSendPreview, Task<bool>>? cloudConsentCallback = null,
        CancellationToken cancellationToken = default)
    {
        if (source.Type != DynamicDataSourceType.Http)
            return new DynamicDataAiConfigurationResult { Error = "AI 配置助手只处理 HTTP 数据源。" };
        string redacted = SecretRedactor.Redact(rawContent);
        if (redacted.Length > MaxRawContentLength) redacted = redacted[..MaxRawContentLength];
        var request = CreateTurnRequest(source, userIntent, redacted, provider, cloudConsentCallback);

        string response = await _modelClient.CompleteAsync(request, cancellationToken);
        int requestCount = 1;
        var recommendation = Parse(response, out string error);
        var validated = recommendation == null ? null : ValidateAndCreateDraft(source, rawContent, recommendation, out error);
        if (validated == null)
        {
            request.UserPrompt = $"以下建议无法解析或无法从原响应提取数据。只修正结构或提取规则，不要改变用户意图。\nError: {error}\nRaw response:\n{redacted}\nPrevious recommendation:\n{SecretRedactor.Redact(response)}";
            response = await _modelClient.CompleteAsync(request, cancellationToken);
            requestCount++;
            recommendation = Parse(response, out error);
            validated = recommendation == null ? null : ValidateAndCreateDraft(source, rawContent, recommendation, out error);
        }

        if (validated == null)
        {
            return new DynamicDataAiConfigurationResult
            {
                Error = $"AI 建议未通过本地提取验证：{error}",
                ModelRequestCount = requestCount
            };
        }

        var current = DynamicDataService.Extract(rawContent, source.ExtractionType, source.ExtractionRule);
        var recommended = DynamicDataService.Extract(rawContent, validated.ExtractionType, validated.ExtractionRule);
        return new DynamicDataAiConfigurationResult
        {
            Draft = validated,
            CurrentPreview = current.IsSuccess ? source.FormatPrefix + current.Value + source.FormatSuffix : current.ErrorMessage,
            RecommendedPreview = validated.FormatPrefix + recommended.Value + validated.FormatSuffix,
            ModelRequestCount = requestCount
        };
    }

    private static AiTurnRequest CreateTurnRequest(
        DynamicDataSource source,
        string userIntent,
        string redactedRaw,
        AiProviderConfig? provider,
        Func<CloudSendPreview, Task<bool>>? cloudConsentCallback)
    {
        return new AiTurnRequest
        {
            PreferredProvider = provider,
            UserPrompt = $"User intent: {userIntent}\nCurrent source name: {source.Name}\nExisting extraction type: {source.ExtractionType}\nExisting rule: {source.ExtractionRule}\nRedacted raw response:\n{redactedRaw}\nReturn exactly one JSON object with only: name, extractionType, extractionRule, formatPrefix, formatSuffix. Never return URL, headers, API keys, or secret headers.",
            SystemPromptOverride = "You configure extraction from an already-fetched HTTP response. Return one strict JSON object only. Never invent URLs, headers, or credentials.",
            Temperature = 0.2,
            MaxTokens = 1024,
            EnableTools = false,
            DataSensitivity = DataSensitivity.Personal,
            DataCategories = AiDataCategory.UserPrompt | AiDataCategory.DynamicData,
            OneTimeAllowedCategories = AiDataCategory.DynamicData,
            CloudConsentCallback = cloudConsentCallback,
            CloudRequestMode = CloudRequestMode.Interactive
        };
    }

    private static DynamicDataAiRecommendation? Parse(string response, out string error)
    {
        error = string.Empty;
        string candidate = response.Trim();
        int start = candidate.IndexOf('{');
        int end = candidate.LastIndexOf('}');
        if (start >= 0 && end >= start) candidate = candidate[start..(end + 1)];
        try
        {
            return JsonSerializer.Deserialize<DynamicDataAiRecommendation>(candidate, StrictOptions);
        }
        catch (JsonException ex)
        {
            error = ex.Message;
            return null;
        }
    }

    private static DynamicDataSource? ValidateAndCreateDraft(
        DynamicDataSource source,
        string rawContent,
        DynamicDataAiRecommendation recommendation,
        out string error)
    {
        error = string.Empty;
        if (recommendation.ExtractionType is not ("JsonPath" or "Regex" or "Raw"))
        {
            error = "未知 ExtractionType。";
            return null;
        }
        var extraction = DynamicDataService.Extract(rawContent, recommendation.ExtractionType, recommendation.ExtractionRule);
        if (!extraction.IsSuccess)
        {
            error = extraction.ErrorMessage;
            return null;
        }

        return new DynamicDataSource
        {
            Id = source.Id,
            Name = string.IsNullOrWhiteSpace(recommendation.Name) ? source.Name : recommendation.Name.Trim(),
            Type = source.Type,
            Url = source.Url,
            Method = source.Method,
            Headers = new Dictionary<string, string>(source.Headers),
            SecretHeaders = new Dictionary<string, string>(source.SecretHeaders),
            ExtractionType = recommendation.ExtractionType,
            ExtractionRule = recommendation.ExtractionRule,
            FormatPrefix = recommendation.FormatPrefix,
            FormatSuffix = recommendation.FormatSuffix,
            RefreshIntervalMinutes = source.RefreshIntervalMinutes,
            CacheTtlMinutes = source.CacheTtlMinutes,
            LastCachedValue = source.LastCachedValue,
            LastCachedTime = source.LastCachedTime,
            LastSuccessfulTime = source.LastSuccessfulTime,
            LastError = source.LastError,
            LastErrorTime = source.LastErrorTime
        };
    }
}
