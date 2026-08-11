using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using NewDesk.Models.DynamicData;

namespace NewDesk.Services.WebCapture;

public sealed class WebDataDiscoveryService
{
    private readonly PublicApiVerificationService _publicApiVerifier;
    private readonly StaticHtmlExtractionService _staticHtmlExtractor;

    public WebDataDiscoveryService(
        PublicApiVerificationService? publicApiVerifier = null,
        StaticHtmlExtractionService? staticHtmlExtractor = null)
    {
        _publicApiVerifier = publicApiVerifier ?? new PublicApiVerificationService();
        _staticHtmlExtractor = staticHtmlExtractor ?? new StaticHtmlExtractionService();
    }

    public async Task<DynamicDataDiscoveryResult> DiscoverAsync(
        WebElementSelection selection,
        IReadOnlyList<WebNetworkResponseCandidate>? capturedResponses,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(selection);
        var candidates = new List<DynamicDataDiscoveryCandidate>();
        bool publicApiSucceeded = false;

        NetworkMatch? networkMatch = FindBestNetworkMatch(selection, capturedResponses ?? []);
        if (networkMatch != null)
        {
            DynamicExtractionRecipe recipe = new()
            {
                AcquisitionKind = DynamicDataAcquisitionKind.HttpApi,
                ExtractionKind = DynamicDataExtractionKind.JsonPath,
                RequestUrl = networkMatch.Response.RequestUrl,
                Method = "GET",
                JsonPath = networkMatch.Match.JsonPath,
                ExpectedValueFingerprint = ValueFingerprintService.Create(selection.SelectedText)
            };
            PublicApiVerificationResult verification = networkMatch.IsAmbiguous
                ? new PublicApiVerificationResult { Error = "发现多个可能的 JSON 数据来源，未自动选择。" }
                : await _publicApiVerifier.VerifyAsync(
                    recipe,
                    selection.SelectedText,
                    cancellationToken);
            var candidate = new DynamicDataDiscoveryCandidate
            {
                Id = "network_1",
                AcquisitionKind = DynamicDataAcquisitionKind.HttpApi,
                ExtractionKind = DynamicDataExtractionKind.JsonPath,
                DisplayValue = verification.Success ? verification.Value : selection.SelectedText,
                SourceDescription = WebCaptureUrlSecurity.SafeDomainDescription(recipe.RequestUrl),
                StabilityRating = verification.Success
                    ? DynamicDataStabilityRating.VeryHigh
                    : DynamicDataStabilityRating.Low,
                ResourceCost = DynamicDataResourceCost.Low,
                Recipe = recipe,
                ValidationResult = new DynamicDataCandidateValidation
                {
                    IsValid = verification.Success && !networkMatch.IsAmbiguous,
                    IndependentlyVerified = verification.Success,
                    UniqueMatch = !networkMatch.IsAmbiguous,
                    NeedsAuthentication = verification.NeedsAuthentication,
                    Message = verification.Success ? "已通过无浏览器凭据的独立请求验证。" : verification.Error
                },
                Warning = networkMatch.IsAmbiguous
                    ? "发现多个可能来源，需要用户确认或 AI 辅助判断。"
                    : verification.ValueChanged
                    ? "数据在验证期间发生变化，JSONPath 仍有效。"
                    : verification.Error
            };
            candidates.Add(candidate);
            publicApiSucceeded = verification.Success && !networkMatch.IsAmbiguous;
        }

        if (!publicApiSucceeded)
        {
            IReadOnlyList<string> selectors = GetSelectors(selection);
            if (selectors.Count > 0 && WebNavigationPolicy.IsAllowed(selection.PageUrl))
            {
                var staticRecipe = new DynamicExtractionRecipe
                {
                    AcquisitionKind = DynamicDataAcquisitionKind.StaticHtml,
                    ExtractionKind = DynamicDataExtractionKind.CssText,
                    RequestUrl = selection.PageUrl,
                    Method = "GET",
                    CssSelectors = selectors.Take(5).ToList(),
                    ExpectedValueFingerprint = ValueFingerprintService.Create(selection.SelectedText),
                    ElementFingerprint = CreateElementFingerprint(selection)
                };
                StaticHtmlExtractionResult staticResult = await _staticHtmlExtractor.ExtractExpectedAsync(
                    staticRecipe,
                    selection.SelectedText,
                    cancellationToken);
                if (staticResult.Success)
                {
                    staticRecipe.LastWorkingSelectorIndex = staticResult.LastWorkingSelectorIndex;
                    candidates.Add(new DynamicDataDiscoveryCandidate
                    {
                        Id = "static_1",
                        AcquisitionKind = DynamicDataAcquisitionKind.StaticHtml,
                        ExtractionKind = DynamicDataExtractionKind.CssText,
                        DisplayValue = staticResult.Value,
                        SourceDescription = WebCaptureUrlSecurity.SafeDomainDescription(selection.PageUrl),
                        StabilityRating = DynamicDataStabilityRating.High,
                        ResourceCost = DynamicDataResourceCost.Low,
                        Recipe = staticRecipe,
                        ValidationResult = new DynamicDataCandidateValidation
                        {
                            IsValid = true,
                            IndependentlyVerified = true,
                            UniqueMatch = true,
                            Message = "已通过不带浏览器 Cookie 的静态网页请求验证。"
                        }
                    });
                }
            }
        }

        AddBrowserDomFallback(selection, candidates);
        List<DynamicDataDiscoveryCandidate> ranked = DynamicDataDiscoveryRanker.Rank(candidates).ToList();
        DynamicDataDiscoveryCandidate? recommended = ranked.FirstOrDefault(candidate => candidate.ValidationResult.IsValid);
        bool ambiguous = DynamicDataDiscoveryRanker.IsAmbiguous(
            ranked.Where(candidate => candidate.ValidationResult.IsValid).ToList());
        return new DynamicDataDiscoveryResult
        {
            Candidates = ranked,
            RecommendedCandidate = recommended,
            IsAmbiguous = ambiguous,
            Message = recommended == null
                ? "没有找到可安全保存的获取方式。"
                : recommended.AcquisitionKind switch
                {
                    DynamicDataAcquisitionKind.HttpApi => "已找到稳定的后台 JSON 数据。",
                    DynamicDataAcquisitionKind.StaticHtml => "已找到可直接读取的网页文本。",
                    _ => "此数据需要浏览器模式读取。"
                }
        };
    }

    private static NetworkMatch? FindBestNetworkMatch(
        WebElementSelection selection,
        IReadOnlyList<WebNetworkResponseCandidate> responses)
    {
        var matches = new List<NetworkMatch>();
        foreach (WebNetworkResponseCandidate response in responses)
        {
            if (response.StatusCode is < 200 or > 299 ||
                !string.Equals(response.Method, "GET", StringComparison.OrdinalIgnoreCase) ||
                WebCaptureUrlSecurity.ContainsSensitiveQuery(response.RequestUrl)) continue;

            JsonValueMatchResult result = JsonValueMatcher.FindMatches(
                response.ResponseBody,
                selection.SelectedText,
                selection.NearbyText);
            if (!result.IsSuccess || result.BestMatch == null) continue;
            int urlScore = StableUrlScore(response.RequestUrl);
            matches.Add(new NetworkMatch(response, result.BestMatch, result.IsAmbiguous, result.BestMatch.Score + urlScore));
        }

        List<NetworkMatch> ranked = matches.OrderByDescending(match => match.Score).ToList();
        if (ranked.Count == 0) return null;
        NetworkMatch best = ranked[0];
        bool tiedAcrossResponses = ranked.Count > 1 && best.Score - ranked[1].Score < 8;
        return best with { IsAmbiguous = best.IsAmbiguous || tiedAcrossResponses };
    }

    private static int StableUrlScore(string url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out Uri? uri)) return 0;
        int score = uri.Scheme == Uri.UriSchemeHttps ? 5 : 0;
        if (string.IsNullOrEmpty(uri.Query)) score += 5;
        if (uri.AbsolutePath.Contains("api", StringComparison.OrdinalIgnoreCase)) score += 4;
        return score;
    }

    private static IReadOnlyList<string> GetSelectors(WebElementSelection selection)
    {
        if (selection.SelectorCandidateDetails.Count > 0)
            return SelectorCandidateScorer.Rank(selection.SelectorCandidateDetails)
                .Select(candidate => candidate.Selector)
                .ToList();
        return selection.SelectorCandidates
            .Where(selector => !string.IsNullOrWhiteSpace(selector))
            .Distinct(StringComparer.Ordinal)
            .Take(5)
            .ToList();
    }

    private static void AddBrowserDomFallback(
        WebElementSelection selection,
        List<DynamicDataDiscoveryCandidate> candidates)
    {
        IReadOnlyList<string> selectors = GetSelectors(selection);
        if (selectors.Count == 0 || !WebNavigationPolicy.IsAllowed(selection.PageUrl)) return;
        var recipe = new DynamicExtractionRecipe
        {
            AcquisitionKind = DynamicDataAcquisitionKind.BrowserDom,
            ExtractionKind = DynamicDataExtractionKind.CssText,
            RequestUrl = selection.PageUrl,
            Method = "GET",
            CssSelectors = selectors.Take(5).ToList(),
            ExpectedValueFingerprint = ValueFingerprintService.Create(selection.SelectedText),
            ElementFingerprint = CreateElementFingerprint(selection)
        };
        bool unique = selection.SelectorCandidateDetails.Any(candidate =>
            candidate.MatchCount == 1 || candidate.SelectedValueMatchCount == 1);
        candidates.Add(new DynamicDataDiscoveryCandidate
        {
            Id = "browser_1",
            AcquisitionKind = DynamicDataAcquisitionKind.BrowserDom,
            ExtractionKind = DynamicDataExtractionKind.CssText,
            DisplayValue = selection.SelectedText,
            SourceDescription = WebCaptureUrlSecurity.SafeDomainDescription(selection.PageUrl),
            StabilityRating = DynamicDataStabilityRating.Medium,
            ResourceCost = DynamicDataResourceCost.High,
            Recipe = recipe,
            ValidationResult = new DynamicDataCandidateValidation
            {
                IsValid = true,
                UniqueMatch = unique,
                Message = "已在当前浏览器页面中确认元素。"
            },
            Warning = "此网站需要后台加载页面，刷新开销较高。"
        });
    }

    private static DomElementFingerprint CreateElementFingerprint(WebElementSelection selection)
    {
        var attributes = selection.AttributeCandidates
            .Where(pair => !IsSensitiveAttributeName(pair.Key) && pair.Value.Length <= 512)
            .Take(12)
            .ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.OrdinalIgnoreCase);
        return new DomElementFingerprint
        {
            TagName = selection.TagName[..Math.Min(selection.TagName.Length, 64)],
            StableAttributes = attributes,
            NearbyText = selection.NearbyText[..Math.Min(selection.NearbyText.Length, 512)],
            ParentTag = (selection.ParentTag ?? string.Empty)[..Math.Min(selection.ParentTag?.Length ?? 0, 64)]
        };
    }

    private static bool IsSensitiveAttributeName(string name) =>
        name.Contains("auth", StringComparison.OrdinalIgnoreCase) ||
        name.Contains("token", StringComparison.OrdinalIgnoreCase) ||
        name.Contains("secret", StringComparison.OrdinalIgnoreCase) ||
        name.Contains("session", StringComparison.OrdinalIgnoreCase) ||
        name.Contains("csrf", StringComparison.OrdinalIgnoreCase) ||
        name.Contains("cookie", StringComparison.OrdinalIgnoreCase) ||
        name.Contains("pass", StringComparison.OrdinalIgnoreCase) ||
        name.Contains("bearer", StringComparison.OrdinalIgnoreCase);

    private sealed record NetworkMatch(
        WebNetworkResponseCandidate Response,
        JsonValueMatch Match,
        bool IsAmbiguous,
        int Score);
}
