using NewDesk.Models;
using NewDesk.Models.Ai;
using NewDesk.Models.Ai.Configuration;
using NewDesk.Services.Security;

namespace NewDesk.Services.Ai.Configuration;

public static class DynamicDataDraftMaterializer
{
    public static DynamicDataMaterializationResult Materialize(
        IEnumerable<DynamicDataDraft> drafts,
        IEnumerable<AiProviderConfig> providers)
    {
        var providerMap = providers.ToDictionary(provider => provider.ProviderId, StringComparer.Ordinal);
        var result = new List<DynamicDataSource>();
        var referenceMap = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var draft in drafts)
        {
            if (string.IsNullOrWhiteSpace(draft.DraftRef))
                throw new InvalidOperationException("DynamicData DraftRef 不能为空。");
            if (referenceMap.ContainsKey(draft.DraftRef))
                throw new InvalidOperationException($"DynamicData DraftRef 重复：{draft.DraftRef}");

            if (draft.Kind == DynamicDataDraftKind.Existing)
            {
                if (string.IsNullOrWhiteSpace(draft.ExistingDataSourceId))
                    throw new InvalidOperationException($"Existing DynamicData 缺少真实数据源 ID：{draft.DraftRef}");
                referenceMap[draft.DraftRef] = draft.ExistingDataSourceId;
                continue;
            }

            string id = Guid.NewGuid().ToString("N");
            if (draft.Kind == DynamicDataDraftKind.WeatherPreset)
            {
                result.Add(BuiltInDynamicDataPresetFactory.CreateWeather(draft.City ?? "London", id));
                referenceMap[draft.DraftRef] = id;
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
            referenceMap[draft.DraftRef] = id;
        }
        return new DynamicDataMaterializationResult
        {
            Sources = result,
            ReferenceMap = referenceMap
        };
    }
}

public sealed class DynamicDataMaterializationResult
{
    public IReadOnlyList<DynamicDataSource> Sources { get; init; } = [];
    public IReadOnlyDictionary<string, string> ReferenceMap { get; init; } =
        new Dictionary<string, string>(StringComparer.Ordinal);
}
