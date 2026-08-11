using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;

namespace NewDesk.Services.WebCapture;

public sealed class NormalizedSelectedValue
{
    public string Original { get; init; } = string.Empty;
    public IReadOnlyList<string> TextCandidates { get; init; } = [];
    public decimal? NumericValue { get; init; }
}

public static partial class SelectedValueNormalizer
{
    public static NormalizedSelectedValue Normalize(string? input)
    {
        string original = NormalizeWhitespace(WebUtility.HtmlDecode(input ?? string.Empty));
        var candidates = new List<string>();
        Add(candidates, original);

        string withoutCurrency = new(original.Where(character =>
            CharUnicodeInfo.GetUnicodeCategory(character) != UnicodeCategory.CurrencySymbol).ToArray());
        Add(candidates, NormalizeWhitespace(withoutCurrency));

        string withoutPercent = withoutCurrency.TrimEnd().EndsWith('%')
            ? withoutCurrency.TrimEnd()[..^1].TrimEnd()
            : withoutCurrency;
        Add(candidates, NormalizeWhitespace(withoutPercent));

        foreach (string candidate in candidates.ToArray())
        {
            if (!LooksNumeric(candidate)) continue;
            Add(candidates, candidate.Replace(",", string.Empty, StringComparison.Ordinal)
                .Replace("'", string.Empty, StringComparison.Ordinal)
                .Replace(" ", string.Empty, StringComparison.Ordinal));
        }

        decimal? numeric = null;
        foreach (string candidate in candidates.AsEnumerable().Reverse())
        {
            if (decimal.TryParse(
                candidate,
                NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint | NumberStyles.AllowThousands,
                CultureInfo.InvariantCulture,
                out decimal number))
            {
                numeric = number;
                break;
            }
        }

        return new NormalizedSelectedValue
        {
            Original = original,
            TextCandidates = candidates,
            NumericValue = numeric
        };
    }

    public static bool AreEquivalent(string? selectedText, string? candidateValue)
    {
        NormalizedSelectedValue selected = Normalize(selectedText);
        NormalizedSelectedValue candidate = Normalize(candidateValue);
        if (selected.TextCandidates.Any(left =>
            candidate.TextCandidates.Any(right => string.Equals(left, right, StringComparison.OrdinalIgnoreCase))))
            return true;
        return selected.NumericValue.HasValue && candidate.NumericValue.HasValue &&
            selected.NumericValue.Value == candidate.NumericValue.Value;
    }

    public static string NormalizeWhitespace(string value)
    {
        var builder = new StringBuilder(value.Length);
        bool previousWhitespace = false;
        foreach (char character in value)
        {
            bool whitespace = char.IsWhiteSpace(character) || character is '\u2007' or '\u202F';
            if (whitespace)
            {
                if (!previousWhitespace) builder.Append(' ');
            }
            else
            {
                builder.Append(character);
            }
            previousWhitespace = whitespace;
        }
        return builder.ToString().Trim();
    }

    private static bool LooksNumeric(string value) => NumericEnvelopeRegex().IsMatch(value.Trim());

    private static void Add(List<string> values, string value)
    {
        if (!string.IsNullOrWhiteSpace(value) && !values.Contains(value, StringComparer.OrdinalIgnoreCase))
            values.Add(value);
    }

    [GeneratedRegex(@"^[+-]?[0-9][0-9,.' ]*(?:\.[0-9]+)?$")]
    private static partial Regex NumericEnvelopeRegex();
}
