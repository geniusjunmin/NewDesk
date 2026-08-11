using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.Json;
using NewDesk.Models.DynamicData;

namespace NewDesk.Services.WebCapture;

public sealed class WebSelectionParseResult
{
    public bool IsSuccess { get; init; }
    public WebElementSelection? Selection { get; init; }
    public string Error { get; init; } = string.Empty;
}

public static class WebSelectionMessageParser
{
    public const int MaxMessageBytes = 64 * 1024;
    private static readonly string[] ForbiddenPropertyFragments =
    [
        "cookie", "localstorage", "sessionstorage", "authorization", "outerhtml", "password", "csrf", "bearer"
    ];

    public static WebSelectionParseResult Parse(
        string? json,
        string? messageSource,
        string? currentTopLevelUrl)
    {
        if (string.IsNullOrWhiteSpace(json)) return Fail("网页未返回可用的选取信息。");
        if (Encoding.UTF8.GetByteCount(json) > MaxMessageBytes) return Fail("网页返回的选取信息超过 64 KB 安全限制。");

        string? expectedOrigin = WebNavigationPolicy.GetOrigin(currentTopLevelUrl);
        string? sourceOrigin = WebNavigationPolicy.GetOrigin(messageSource);
        if (expectedOrigin == null || !string.Equals(expectedOrigin, sourceOrigin, StringComparison.OrdinalIgnoreCase))
            return Fail("已拒绝来自非当前页面来源的选取消息。");

        try
        {
            using JsonDocument document = JsonDocument.Parse(json, new JsonDocumentOptions
            {
                MaxDepth = 16,
                CommentHandling = JsonCommentHandling.Disallow,
                AllowTrailingCommas = false
            });
            JsonElement root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object) return Fail("网页选取消息格式不正确。");
            if (ContainsForbiddenProperty(root)) return Fail("网页选取消息包含禁止传输的敏感字段。");
            if (!TryString(root, "type", 40, out string type) || type != "elementSelected")
                return Fail("未知的网页选取消息类型。");
            if (!TryString(root, "pageUrl", 4096, out string pageUrl) || !WebNavigationPolicy.IsAllowed(pageUrl))
                return Fail("网页选取消息缺少有效页面地址。");
            if (!string.Equals(expectedOrigin, WebNavigationPolicy.GetOrigin(pageUrl), StringComparison.OrdinalIgnoreCase))
                return Fail("网页选取结果与当前页面来源不一致。");

            TryString(root, "pageTitle", 512, out string pageTitle);
            if (!TryString(root, "text", 4096, out string text))
                TryString(root, "innerText", 4096, out text);
            if (!TryString(root, "tagName", 64, out string tagName))
                return Fail("网页选取消息缺少元素类型。");

            Dictionary<string, string> attributes = ReadAttributes(root);
            if (IsPasswordField(tagName, attributes))
                return Fail("安全原因，密码字段不能作为动态数据源。");

            var selection = new WebElementSelection
            {
                PageUrl = pageUrl,
                PageTitle = pageTitle,
                SelectedText = text,
                TagName = tagName.ToLowerInvariant(),
                AttributeCandidates = attributes,
                SelectorCandidates = ReadStringArray(root, "selectorCandidates", 5, 2048),
                SelectorCandidateDetails = ReadSelectorDetails(root),
                NearbyText = ReadOptionalString(root, "nearbyText", 4096),
                ParentTag = ReadOptionalString(root, "parentTag", 64),
                XPathFallback = ReadOptionalString(root, "xpathFallback", 2048),
                BoundingRect = ReadRect(root)
            };

            return new WebSelectionParseResult { IsSuccess = true, Selection = selection };
        }
        catch (JsonException)
        {
            return Fail("网页选取消息不是有效 JSON。");
        }
    }

    private static bool ContainsForbiddenProperty(JsonElement element)
    {
        if (element.ValueKind == JsonValueKind.Object)
        {
            foreach (JsonProperty property in element.EnumerateObject())
            {
                string normalized = property.Name.Replace("-", "", StringComparison.Ordinal).Replace("_", "", StringComparison.Ordinal);
                if (ForbiddenPropertyFragments.Any(fragment => normalized.Contains(fragment, StringComparison.OrdinalIgnoreCase)))
                    return true;
                if (ContainsForbiddenProperty(property.Value)) return true;
            }
        }
        else if (element.ValueKind == JsonValueKind.Array)
        {
            foreach (JsonElement item in element.EnumerateArray())
                if (ContainsForbiddenProperty(item)) return true;
        }
        return false;
    }

    private static Dictionary<string, string> ReadAttributes(JsonElement root)
    {
        var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (!root.TryGetProperty("attributes", out JsonElement attributes) || attributes.ValueKind != JsonValueKind.Object)
            return result;

        foreach (JsonProperty property in attributes.EnumerateObject().Take(32))
        {
            if (property.Value.ValueKind != JsonValueKind.String || property.Name.Length > 128) continue;
            string value = property.Value.GetString() ?? string.Empty;
            if (value.Length > 512) continue;
            result[property.Name] = value;
        }
        return result;
    }

    private static bool IsPasswordField(string tagName, IReadOnlyDictionary<string, string> attributes)
    {
        if (!string.Equals(tagName, "input", StringComparison.OrdinalIgnoreCase)) return false;
        return attributes.TryGetValue("type", out string? type) && string.Equals(type, "password", StringComparison.OrdinalIgnoreCase) ||
            attributes.TryGetValue("autocomplete", out string? autocomplete) &&
            (autocomplete.Contains("current-password", StringComparison.OrdinalIgnoreCase) ||
             autocomplete.Contains("new-password", StringComparison.OrdinalIgnoreCase));
    }

    private static List<string> ReadStringArray(JsonElement root, string name, int maxCount, int maxLength)
    {
        var result = new List<string>();
        if (!root.TryGetProperty(name, out JsonElement array) || array.ValueKind != JsonValueKind.Array) return result;
        foreach (JsonElement item in array.EnumerateArray())
        {
            if (result.Count >= maxCount) break;
            if (item.ValueKind != JsonValueKind.String) continue;
            string value = item.GetString() ?? string.Empty;
            if (!string.IsNullOrWhiteSpace(value) && value.Length <= maxLength) result.Add(value);
        }
        return result;
    }

    private static List<WebSelectorCandidate> ReadSelectorDetails(JsonElement root)
    {
        var candidates = new List<WebSelectorCandidate>();
        if (!root.TryGetProperty("selectorDetails", out JsonElement array) || array.ValueKind != JsonValueKind.Array)
            return candidates;

        foreach (JsonElement item in array.EnumerateArray())
        {
            if (candidates.Count >= 5 || item.ValueKind != JsonValueKind.Object) break;
            if (!TryString(item, "selector", 2048, out string selector) || string.IsNullOrWhiteSpace(selector)) continue;
            TryString(item, "strategy", 64, out string strategy);
            candidates.Add(new WebSelectorCandidate
            {
                Selector = selector,
                MatchCount = ReadBoundedInteger(item, "matchCount", 100_000),
                SelectedValueMatchCount = ReadBoundedInteger(item, "selectedValueMatchCount", 100_000),
                Strategy = strategy
            });
        }
        return SelectorCandidateScorer.Rank(candidates).ToList();
    }

    private static int ReadBoundedInteger(JsonElement element, string name, int maximum)
    {
        if (!element.TryGetProperty(name, out JsonElement value) || !value.TryGetInt32(out int number)) return 0;
        return Math.Clamp(number, 0, maximum);
    }

    private static WebElementBoundingRect ReadRect(JsonElement root)
    {
        if (!root.TryGetProperty("rect", out JsonElement rect) || rect.ValueKind != JsonValueKind.Object)
            return new WebElementBoundingRect();
        return new WebElementBoundingRect
        {
            X = ReadFiniteNumber(rect, "x"),
            Y = ReadFiniteNumber(rect, "y"),
            Width = Math.Max(0, ReadFiniteNumber(rect, "width")),
            Height = Math.Max(0, ReadFiniteNumber(rect, "height"))
        };
    }

    private static double ReadFiniteNumber(JsonElement element, string name)
    {
        if (!element.TryGetProperty(name, out JsonElement value) || !value.TryGetDouble(out double number)) return 0;
        return double.IsFinite(number) ? number : 0;
    }

    private static string ReadOptionalString(JsonElement root, string name, int maxLength) =>
        TryString(root, name, maxLength, out string value) ? value : string.Empty;

    private static bool TryString(JsonElement root, string name, int maxLength, out string value)
    {
        value = string.Empty;
        if (!root.TryGetProperty(name, out JsonElement element) || element.ValueKind != JsonValueKind.String) return false;
        value = element.GetString() ?? string.Empty;
        return value.Length <= maxLength;
    }

    private static WebSelectionParseResult Fail(string error) => new() { Error = error };
}
