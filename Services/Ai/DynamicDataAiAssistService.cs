using System.Text.Json;
using System.Text.Json.Serialization;
using NewDesk.Models.Ai;
using NewDesk.Models.DynamicData;
using NewDesk.Services.Ai.Configuration;
using NewDesk.Services.DynamicData;
using NewDesk.Services.Security;

namespace NewDesk.Services.Ai;

public sealed class DynamicDataAiAssistResult
{
    public bool IsSuccess => Candidate != null && Presentation?.IsValid == true;
    public DynamicDataDiscoveryCandidate? Candidate { get; init; }
    public DynamicValuePresentation? Format { get; init; }
    public DynamicValuePresentationResult? Presentation { get; init; }
    public string Reason { get; init; } = string.Empty;
    public string Error { get; init; } = string.Empty;
}

public sealed class DynamicDataAiAssistService
{
    private const int MaxSnippet = 512;
    private readonly IDynamicDataAiModelClient _modelClient;
    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNameCaseInsensitive = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase, allowIntegerValues: false) }
    };

    public DynamicDataAiAssistService(IDynamicDataAiModelClient? modelClient = null)
    {
        _modelClient = modelClient ?? new OrchestratorDynamicDataAiModelClient();
    }

    public async Task<DynamicDataAiAssistResult> RecommendAsync(
        WebElementSelection selection,
        IReadOnlyList<DynamicDataDiscoveryCandidate> candidates,
        string userFormatRequest,
        AiProviderConfig? provider = null,
        Func<CloudSendPreview, Task<bool>>? cloudConsentCallback = null,
        CancellationToken cancellationToken = default)
    {
        var allowed = candidates.Where(candidate => candidate.ValidationResult.IsValid).ToList();
        if (allowed.Count == 0) return new DynamicDataAiAssistResult { Error = "没有经过本地验证的候选方式。" };

        string metadata = string.Join("\n", allowed.Select(candidate =>
            $"- id={candidate.Id}; kind={candidate.AcquisitionKind}; stability={(int)candidate.StabilityRating}; cost={candidate.ResourceCost}; snippet={Limit(candidate.DisplayValue)}"));
        var request = new AiTurnRequest
        {
            PreferredProvider = provider,
            UserPrompt = $"User display request: {Limit(userFormatRequest)}\nSelected text: {Limit(selection.SelectedText)}\nNearby text: {Limit(selection.NearbyText)}\nAllowed candidates:\n{metadata}\nReturn only candidateId, reason, and format. format contains kind, decimalPlaces, prefix, suffix, normalizeWhitespace.",
            SystemPromptOverride = "Choose exactly one candidate ID from the supplied allowlist and propose a typed display format. Never invent or return URLs, selectors, JSONPath, regex, headers, credentials, scripts, JavaScript, or C#. Format kind must be raw, number, percent, currency, fileSize, or custom. Currency preserves the selected currency and never converts it. Return one strict JSON object only.",
            Temperature = 0.1,
            MaxTokens = 800,
            EnableTools = false,
            DataSensitivity = DataSensitivity.Personal,
            DataCategories = AiDataCategory.UserPrompt | AiDataCategory.DynamicData,
            OneTimeAllowedCategories = AiDataCategory.DynamicData,
            CloudRequestMode = CloudRequestMode.Interactive,
            CloudConsentCallback = cloudConsentCallback
        };

        string response = await _modelClient.CompleteAsync(request, cancellationToken);
        Recommendation? recommendation;
        try
        {
            recommendation = JsonSerializer.Deserialize<Recommendation>(ExtractObject(response), Options);
        }
        catch (JsonException ex)
        {
            return new DynamicDataAiAssistResult { Error = $"AI 返回格式无效：{ex.Message}" };
        }
        if (recommendation == null) return new DynamicDataAiAssistResult { Error = "AI 没有返回建议。" };
        DynamicDataDiscoveryCandidate? selected = allowed.FirstOrDefault(candidate =>
            string.Equals(candidate.Id, recommendation.CandidateId, StringComparison.Ordinal));
        if (selected == null) return new DynamicDataAiAssistResult { Error = "AI 选择了候选列表之外的获取方式，已拒绝。" };
        DynamicValuePresentationResult presentation = DynamicValuePresentationService.Build(selected.DisplayValue, recommendation.Format);
        if (!presentation.IsValid) return new DynamicDataAiAssistResult { Error = $"AI 格式建议未通过本地验证：{presentation.Error}" };
        return new DynamicDataAiAssistResult
        {
            Candidate = selected,
            Format = recommendation.Format,
            Presentation = presentation,
            Reason = SecretRedactor.Redact(recommendation.Reason)
        };
    }

    private static string Limit(string? value)
    {
        string redacted = SecretRedactor.Redact(value ?? string.Empty).Replace("\r", " ").Replace("\n", " ");
        return redacted.Length <= MaxSnippet ? redacted : redacted[..MaxSnippet];
    }

    private static string ExtractObject(string response)
    {
        int start = response.IndexOf('{');
        int end = response.LastIndexOf('}');
        return start >= 0 && end >= start ? response[start..(end + 1)] : response.Trim();
    }

    private sealed class Recommendation
    {
        public string CandidateId { get; set; } = string.Empty;
        public string Reason { get; set; } = string.Empty;
        public DynamicValuePresentation Format { get; set; } = new();
    }
}
