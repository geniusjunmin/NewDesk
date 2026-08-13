using System;
using System.Collections.Generic;
using System.Linq;
using NewDesk.Models.DynamicData;

namespace NewDesk.Services.DynamicData;

public sealed class DynamicExtractionRecipeValidationResult
{
    public bool IsValid => Errors.Count == 0;
    public List<string> Errors { get; } = [];
}

public static class DynamicExtractionRecipeValidator
{
    public static DynamicExtractionRecipeValidationResult Validate(
        DynamicExtractionRecipe? recipe,
        bool allowLegacyPost = false)
    {
        var result = new DynamicExtractionRecipeValidationResult();
        if (recipe == null)
        {
            result.Errors.Add("动态数据获取方案不能为空。");
            return result;
        }

        if (recipe.Version != 1)
            result.Errors.Add($"不支持的动态数据获取方案版本：{recipe.Version}。");

        ValidateRequest(recipe, result.Errors, allowLegacyPost);

        if (recipe.ExtractionKind == DynamicDataExtractionKind.JsonPath &&
            string.IsNullOrWhiteSpace(recipe.JsonPath))
            result.Errors.Add("JSON 提取方案缺少 JsonPath。");

        if (recipe.ExtractionKind == DynamicDataExtractionKind.XmlPath &&
            string.IsNullOrWhiteSpace(recipe.XmlPath))
            result.Errors.Add("XML 提取方案缺少 XPath。");

        if (recipe.ExtractionKind is DynamicDataExtractionKind.CssText or DynamicDataExtractionKind.CssAttribute &&
            !HasSelectors(recipe))
            result.Errors.Add("网页提取方案至少需要一个 CSS 选择器。");

        if (recipe.ExtractionKind == DynamicDataExtractionKind.CssAttribute &&
            string.IsNullOrWhiteSpace(recipe.AttributeName))
            result.Errors.Add("属性提取方案缺少属性名称。");
        if (recipe.ExtractionKind == DynamicDataExtractionKind.CssAttribute &&
            IsBlockedAttribute(recipe.AttributeName))
            result.Errors.Add("该网页属性可能包含表单值或可执行内容，禁止提取。");

        if (recipe.ExtractionKind == DynamicDataExtractionKind.Regex &&
            string.IsNullOrWhiteSpace(recipe.RegexPattern))
            result.Errors.Add("正则提取方案缺少表达式。");

        if (recipe.CssSelectors?.Count > 20)
            result.Errors.Add("CSS 选择器数量不能超过 20 个。");
        if (recipe.CssSelectors?.Any(selector => selector?.Length > 2048) == true)
            result.Errors.Add("单个 CSS 选择器不能超过 2048 个字符。");

        ValidateWaitPolicy(recipe.BrowserDomWaitPolicy, result.Errors);
        ValidateFingerprint(recipe.ElementFingerprint, result.Errors);
        return result;
    }

    private static void ValidateRequest(
        DynamicExtractionRecipe recipe,
        List<string> errors,
        bool allowLegacyPost)
    {
        if (!Uri.TryCreate(recipe.RequestUrl, UriKind.Absolute, out Uri? uri) ||
            (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
        {
            errors.Add("请求地址必须是有效的 HTTP 或 HTTPS 地址。");
        }

        bool methodAllowed = string.Equals(recipe.Method, "GET", StringComparison.OrdinalIgnoreCase) ||
            (allowLegacyPost && string.Equals(recipe.Method, "POST", StringComparison.OrdinalIgnoreCase));
        if (!methodAllowed)
            errors.Add("可视化动态数据方案目前只允许 GET 请求。");
    }

    private static bool HasSelectors(DynamicExtractionRecipe recipe) =>
        recipe.CssSelectors?.Any(selector => !string.IsNullOrWhiteSpace(selector)) == true;

    private static void ValidateWaitPolicy(BrowserDomWaitPolicy? policy, List<string> errors)
    {
        if (policy == null)
        {
            errors.Add("浏览器等待策略不能为空。");
            return;
        }

        if (policy.NavigationTimeoutSeconds is < 1 or > 60)
            errors.Add("页面导航超时必须在 1 到 60 秒之间。");
        if (policy.ElementTimeoutSeconds is < 1 or > 60)
            errors.Add("元素等待超时必须在 1 到 60 秒之间。");
        if (policy.StabilizationMilliseconds is < 0 or > 5000)
            errors.Add("元素稳定等待必须在 0 到 5000 毫秒之间。");
    }

    private static bool IsBlockedAttribute(string? attributeName) =>
        string.IsNullOrWhiteSpace(attributeName) ||
        attributeName.Equals("value", StringComparison.OrdinalIgnoreCase) ||
        attributeName.Equals("srcdoc", StringComparison.OrdinalIgnoreCase) ||
        attributeName.Equals("style", StringComparison.OrdinalIgnoreCase) ||
        attributeName.StartsWith("on", StringComparison.OrdinalIgnoreCase);

    private static void ValidateFingerprint(DomElementFingerprint? fingerprint, List<string> errors)
    {
        if (fingerprint == null) return;
        if ((fingerprint.TagName?.Length ?? 0) > 64 ||
            (fingerprint.ParentTag?.Length ?? 0) > 64 ||
            (fingerprint.NearbyText?.Length ?? 0) > 512)
            errors.Add("DOM 指纹字段超过安全长度限制。");
        if ((fingerprint.StableAttributes?.Count ?? 0) > 12 ||
            fingerprint.StableAttributes?.Any(pair => pair.Key.Length > 128 || (pair.Value?.Length ?? 0) > 512) == true)
            errors.Add("DOM 指纹属性超过安全数量或长度限制。");
        if (fingerprint.StableAttributes?.Keys.Any(key =>
            key.Contains("auth", StringComparison.OrdinalIgnoreCase) ||
            key.Contains("token", StringComparison.OrdinalIgnoreCase) ||
            key.Contains("secret", StringComparison.OrdinalIgnoreCase) ||
            key.Contains("session", StringComparison.OrdinalIgnoreCase) ||
            key.Contains("csrf", StringComparison.OrdinalIgnoreCase) ||
            key.Contains("cookie", StringComparison.OrdinalIgnoreCase) ||
            key.Contains("pass", StringComparison.OrdinalIgnoreCase)) == true)
            errors.Add("DOM 指纹不能包含认证或会话属性。");
    }
}
