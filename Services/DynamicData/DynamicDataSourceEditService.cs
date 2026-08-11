using NewDesk.Models;

namespace NewDesk.Services.DynamicData;

public static class DynamicDataSourceEditService
{
    public static string? ResolveBrowserInitialUrl(DynamicDataSource source)
    {
        ArgumentNullException.ThrowIfNull(source);
        if (!string.IsNullOrWhiteSpace(source.SourcePageUrl)) return source.SourcePageUrl;
        if (!string.IsNullOrWhiteSpace(source.Recipe?.RequestUrl)) return source.Recipe.RequestUrl;
        return string.IsNullOrWhiteSpace(source.Url) ? null : source.Url;
    }

    public static DynamicDataSource PrepareBrowserReplacement(DynamicDataSource original, DynamicDataSource reviewedReplacement)
    {
        ArgumentNullException.ThrowIfNull(original);
        ArgumentNullException.ThrowIfNull(reviewedReplacement);
        DynamicDataSource replacement = Clone(reviewedReplacement);
        replacement.Id = original.Id;
        replacement.Headers.Clear();
        replacement.SecretHeaders.Clear();
#pragma warning disable CS0618
        replacement.SecretHeaderId = null;
#pragma warning restore CS0618
        replacement.LastError = null;
        replacement.LastErrorTime = null;
        return replacement;
    }

    public static DynamicDataSource Clone(DynamicDataSource source)
    {
        ArgumentNullException.ThrowIfNull(source);
#pragma warning disable CS0618
        return new DynamicDataSource
        {
            Id = source.Id, Name = source.Name, Type = source.Type, Recipe = source.Recipe,
            SourcePageUrl = source.SourcePageUrl, SourceDisplayName = source.SourceDisplayName,
            LastValidatedTime = source.LastValidatedTime, Health = source.Health,
            Url = source.Url, Method = source.Method,
            Headers = new(source.Headers), SecretHeaders = new(source.SecretHeaders), SecretHeaderId = source.SecretHeaderId,
            ExtractionType = source.ExtractionType, ExtractionRule = source.ExtractionRule,
            FormatPrefix = source.FormatPrefix, FormatSuffix = source.FormatSuffix,
            TransformMode = source.TransformMode, TransformScript = source.TransformScript,
            RefreshIntervalMinutes = source.RefreshIntervalMinutes, CacheTtlMinutes = source.CacheTtlMinutes,
            LastCachedValue = source.LastCachedValue, LastCachedTime = source.LastCachedTime,
            LastSuccessfulTime = source.LastSuccessfulTime, LastError = source.LastError, LastErrorTime = source.LastErrorTime
        };
#pragma warning restore CS0618
    }
}
