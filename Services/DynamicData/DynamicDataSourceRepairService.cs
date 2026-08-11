using System;
using NewDesk.Models;
using NewDesk.Models.DynamicData;

namespace NewDesk.Services.DynamicData;

public static class DynamicDataSourceRepairService
{
    public static void ApplyVerifiedRepair(
        DynamicDataSource source,
        WebElementSelection selection,
        DynamicDataDiscoveryCandidate candidate,
        DateTime validatedTime)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(selection);
        ArgumentNullException.ThrowIfNull(candidate);
        string preservedId = source.Id;
        source.Recipe = candidate.Recipe;
        source.Type = candidate.AcquisitionKind is DynamicDataAcquisitionKind.StaticHtml or DynamicDataAcquisitionKind.BrowserDom
            ? DynamicDataSourceType.WebPage
            : candidate.AcquisitionKind == DynamicDataAcquisitionKind.AiText
                ? DynamicDataSourceType.AiText
                : DynamicDataSourceType.Http;
        source.SourcePageUrl = selection.PageUrl;
        source.SourceDisplayName = selection.PageTitle;
        source.LastValidatedTime = validatedTime;
        source.LastError = null;
        source.LastErrorTime = null;
        source.Health = DynamicDataSourceHealth.Unknown;
        source.Id = preservedId;
    }
}
