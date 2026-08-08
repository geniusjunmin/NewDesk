using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using NewDesk.Models.Ai.Configuration;

namespace NewDesk.Services.Ai.Configuration;

public sealed class AiStructuredPlanParseResult
{
    public bool IsSuccess => Plan != null;
    public AiConfigurationPlan? Plan { get; init; }
    public string Error { get; init; } = string.Empty;
}

public static class AiStructuredPlanParser
{
    internal static readonly JsonSerializerOptions StrictOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase, allowIntegerValues: false) }
    };

    public static AiStructuredPlanParseResult Parse(string content)
    {
        if (string.IsNullOrWhiteSpace(content)) return Failure("AI 返回内容为空。");

        foreach (string candidate in GetCandidates(content))
        {
            try
            {
                var plan = JsonSerializer.Deserialize<AiConfigurationPlan>(candidate, StrictOptions);
                if (plan != null) return new AiStructuredPlanParseResult { Plan = plan };
            }
            catch (JsonException ex)
            {
                if (candidate == GetCandidates(content).Last()) return Failure(ex.Message);
            }
        }

        return Failure("未找到完整 JSON 对象。");
    }

    private static IReadOnlyList<string> GetCandidates(string content)
    {
        string trimmed = content.Trim();
        var candidates = new List<string> { trimmed };
        string unfenced = StripOuterFence(trimmed);
        if (!string.Equals(unfenced, trimmed, StringComparison.Ordinal)) candidates.Add(unfenced);
        string? extracted = ExtractFirstJsonObject(unfenced);
        if (!string.IsNullOrEmpty(extracted) && !candidates.Contains(extracted, StringComparer.Ordinal))
            candidates.Add(extracted);
        return candidates;
    }

    private static string StripOuterFence(string value)
    {
        if (!value.StartsWith("```", StringComparison.Ordinal) || !value.EndsWith("```", StringComparison.Ordinal))
            return value;
        int firstLineEnd = value.IndexOf('\n');
        if (firstLineEnd < 0) return value;
        return value[(firstLineEnd + 1)..^3].Trim();
    }

    private static string? ExtractFirstJsonObject(string value)
    {
        int start = value.IndexOf('{');
        if (start < 0) return null;
        int depth = 0;
        bool inString = false;
        bool escaped = false;
        for (int index = start; index < value.Length; index++)
        {
            char character = value[index];
            if (inString)
            {
                if (escaped) escaped = false;
                else if (character == '\\') escaped = true;
                else if (character == '"') inString = false;
                continue;
            }

            if (character == '"') inString = true;
            else if (character == '{') depth++;
            else if (character == '}' && --depth == 0) return value[start..(index + 1)];
        }
        return null;
    }

    private static AiStructuredPlanParseResult Failure(string error) => new() { Error = error };
}
