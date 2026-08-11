using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace NewDesk.Services.WebCapture;

public sealed class JsonValueMatch
{
    public string JsonPath { get; init; } = string.Empty;
    public string Value { get; init; } = string.Empty;
    public string Key { get; init; } = string.Empty;
    public int Score { get; init; }
    public bool IsExactTextMatch { get; init; }
    public bool IsNumericMatch { get; init; }
}

public sealed class JsonValueMatchResult
{
    public bool IsSuccess => Matches.Count > 0;
    public bool IsAmbiguous { get; init; }
    public IReadOnlyList<JsonValueMatch> Matches { get; init; } = [];
    public JsonValueMatch? BestMatch => Matches.FirstOrDefault();
    public string Error { get; init; } = string.Empty;
}

public static partial class JsonValueMatcher
{
    private const int MaxLeaves = 10_000;
    private static readonly HashSet<string> SemanticKeys = new(StringComparer.OrdinalIgnoreCase)
    {
        "price", "temperature", "temp", "rate", "score", "value", "amount", "total", "bid", "ask", "stock", "balance"
    };

    public static JsonValueMatchResult FindMatches(
        string json,
        string selectedText,
        string? nearbyText = null)
    {
        try
        {
            using JsonDocument document = JsonDocument.Parse(json, new JsonDocumentOptions { MaxDepth = 64 });
            var leaves = new List<(string Path, string Key, string Value)>();
            EnumerateLeaves(document.RootElement, "$", string.Empty, leaves);
            NormalizedSelectedValue normalizedSelected = SelectedValueNormalizer.Normalize(selectedText);
            HashSet<string> nearbyTokens = Tokenize(nearbyText);

            var matches = new List<JsonValueMatch>();
            foreach ((string path, string key, string value) in leaves)
            {
                NormalizedSelectedValue normalizedLeaf = SelectedValueNormalizer.Normalize(value);
                bool exact = string.Equals(normalizedSelected.Original, normalizedLeaf.Original, StringComparison.OrdinalIgnoreCase);
                bool textual = normalizedSelected.TextCandidates.Any(candidate =>
                    normalizedLeaf.TextCandidates.Contains(candidate, StringComparer.OrdinalIgnoreCase));
                bool numeric = normalizedSelected.NumericValue.HasValue && normalizedLeaf.NumericValue.HasValue &&
                    normalizedSelected.NumericValue.Value == normalizedLeaf.NumericValue.Value;
                if (!exact && !textual && !numeric) continue;

                int score = exact ? 70 : textual ? 58 : 52;
                if (numeric) score += 8;
                string normalizedKey = NormalizeKey(key);
                if (SemanticKeys.Contains(normalizedKey)) score += 12;
                if (nearbyTokens.Any(token => normalizedKey.Contains(token, StringComparison.OrdinalIgnoreCase) ||
                    token.Contains(normalizedKey, StringComparison.OrdinalIgnoreCase))) score += 10;

                matches.Add(new JsonValueMatch
                {
                    JsonPath = path,
                    Key = key,
                    Value = value,
                    Score = Math.Min(100, score),
                    IsExactTextMatch = exact,
                    IsNumericMatch = numeric
                });
            }

            List<JsonValueMatch> ranked = matches
                .OrderByDescending(match => match.Score)
                .ThenBy(match => match.JsonPath.Length)
                .ToList();
            bool ambiguous = ranked.Count > 1 && ranked[0].Score - ranked[1].Score < 8;
            return new JsonValueMatchResult { Matches = ranked, IsAmbiguous = ambiguous };
        }
        catch (JsonException ex)
        {
            return new JsonValueMatchResult { Error = ex.Message };
        }
    }

    private static void EnumerateLeaves(
        JsonElement element,
        string path,
        string key,
        List<(string Path, string Key, string Value)> leaves)
    {
        if (leaves.Count >= MaxLeaves) return;
        switch (element.ValueKind)
        {
            case JsonValueKind.Object:
                foreach (JsonProperty property in element.EnumerateObject())
                {
                    EnumerateLeaves(
                        property.Value,
                        AppendProperty(path, property.Name),
                        property.Name,
                        leaves);
                    if (leaves.Count >= MaxLeaves) break;
                }
                break;
            case JsonValueKind.Array:
                int index = 0;
                foreach (JsonElement item in element.EnumerateArray())
                {
                    EnumerateLeaves(item, $"{path}[{index++}]", key, leaves);
                    if (leaves.Count >= MaxLeaves) break;
                }
                break;
            case JsonValueKind.String:
                leaves.Add((path, key, element.GetString() ?? string.Empty));
                break;
            case JsonValueKind.Number:
            case JsonValueKind.True:
            case JsonValueKind.False:
                leaves.Add((path, key, element.GetRawText()));
                break;
        }
    }

    private static string AppendProperty(string path, string propertyName) =>
        SimplePropertyRegex().IsMatch(propertyName)
            ? $"{path}.{propertyName}"
            : $"{path}['{propertyName.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("'", "\\'", StringComparison.Ordinal)}']";

    private static string NormalizeKey(string key) =>
        string.Concat(key.Where(char.IsLetterOrDigit)).ToLowerInvariant();

    private static HashSet<string> Tokenize(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        return WordRegex().Matches(value)
            .Select(match => match.Value.ToLowerInvariant())
            .Where(token => token.Length >= 3)
            .Take(50)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
    }

    [GeneratedRegex(@"^[A-Za-z_$][A-Za-z0-9_$]*$")]
    private static partial Regex SimplePropertyRegex();

    [GeneratedRegex(@"[\p{L}\p{N}_]+")]
    private static partial Regex WordRegex();
}
