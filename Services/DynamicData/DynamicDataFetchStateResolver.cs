using System;
using NewDesk.Models;
using NewDesk.Models.DynamicData;

namespace NewDesk.Services.DynamicData;

public static class DynamicDataFetchStateResolver
{
    public static DynamicFetchResult Apply(
        DynamicDataSource source,
        DynamicFetchResult result,
        DateTime now)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(result);

        if (result.Success)
        {
            source.LastCachedValue = result.Value;
            source.LastCachedTime = now;
            if (!result.IsFromCache) source.LastSuccessfulTime = now;
            source.LastError = string.IsNullOrWhiteSpace(result.Error) ? null : result.Error;
            source.LastErrorTime = string.IsNullOrWhiteSpace(result.Error) ? null : now;
            source.Health = result.Health == DynamicDataSourceHealth.Unknown
                ? DynamicDataSourceHealth.Healthy
                : result.Health;
            source.LastValidatedTime = now;
            if (source.Recipe != null && result.LastWorkingSelectorIndex.HasValue)
                source.Recipe.LastWorkingSelectorIndex = result.LastWorkingSelectorIndex;
            return result;
        }

        source.LastError = result.Error;
        source.LastErrorTime = now;
        source.Health = result.Health == DynamicDataSourceHealth.Unknown
            ? DynamicDataSourceHealth.Broken
            : result.Health;
        if (string.IsNullOrEmpty(source.LastCachedValue)) return result;

        source.Health = DynamicDataSourceHealth.Degraded;
        return DynamicFetchResult.Cached(source.LastCachedValue, result.Error);
    }
}
