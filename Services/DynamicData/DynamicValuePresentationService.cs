using System.Text.Json;
using NewDesk.Models;
using NewDesk.Models.DynamicData;

namespace NewDesk.Services.DynamicData;

public static class DynamicValuePresentationService
{
    public static DynamicValuePresentationResult Build(string sample, DynamicValuePresentation settings)
    {
        if (settings.DecimalPlaces is < 0 or > 10)
            return Invalid("小数位必须在 0 到 10 之间。");
        if (settings.Prefix.Length > 64 || settings.Suffix.Length > 64)
            return Invalid("前缀和后缀不能超过 64 个字符。");

        DynamicDataTransformMode mode = DynamicDataTransformMode.None;
        string script = string.Empty;
        if (settings.Kind == DynamicValuePresentationKind.FileSize)
        {
            mode = DynamicDataTransformMode.ByteSize;
        }
        else if (settings.Kind is DynamicValuePresentationKind.Number or DynamicValuePresentationKind.Percent)
        {
            var steps = new List<Dictionary<string, object?>>();
            if (settings.NormalizeWhitespace) steps.Add(new() { ["op"] = "trim" });
            steps.Add(new()
            {
                ["op"] = "regexReplace",
                ["pattern"] = "^[^0-9+\\-]*([+\\-]?[0-9][0-9,]*(?:\\.[0-9]+)?).*$",
                ["replacement"] = "$1"
            });
            steps.Add(new() { ["op"] = "replace", ["old"] = ",", ["new"] = "" });
            if (settings.Kind == DynamicValuePresentationKind.Percent)
                steps.Add(new() { ["op"] = "multiply", ["value"] = 100 });
            steps.Add(new() { ["op"] = "round", ["digits"] = settings.DecimalPlaces });
            steps.Add(new() { ["op"] = "format", ["format"] = NumberFormat(settings.DecimalPlaces) });
            mode = DynamicDataTransformMode.Script;
            script = JsonSerializer.Serialize(new { version = 1, steps });
        }
        else if (settings.NormalizeWhitespace && settings.Kind != DynamicValuePresentationKind.Currency)
        {
            mode = DynamicDataTransformMode.Script;
            script = "{\"version\":1,\"steps\":[{\"op\":\"trim\"}]}";
        }

        DynamicValueTransformResult applied = DynamicValueTransformService.Apply(sample, mode, script);
        if (!applied.IsSuccess) return Invalid(applied.Error);
        return new DynamicValuePresentationResult
        {
            IsValid = true,
            TransformMode = mode,
            TransformScript = script,
            Prefix = settings.Prefix,
            Suffix = settings.Suffix,
            Preview = settings.Prefix + applied.Value + settings.Suffix
        };
    }

    public static void ApplyTo(DynamicDataSource source, DynamicValuePresentationResult result)
    {
        if (!result.IsValid) throw new ArgumentException(result.Error, nameof(result));
        source.TransformMode = result.TransformMode;
        source.TransformScript = result.TransformScript;
        source.FormatPrefix = result.Prefix;
        source.FormatSuffix = result.Suffix;
        // The cache stores the final display value consumed by wallpaper rendering.
        // Keep it synchronized with the preview so a newly saved browser selection
        // does not expose the raw candidate value until its first network refresh.
        source.LastCachedValue = result.Preview;
    }

    public static void RefreshCachedPreview(DynamicDataSource source, string rawValue)
    {
        DynamicValueTransformResult transformed = DynamicValueTransformService.Apply(
            rawValue,
            source.TransformMode,
            source.TransformScript);
        string value = transformed.IsSuccess ? transformed.Value : rawValue;
        source.LastCachedValue = (source.FormatPrefix ?? string.Empty) +
                                 value +
                                 (source.FormatSuffix ?? string.Empty);
    }

    public static bool EnsureCachedPreviewHasAffixes(DynamicDataSource source)
    {
        if (string.IsNullOrEmpty(source.LastCachedValue)) return false;
        string prefix = source.FormatPrefix ?? string.Empty;
        string suffix = source.FormatSuffix ?? string.Empty;
        if (prefix.Length == 0 && suffix.Length == 0) return false;

        bool hasPrefix = prefix.Length == 0 || source.LastCachedValue.StartsWith(prefix, StringComparison.Ordinal);
        bool hasSuffix = suffix.Length == 0 || source.LastCachedValue.EndsWith(suffix, StringComparison.Ordinal);
        if (hasPrefix && hasSuffix) return false;

        RefreshCachedPreview(source, source.LastCachedValue);
        return true;
    }

    private static string NumberFormat(int decimalPlaces) =>
        decimalPlaces == 0 ? "0" : "0." + new string('0', decimalPlaces);

    private static DynamicValuePresentationResult Invalid(string error) => new() { Error = error };
}
