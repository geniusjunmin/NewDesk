using System;
using System.Collections.Generic;
using System.Linq;
using NewDesk.Models.DynamicData;

namespace NewDesk.Services.WebCapture;

public static class DynamicDataDiscoveryRanker
{
    public static IReadOnlyList<DynamicDataDiscoveryCandidate> Rank(
        IEnumerable<DynamicDataDiscoveryCandidate> candidates)
    {
        ArgumentNullException.ThrowIfNull(candidates);
        return candidates
            .Select(candidate =>
            {
                candidate.ConfidenceScore = Score(candidate);
                return candidate;
            })
            .OrderByDescending(candidate => candidate.ConfidenceScore)
            .ThenBy(candidate => candidate.ResourceCost)
            .ToList();
    }

    public static int Score(DynamicDataDiscoveryCandidate candidate)
    {
        int score = candidate.AcquisitionKind switch
        {
            DynamicDataAcquisitionKind.HttpApi => 40,
            DynamicDataAcquisitionKind.StaticHtml => 30,
            DynamicDataAcquisitionKind.BrowserDom => 10,
            _ => 0
        };
        if (candidate.ValidationResult.IndependentlyVerified) score += 30;
        score += candidate.ValidationResult.UniqueMatch ? 20 : -20;
        if (candidate.ValidationResult.NeedsAuthentication) score -= 40;
        if (candidate.Recipe.CssSelectors?.Any(selector =>
            selector.Contains(":nth-child", StringComparison.OrdinalIgnoreCase)) == true) score -= 20;
        if (!candidate.ValidationResult.IsValid) score -= 30;
        return Math.Clamp(score, 0, 100);
    }

    public static bool IsAmbiguous(IReadOnlyList<DynamicDataDiscoveryCandidate> ranked) =>
        ranked.Count > 1 && ranked[0].ConfidenceScore - ranked[1].ConfidenceScore < 10;
}
