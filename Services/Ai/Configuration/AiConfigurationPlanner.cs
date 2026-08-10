using NewDesk.Models.Ai;
using NewDesk.Models.Ai.Configuration;

namespace NewDesk.Services.Ai.Configuration;

public interface IAiConfigurationModelClient
{
    Task<string> CompleteAsync(AiTurnRequest request, CancellationToken cancellationToken);
}

public sealed class OrchestratorConfigurationModelClient : IAiConfigurationModelClient
{
    public async Task<string> CompleteAsync(AiTurnRequest request, CancellationToken cancellationToken)
    {
        var response = await AiOrchestrator.ExecuteTurnAsync(request, cancellationToken: cancellationToken);
        return response.Content;
    }
}

public sealed class AiConfigurationPlannerResult
{
    public bool IsSuccess => Plan != null;
    public AiConfigurationPlan? Plan { get; init; }
    public AiConfigurationValidationResult? Validation { get; init; }
    public string Error { get; init; } = string.Empty;
    public int ModelRequestCount { get; init; }
}

public sealed class AiConfigurationPlanner
{
    private readonly IAiConfigurationModelClient _modelClient;
    private readonly AiConfigurationPlanValidator _validator;

    public AiConfigurationPlanner(
        IAiConfigurationModelClient? modelClient = null,
        AiConfigurationPlanValidator? validator = null)
    {
        _modelClient = modelClient ?? new OrchestratorConfigurationModelClient();
        _validator = validator ?? new AiConfigurationPlanValidator();
    }

    public async Task<AiConfigurationPlannerResult> PlanAsync(
        AiConfigurationRequest configurationRequest,
        AiProviderConfig? provider = null,
        Func<CloudSendPreview, Task<bool>>? cloudConsentCallback = null,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(configurationRequest.UserIntent))
            return new AiConfigurationPlannerResult { Error = "请先描述你希望 NewDesk 如何工作。" };

        AiDataCategory categories = AiDataCategory.UserPrompt | AiDataCategory.AppSettings;
        AiDataCategory oneTime = AiDataCategory.AppSettings;
        if (configurationRequest.IncludeWallpaper)
        {
            categories |= AiDataCategory.Wallpaper;
            oneTime |= AiDataCategory.Wallpaper;
        }
        if (configurationRequest.IncludeDynamicData)
        {
            categories |= AiDataCategory.DynamicData;
            oneTime |= AiDataCategory.DynamicData;
        }

        var turnRequest = new AiTurnRequest
        {
            UserPrompt = AiConfigurationPromptBuilder.BuildUserPrompt(configurationRequest),
            PreferredProvider = provider,
            DataSensitivity = DataSensitivity.Personal,
            DataCategories = categories,
            OneTimeAllowedCategories = oneTime,
            CloudRequestMode = CloudRequestMode.Interactive,
            CloudConsentCallback = cloudConsentCallback,
            SystemPromptOverride = AiConfigurationPromptBuilder.SystemPrompt,
            Temperature = 0.2,
            MaxTokens = 4096,
            EnableTools = false,
            TaskProfile = AiTaskProfile.Reasoning
        };

        string response;
        try
        {
            response = await _modelClient.CompleteAsync(turnRequest, cancellationToken);
        }
        catch (Exception ex)
        {
            return new AiConfigurationPlannerResult { Error = $"AI 配置规划失败：{ex.Message}", ModelRequestCount = 1 };
        }

        var parsed = AiStructuredPlanParser.Parse(response);
        int requestCount = 1;
        if (!parsed.IsSuccess)
        {
            turnRequest.UserPrompt = AiConfigurationPromptBuilder.BuildRepairPrompt(configurationRequest, response, parsed.Error);
            try
            {
                response = await _modelClient.CompleteAsync(turnRequest, cancellationToken);
                requestCount++;
                parsed = AiStructuredPlanParser.Parse(response);
            }
            catch (Exception ex)
            {
                return new AiConfigurationPlannerResult { Error = $"AI 修复配置方案失败：{ex.Message}", ModelRequestCount = requestCount + 1 };
            }
        }

        if (!parsed.IsSuccess || parsed.Plan == null)
        {
            return new AiConfigurationPlannerResult
            {
                Error = "AI 返回的配置方案无法安全解析，没有修改任何设置。",
                ModelRequestCount = requestCount
            };
        }

        var validation = _validator.Validate(parsed.Plan, configurationRequest.Snapshot, configurationRequest.Mode);
        if (!validation.IsValid)
        {
            return new AiConfigurationPlannerResult
            {
                Validation = validation,
                Error = $"AI 配置方案未通过安全验证：{string.Join("；", validation.Errors)}",
                ModelRequestCount = requestCount
            };
        }

        return new AiConfigurationPlannerResult
        {
            Plan = parsed.Plan,
            Validation = validation,
            ModelRequestCount = requestCount
        };
    }
}
