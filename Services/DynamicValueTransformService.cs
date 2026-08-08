using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using NewDesk.Models;

namespace NewDesk.Services;

public sealed class DynamicValueTransformResult
{
    public bool IsSuccess { get; init; }
    public string Value { get; init; } = string.Empty;
    public string Error { get; init; } = string.Empty;
}

public static class DynamicValueTransformService
{
    private const int MaxScriptLength = 8 * 1024;
    private const int MaxSteps = 32;
    private const int MaxOutputLength = 4 * 1024;

    public static DynamicValueTransformResult Apply(
        string value,
        DynamicDataTransformMode mode,
        string? script = null)
    {
        if (mode == DynamicDataTransformMode.None)
            return Success(value);
        if (mode == DynamicDataTransformMode.ByteSize)
            return TryFormatByteSize(value, out string formatted)
                ? Success(formatted)
                : Failure("提取结果不是有效的非负字节数。", value);
        return ApplyScript(value, script);
    }

    public static bool TryFormatByteSize(string value, out string formatted)
    {
        formatted = value;
        if (!TryParseNumber(value, out decimal bytes) || bytes < 0) return false;
        const decimal megabyte = 1024m * 1024m;
        const decimal gigabyte = megabyte * 1024m;
        formatted = bytes >= gigabyte
            ? FormatNumber(bytes / gigabyte, "0.00") + " GB"
            : FormatNumber(bytes / megabyte, "0.00") + " MB";
        return true;
    }

    internal static string GetTemplate(string template) => template switch
    {
        "percent" => """
            {"version":1,"steps":[{"op":"multiply","value":100},{"op":"format","format":"0.00"},{"op":"suffix","text":"%"}]}
            """,
        "replace" => """
            {"version":1,"steps":[{"op":"trim"},{"op":"replace","old":"旧文字","new":"新文字"}]}
            """,
        "regex" => """
            {"version":1,"steps":[{"op":"regexReplace","pattern":"[^0-9.]","replacement":""}]}
            """,
        "math" => """
            {"version":1,"steps":[{"op":"add","value":10},{"op":"subtract","value":2},{"op":"multiply","value":3},{"op":"divide","value":4}]}
            """,
        "number" => """
            {"version":1,"steps":[{"op":"round","digits":2},{"op":"format","format":"0.00"}]}
            """,
        "affix" => """
            {"version":1,"steps":[{"op":"prefix","text":"当前："},{"op":"suffix","text":" 单位"}]}
            """,
        "case" => """
            {"version":1,"steps":[{"op":"trim"},{"op":"upper"}]}
            """,
        _ => """
            {"version":1,"steps":[{"op":"divide","value":1000},{"op":"format","format":"0.00"},{"op":"suffix","text":" km"}]}
            """
    };

    private static DynamicValueTransformResult ApplyScript(string input, string? script)
    {
        if (string.IsNullOrWhiteSpace(script)) return Failure("转换脚本不能为空。", input);
        if (script.Length > MaxScriptLength) return Failure($"转换脚本不能超过 {MaxScriptLength} 个字符。", input);

        try
        {
            using var document = JsonDocument.Parse(script, new JsonDocumentOptions
            {
                AllowTrailingCommas = false,
                CommentHandling = JsonCommentHandling.Disallow,
                MaxDepth = 16
            });
            JsonElement root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object ||
                !root.TryGetProperty("version", out var version) || version.GetInt32() != 1 ||
                !root.TryGetProperty("steps", out var steps) || steps.ValueKind != JsonValueKind.Array)
            {
                return Failure("脚本必须是 {\"version\":1,\"steps\":[...]}。", input);
            }
            if (steps.GetArrayLength() > MaxSteps) return Failure($"转换步骤不能超过 {MaxSteps} 步。", input);

            string current = input;
            foreach (var step in steps.EnumerateArray())
            {
                if (step.ValueKind != JsonValueKind.Object ||
                    !step.TryGetProperty("op", out var opValue) ||
                    opValue.ValueKind != JsonValueKind.String)
                    return Failure("每个转换步骤都必须包含字符串 op。", input);

                string op = opValue.GetString() ?? string.Empty;
                var applied = ApplyStep(current, op, step);
                if (!applied.IsSuccess) return applied;
                current = applied.Value;
                if (current.Length > MaxOutputLength)
                    return Failure($"转换结果不能超过 {MaxOutputLength} 个字符。", input);
            }
            return Success(current);
        }
        catch (JsonException ex)
        {
            return Failure($"转换脚本 JSON 无效：{ex.Message}", input);
        }
        catch (Exception ex) when (ex is FormatException or InvalidOperationException or OverflowException or ArgumentException or RegexMatchTimeoutException)
        {
            return Failure($"转换脚本执行失败：{ex.Message}", input);
        }
    }

    private static DynamicValueTransformResult ApplyStep(string current, string op, JsonElement step)
    {
        switch (op)
        {
            case "trim": return Success(current.Trim());
            case "upper": return Success(current.ToUpperInvariant());
            case "lower": return Success(current.ToLowerInvariant());
            case "prefix": return Success(GetRequiredString(step, "text") + current);
            case "suffix": return Success(current + GetRequiredString(step, "text"));
            case "replace":
                return Success(current.Replace(
                    GetRequiredString(step, "old"),
                    GetRequiredString(step, "new"),
                    StringComparison.Ordinal));
            case "regexReplace":
            {
                string pattern = GetRequiredString(step, "pattern");
                if (pattern.Length > 512) return Failure("regexReplace pattern 不能超过 512 个字符。", current);
                return Success(Regex.Replace(
                    current,
                    pattern,
                    GetRequiredString(step, "replacement"),
                    RegexOptions.None,
                    TimeSpan.FromMilliseconds(250)));
            }
            case "bytes":
                return TryFormatByteSize(current, out string bytes) ? Success(bytes) : Failure("bytes 步骤需要非负数字。", current);
            case "add": return ApplyNumber(current, step, (left, right) => left + right);
            case "subtract": return ApplyNumber(current, step, (left, right) => left - right);
            case "multiply": return ApplyNumber(current, step, (left, right) => left * right);
            case "divide":
            {
                decimal divisor = GetRequiredNumber(step, "value");
                return divisor == 0
                    ? Failure("divide 的 value 不能为 0。", current)
                    : ApplyNumber(current, divisor, (left, right) => left / right);
            }
            case "round":
            {
                if (!TryParseNumber(current, out decimal number)) return Failure("round 步骤需要数字。", current);
                int digits = GetRequiredInt(step, "digits");
                if (digits is < 0 or > 10) return Failure("round digits 必须在 0-10 之间。", current);
                return Success(Math.Round(number, digits, MidpointRounding.AwayFromZero).ToString(CultureInfo.InvariantCulture));
            }
            case "format":
            {
                if (!TryParseNumber(current, out decimal number)) return Failure("format 步骤需要数字。", current);
                string format = GetRequiredString(step, "format");
                if (format.Length is 0 or > 32) return Failure("format 长度必须在 1-32 之间。", current);
                return Success(FormatNumber(number, format));
            }
            default: return Failure($"不支持的转换操作：{op}", current);
        }
    }

    private static DynamicValueTransformResult ApplyNumber(
        string current,
        JsonElement step,
        Func<decimal, decimal, decimal> operation) =>
        ApplyNumber(current, GetRequiredNumber(step, "value"), operation);

    private static DynamicValueTransformResult ApplyNumber(
        string current,
        decimal operand,
        Func<decimal, decimal, decimal> operation)
    {
        if (!TryParseNumber(current, out decimal number)) return Failure("算术步骤需要数字。", current);
        return Success(operation(number, operand).ToString(CultureInfo.InvariantCulture));
    }

    private static bool TryParseNumber(string value, out decimal number) => decimal.TryParse(
        value.Trim(),
        NumberStyles.Number | NumberStyles.AllowExponent,
        CultureInfo.InvariantCulture,
        out number);

    private static string FormatNumber(decimal number, string format) =>
        number.ToString(format, CultureInfo.InvariantCulture);

    private static string GetRequiredString(JsonElement step, string name)
    {
        if (!step.TryGetProperty(name, out var property) || property.ValueKind != JsonValueKind.String)
            throw new FormatException($"{step.GetProperty("op").GetString()} 缺少字符串参数 {name}。");
        return property.GetString() ?? string.Empty;
    }

    private static decimal GetRequiredNumber(JsonElement step, string name)
    {
        if (!step.TryGetProperty(name, out var property) || property.ValueKind != JsonValueKind.Number || !property.TryGetDecimal(out decimal value))
            throw new FormatException($"{step.GetProperty("op").GetString()} 缺少数字参数 {name}。");
        return value;
    }

    private static int GetRequiredInt(JsonElement step, string name)
    {
        if (!step.TryGetProperty(name, out var property) || property.ValueKind != JsonValueKind.Number || !property.TryGetInt32(out int value))
            throw new FormatException($"{step.GetProperty("op").GetString()} 缺少整数参数 {name}。");
        return value;
    }

    private static DynamicValueTransformResult Success(string value) => new() { IsSuccess = true, Value = value };
    private static DynamicValueTransformResult Failure(string error, string original) => new() { Value = original, Error = error };
}
