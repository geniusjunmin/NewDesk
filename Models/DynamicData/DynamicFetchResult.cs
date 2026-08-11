namespace NewDesk.Models.DynamicData;

public sealed class DynamicFetchResult
{
    public bool Success { get; init; }
    public string Value { get; init; } = string.Empty;
    public string RawContent { get; init; } = string.Empty;
    public string Error { get; init; } = string.Empty;
    public DynamicDataSourceHealth Health { get; init; } = DynamicDataSourceHealth.Unknown;
    public bool IsFromCache { get; init; }
    public int? LastWorkingSelectorIndex { get; init; }

    public static DynamicFetchResult Succeeded(
        string value,
        string rawContent = "",
        DynamicDataSourceHealth health = DynamicDataSourceHealth.Healthy,
        int? lastWorkingSelectorIndex = null) => new()
        {
            Success = true,
            Value = value,
            RawContent = rawContent,
            Health = health,
            LastWorkingSelectorIndex = lastWorkingSelectorIndex
        };

    public static DynamicFetchResult Failed(
        string error,
        DynamicDataSourceHealth health = DynamicDataSourceHealth.Broken,
        string rawContent = "") => new()
        {
            Error = error,
            Health = health,
            RawContent = rawContent
        };

    public static DynamicFetchResult Cached(string value, string error) => new()
    {
        Success = true,
        Value = value,
        Error = error,
        Health = DynamicDataSourceHealth.Degraded,
        IsFromCache = true
    };
}
