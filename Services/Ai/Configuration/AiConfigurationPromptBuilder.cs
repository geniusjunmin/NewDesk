using System.Text.Json;
using NewDesk.Models.Ai.Configuration;

namespace NewDesk.Services.Ai.Configuration;

public static class AiConfigurationPromptBuilder
{
    public const string SystemPrompt = """
        You are the NewDesk configuration planner.
        Your job is to transform the user's preferences into a safe NewDesk configuration plan.
        You DO NOT directly modify the application.
        Return exactly one JSON object matching the supplied schema. Do not use Markdown fences.
        Never request or expose passwords, master passwords, TOTP secrets, API keys, or secret headers.
        Never invent provider IDs, model IDs, data source IDs, or font names.
        Only use IDs and names supplied in the context.
        Prefer privacy-preserving settings.
        Do not loosen AI privacy settings unless the user explicitly requests cloud functionality.
        If cloud background AI is not authorized, do not silently enable it.
        For wallpaper layouts, avoid overlapping elements, use supplied safe image zones, keep margins, and favor readability and high contrast.
        If information is essential but missing, return needsClarification=true.
        """;

    public static string BuildUserPrompt(AiConfigurationRequest request)
    {
        string snapshot = JsonSerializer.Serialize(request.Snapshot, AiStructuredPlanParser.StrictOptions);
        return $$"""
            User intent:
            {{request.UserIntent}}

            Setup mode: {{request.Mode}}
            Include wallpaper: {{request.IncludeWallpaper}}
            Include dynamic data: {{request.IncludeDynamicData}}

            Sanitized NewDesk snapshot:
            {{snapshot}}

            Return one JSON object with these top-level fields only:
            version, title, summary, needsClarification, questions, settings, wallpaper, dynamicDataDrafts, reasons, warnings.
            Version must be 1. Use null or omit optional changes. Never return file paths or arbitrary URLs.
            """;
    }

    public static string BuildRepairPrompt(string invalidResponse, string parseError)
    {
        string safeResponse = SecretRedactor.Redact(invalidResponse);
        if (safeResponse.Length > 16_384) safeResponse = safeResponse[..16_384];
        return $$"""
            以下 JSON 不符合 schema。只修正结构问题，不要改变用户意图。
            Error: {{parseError}}
            Invalid response:
            {{safeResponse}}
            Return exactly one corrected JSON object and nothing else.
            """;
    }
}
