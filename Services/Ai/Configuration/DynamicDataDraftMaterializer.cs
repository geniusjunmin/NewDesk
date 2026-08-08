using NewDesk.Models;
using NewDesk.Models.Ai;
using NewDesk.Models.Ai.Configuration;
using NewDesk.Services.Security;

namespace NewDesk.Services.Ai.Configuration;

public static class DynamicDataDraftMaterializer
{
    public static IReadOnlyList<DynamicDataSource> Materialize(
        IEnumerable<DynamicDataDraft> drafts,
        IEnumerable<AiProviderConfig> providers)
    {
        var providerMap = providers.ToDictionary(provider => provider.ProviderId, StringComparer.Ordinal);
        var result = new List<DynamicDataSource>();
        foreach (var draft in drafts)
        {
            if (draft.Kind == DynamicDataDraftKind.Existing) continue;
            string id = string.IsNullOrWhiteSpace(draft.DraftId) ? Guid.NewGuid().ToString("N") : draft.DraftId;
            if (draft.Kind == DynamicDataDraftKind.WeatherPreset)
            {
                result.Add(BuiltInDynamicDataPresetFactory.CreateWeather(draft.City ?? "London", id));
                continue;
            }

            if (!providerMap.TryGetValue(draft.ProviderId ?? string.Empty, out var provider))
                throw new InvalidOperationException($"AI Text Provider 不存在：{draft.ProviderId}");
            bool isLocal = NetworkEndpointClassifier.IsLocalEndpoint(provider.BaseUrl);
            result.Add(new DynamicDataSource
            {
                Id = id,
                Name = string.IsNullOrWhiteSpace(draft.Name) ? "AI 文本" : draft.Name,
                Type = DynamicDataSourceType.AiText,
                AiProviderId = provider.ProviderId,
                AiModelId = string.IsNullOrWhiteSpace(draft.ModelId) ? provider.SelectedModel : draft.ModelId,
                AiPrompt = draft.AiPrompt,
                RefreshIntervalMinutes = Math.Max(isLocal ? 1 : 15, draft.RefreshIntervalMinutes),
                CacheTtlMinutes = Math.Max(1, draft.CacheTtlMinutes),
                AllowBackgroundCloudRequests = false
            });
        }
        return result;
    }
}
