using System.Threading;
using System.Threading.Tasks;
using NewDesk.Models;
using NewDesk.Models.DynamicData;

namespace NewDesk.Services.DynamicData;

internal sealed class HttpApiDynamicDataFetcher : IDynamicDataFetcher
{
    public DynamicDataAcquisitionKind AcquisitionKind => DynamicDataAcquisitionKind.HttpApi;

    public Task<DynamicFetchResult> FetchAsync(DynamicDataSource source, CancellationToken cancellationToken) =>
        DynamicDataService.FetchHttpRecipeAsync(source, cancellationToken);
}

internal sealed class AiTextDynamicDataFetcher : IDynamicDataFetcher
{
    public DynamicDataAcquisitionKind AcquisitionKind => DynamicDataAcquisitionKind.AiText;

    public Task<DynamicFetchResult> FetchAsync(DynamicDataSource source, CancellationToken cancellationToken) =>
        DynamicDataService.FetchAiTextRecipeAsync(source, cancellationToken);
}
