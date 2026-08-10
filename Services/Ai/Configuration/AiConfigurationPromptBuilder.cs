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

    public static string BuildUserPrompt(AiConfigurationRequest request) => BuildOriginalContext(request) + """

        Output requirements:
        Return one JSON object that conforms exactly to the JSON Schema above.
        Use version 1. Use null or omit optional setting changes. Never return file paths or arbitrary URLs.
        A dynamicDataDrafts item must have a non-empty unique draftRef. A wallpaper dataSource element uses
        dataSourceRef to reference either one existing dynamic data ID or one draftRef from this plan.
        """;

    public static string BuildRepairPrompt(
        AiConfigurationRequest originalRequest,
        string invalidResponse,
        string parseError)
    {
        string safeResponse = SecretRedactor.Redact(invalidResponse);
        if (safeResponse.Length > 16_384) safeResponse = safeResponse[..16_384];
        string safeError = SecretRedactor.Redact(parseError);
        if (safeError.Length > 2_048) safeError = safeError[..2_048];

        return $$"""
            Repair the invalid JSON below without changing the original user intent.
            This is the only repair attempt. Return exactly one corrected JSON object and nothing else.

            {{BuildOriginalContext(originalRequest)}}

            Parse error:
            {{safeError}}

            Invalid response:
            {{safeResponse}}
            """;
    }

    private static string BuildOriginalContext(AiConfigurationRequest request)
    {
        string snapshot = JsonSerializer.Serialize(request.Snapshot, AiStructuredPlanParser.StrictOptions);
        AiConfigurationPromptContract contract = AiConfigurationSchemaProvider.Create(request.Snapshot);
        return $$"""
            Original user intent:
            {{SecretRedactor.Redact(request.UserIntent)}}

            Setup mode: {{request.Mode}}
            Include wallpaper: {{request.IncludeWallpaper}}
            Include dynamic data: {{request.IncludeDynamicData}}

            Sanitized NewDesk snapshot:
            {{snapshot}}

            Exact JSON Schema (additional properties are forbidden):
            {{contract.ExactSchema}}

            Allowed provider IDs and model IDs:
            {{contract.AllowedProviderModels}}

            Existing dynamic data IDs:
            {{contract.ExistingDynamicDataIds}}

            Installed font allowlist:
            {{contract.InstalledFontAllowlist}}
            """;
    }
}
