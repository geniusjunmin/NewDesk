using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using NewDesk.Models.DynamicData;

namespace NewDesk.Services.WebCapture;

public static partial class SelectorCandidateScorer
{
    public static IReadOnlyList<WebSelectorCandidate> Rank(IEnumerable<WebSelectorCandidate> candidates)
    {
        ArgumentNullException.ThrowIfNull(candidates);
        return candidates
            .Where(candidate => !string.IsNullOrWhiteSpace(candidate.Selector))
            .GroupBy(candidate => candidate.Selector, StringComparer.Ordinal)
            .Select(group => group.First())
            .Select(candidate => new WebSelectorCandidate
            {
                Selector = candidate.Selector,
                MatchCount = Math.Max(0, candidate.MatchCount),
                SelectedValueMatchCount = Math.Max(0, candidate.SelectedValueMatchCount),
                Strategy = string.IsNullOrWhiteSpace(candidate.Strategy)
                    ? InferStrategy(candidate.Selector)
                    : candidate.Strategy,
                ConfidenceScore = Score(candidate)
            })
            .OrderByDescending(candidate => candidate.ConfidenceScore)
            .ThenBy(candidate => candidate.Selector.Length)
            .Take(5)
            .ToList();
    }

    public static int Score(WebSelectorCandidate candidate)
    {
        if (candidate == null || string.IsNullOrWhiteSpace(candidate.Selector)) return 0;
        string selector = candidate.Selector.Trim();
        string strategy = string.IsNullOrWhiteSpace(candidate.Strategy)
            ? InferStrategy(selector)
            : candidate.Strategy;

        int score = strategy switch
        {
            "stable-id" => 92,
            "stable-attribute" => 84,
            "stable-class" => 70,
            "parent-child" => 62,
            "nth-of-type" => 38,
            "nth-child" => 22,
            _ => 48
        };

        if (candidate.MatchCount == 1) score += 8;
        else if (candidate.MatchCount > 1 && candidate.SelectedValueMatchCount == 1) score += 3;
        else if (candidate.MatchCount > 1) score -= Math.Min(30, 8 + candidate.MatchCount);

        if (ContainsUnstableToken(selector)) score -= 55;
        if (selector.Count(character => character == '>') >= 4) score -= 12;
        if (selector.Contains(":nth-child", StringComparison.OrdinalIgnoreCase)) score -= 18;
        if (NthPseudoRegex().Matches(selector).Count >= 3) score -= 18;
        return Math.Clamp(score, 0, 100);
    }

    public static bool ContainsUnstableToken(string selector)
    {
        if (string.IsNullOrWhiteSpace(selector)) return true;
        foreach (Match match in SelectorTokenRegex().Matches(selector))
        {
            string token = match.Groups[1].Value;
            if (IsLikelyRandomToken(token)) return true;
        }
        return false;
    }

    public static bool IsLikelyRandomToken(string? token)
    {
        if (string.IsNullOrWhiteSpace(token)) return false;
        string value = token.Trim();
        if (value.Length > 72) return true;
        if (Guid.TryParse(value, out _)) return true;
        if (LongHexRegex().IsMatch(value)) return true;
        if (HashClassRegex().IsMatch(value)) return true;
        if (ReactIdRegex().IsMatch(value)) return true;
        return MixedRandomRegex().IsMatch(value) && value.Length >= 14;
    }

    public static string InferStrategy(string selector)
    {
        string value = selector.Trim();
        if (value.Contains(":nth-child", StringComparison.OrdinalIgnoreCase)) return "nth-child";
        if (value.Contains(":nth-of-type", StringComparison.OrdinalIgnoreCase)) return "nth-of-type";
        if (value.Contains('>')) return "parent-child";
        if (StableAttributeRegex().IsMatch(value)) return "stable-attribute";
        if (StableIdRegex().IsMatch(value)) return "stable-id";
        if (value.Contains('.')) return "stable-class";
        return "element";
    }

    [GeneratedRegex(@"(?:#|\.)([A-Za-z0-9_:-]+)")]
    private static partial Regex SelectorTokenRegex();

    [GeneratedRegex(@"^[0-9a-f]{10,}$", RegexOptions.IgnoreCase)]
    private static partial Regex LongHexRegex();

    [GeneratedRegex(@"^(?:css|jsx)-[a-z0-9_-]*\d[a-z0-9_-]*$|^_[a-z0-9]{6,}$", RegexOptions.IgnoreCase)]
    private static partial Regex HashClassRegex();

    [GeneratedRegex(@"^:r[0-9a-z]+:$|^react(?:-|_)?select.*\d", RegexOptions.IgnoreCase)]
    private static partial Regex ReactIdRegex();

    [GeneratedRegex(@"^(?=.*[a-z])(?=.*\d)[a-z0-9_-]+$", RegexOptions.IgnoreCase)]
    private static partial Regex MixedRandomRegex();

    [GeneratedRegex(@"^#[A-Za-z_][A-Za-z0-9_-]*$")]
    private static partial Regex StableIdRegex();

    [GeneratedRegex(@"\[(?:data-testid|data-test|data-id|data-qa|itemprop|name|aria-label)=", RegexOptions.IgnoreCase)]
    private static partial Regex StableAttributeRegex();

    [GeneratedRegex(@":nth-(?:child|of-type)\(", RegexOptions.IgnoreCase)]
    private static partial Regex NthPseudoRegex();
}
