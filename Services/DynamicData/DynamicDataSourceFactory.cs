using NewDesk.Models;
using NewDesk.Models.DynamicData;

namespace NewDesk.Services.DynamicData;

public static class DynamicDataSourceFactory
{
    public static DynamicDataSource FromSelection(
        WebElementSelection selection,
        DynamicDataDiscoveryCandidate candidate,
        string? name = null)
    {
        ArgumentNullException.ThrowIfNull(selection);
        ArgumentNullException.ThrowIfNull(candidate);
        if (!candidate.ValidationResult.IsValid)
            throw new ArgumentException("候选获取方式尚未通过本地验证。", nameof(candidate));

        return new DynamicDataSource
        {
            Name = string.IsNullOrWhiteSpace(name) ? SuggestName(selection) : name.Trim(),
            Type = DynamicDataSourceType.WebPage,
            Recipe = candidate.Recipe,
            SourcePageUrl = selection.PageUrl,
            SourceDisplayName = selection.PageTitle,
            LastValidatedTime = DateTime.Now,
            Health = DynamicDataSourceHealth.Healthy,
            LastCachedValue = candidate.DisplayValue,
            LastCachedTime = DateTime.Now,
            LastSuccessfulTime = DateTime.Now,
            RefreshIntervalMinutes = 15,
            CacheTtlMinutes = 15
        };
    }

    public static string SuggestName(WebElementSelection selection)
    {
        foreach (string? candidate in new[]
        {
            GetAttribute(selection, "aria-label"),
            GetAttribute(selection, "title"),
            selection.NearbyText,
            selection.PageTitle
        })
        {
            string normalized = Normalize(candidate);
            if (!string.IsNullOrWhiteSpace(normalized)) return normalized;
        }
        return "网页动态信息";
    }

    private static string? GetAttribute(WebElementSelection selection, string key) =>
        selection.AttributeCandidates.TryGetValue(key, out string? value) ? value : null;

    private static string Normalize(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return string.Empty;
        string normalized = string.Join(' ', value.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        return normalized.Length <= 40 ? normalized : normalized[..40].TrimEnd() + "…";
    }
}
