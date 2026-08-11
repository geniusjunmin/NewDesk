using System.Threading;
using System.Threading.Tasks;
using NewDesk.Models;
using NewDesk.Models.DynamicData;

namespace NewDesk.Services.DynamicData;

public interface IDynamicDataFetcher
{
    DynamicDataAcquisitionKind AcquisitionKind { get; }
    Task<DynamicFetchResult> FetchAsync(DynamicDataSource source, CancellationToken cancellationToken);
}
