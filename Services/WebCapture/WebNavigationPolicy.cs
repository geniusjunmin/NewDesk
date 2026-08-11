using System;

namespace NewDesk.Services.WebCapture;

public static class WebNavigationPolicy
{
    public const string RejectionMessage = "NewDesk 只允许在数据选择器中浏览 HTTP/HTTPS 页面。";

    public static bool TryNormalizeHttpUrl(string? input, out Uri? uri)
    {
        uri = null;
        if (string.IsNullOrWhiteSpace(input)) return false;

        string candidate = input.Trim();
        if (!candidate.Contains("://", StringComparison.Ordinal) &&
            !candidate.Contains(':', StringComparison.Ordinal))
            candidate = "https://" + candidate;

        if (!Uri.TryCreate(candidate, UriKind.Absolute, out Uri? parsed)) return false;
        if (parsed.Scheme != Uri.UriSchemeHttp && parsed.Scheme != Uri.UriSchemeHttps) return false;
        uri = parsed;
        return true;
    }

    public static bool IsAllowed(string? url) => TryNormalizeHttpUrl(url, out _);

    public static string? GetOrigin(string? url)
    {
        if (!TryNormalizeHttpUrl(url, out Uri? uri) || uri == null) return null;
        return uri.GetLeftPart(UriPartial.Authority);
    }
}
