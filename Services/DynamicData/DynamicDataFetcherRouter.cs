using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using NewDesk.Models;
using NewDesk.Models.DynamicData;

namespace NewDesk.Services.DynamicData;

public sealed class DynamicDataFetcherRouter
{
    private readonly IReadOnlyDictionary<DynamicDataAcquisitionKind, IDynamicDataFetcher> _fetchers;

    public DynamicDataFetcherRouter(IEnumerable<IDynamicDataFetcher> fetchers)
    {
        ArgumentNullException.ThrowIfNull(fetchers);
        _fetchers = fetchers.ToDictionary(fetcher => fetcher.AcquisitionKind);
    }

    public async Task<DynamicFetchResult> FetchAsync(
        DynamicDataSource source,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(source);
        DynamicExtractionRecipe recipe = LegacyDynamicDataRecipeAdapter.Resolve(source);
        DynamicExtractionRecipeValidationResult validation = DynamicExtractionRecipeValidator.Validate(
            recipe,
            allowLegacyPost: source.Recipe == null);
        if (!validation.IsValid)
            return DynamicFetchResult.Failed(string.Join(" ", validation.Errors));

        if (!_fetchers.TryGetValue(recipe.AcquisitionKind, out IDynamicDataFetcher? fetcher))
            return DynamicFetchResult.Failed($"当前版本尚未注册 {recipe.AcquisitionKind} 获取器。");

        return await fetcher.FetchAsync(source, cancellationToken);
    }
}
