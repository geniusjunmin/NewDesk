using System;
using System.Linq;

namespace NewDesk.Services.WebCapture;

public static class WebCaptureUrlSecurity
{
    private static readonly string[] SensitiveQueryFragments =
    [
        "token", "auth", "key", "secret", "signature", "session", "csrf", "bearer", "credential", "password"
    ];

    public static bool ContainsSensitiveQuery(string? url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out Uri? uri) || string.IsNullOrEmpty(uri.Query)) return false;
        foreach (string pair in uri.Query.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            string name = Uri.UnescapeDataString(pair.Split('=', 2)[0]);
            if (SensitiveQueryFragments.Any(fragment => name.Contains(fragment, StringComparison.OrdinalIgnoreCase)))
                return true;
        }
        return false;
    }

    public static string SafeDomainDescription(string? url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out Uri? uri)) return "网页数据";
        return uri.Host;
    }
}
