using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using System.Xml.XPath;
using AngleSharp.Dom;
using AngleSharp.Html.Parser;
using NewDesk.Models.DynamicData;

namespace NewDesk.Services.DynamicData;

public enum ApiResponseFormat
{
    Json,
    Xml,
    Html,
    Text
}

public sealed class ApiResponseField
{
    public string Name { get; init; } = string.Empty;
    public string Path { get; init; } = string.Empty;
    public string Preview { get; init; } = string.Empty;
    public DynamicDataExtractionKind ExtractionKind { get; init; }
    public string Rule { get; init; } = string.Empty;
    public bool IsSelectable { get; init; }
    public List<ApiResponseField> Children { get; init; } = [];
    public string DisplayText => string.IsNullOrEmpty(Preview) ? Name : $"{Name}   =   {Preview}";
}

public sealed class ApiResponseInspectionResult
{
    public ApiResponseFormat Format { get; init; }
    public string FormatName => Format switch
    {
        ApiResponseFormat.Json => "JSON",
        ApiResponseFormat.Xml => "XML",
        ApiResponseFormat.Html => "HTML",
        _ => "纯文本"
    };
    public List<ApiResponseField> Fields { get; init; } = [];
    public string RawPreview { get; init; } = string.Empty;
}

public static partial class ApiResponseInspector
{
    private const int MaxFields = 1000;
    private const int MaxPreviewLength = 160;

    public static ApiResponseInspectionResult Inspect(string content, string? contentType = null)
    {
        content ??= string.Empty;
        string trimmed = content.TrimStart();
        if (LooksLikeJson(trimmed, contentType) && TryInspectJson(content, out ApiResponseInspectionResult? json) && json != null)
            return json;
        if (LooksLikeHtml(trimmed, contentType) && TryInspectHtml(content, out ApiResponseInspectionResult? html) && html != null)
            return html;
        if (LooksLikeXml(trimmed, contentType) && TryInspectXml(content, out ApiResponseInspectionResult? xml) && xml != null)
            return xml;
        return InspectText(content);
    }

    public static bool TryExtractXml(string content, string path, out string value)
    {
        value = string.Empty;
        if (string.IsNullOrWhiteSpace(content) || string.IsNullOrWhiteSpace(path)) return false;
        try
        {
            XDocument document = XDocument.Parse(content, LoadOptions.None);
            object? selected = document.XPathEvaluate(path);
            object? first = selected is IEnumerable<object> sequence ? sequence.FirstOrDefault() : selected;
            value = first switch
            {
                XElement element => element.Value,
                XAttribute attribute => attribute.Value,
                null => string.Empty,
                _ => Convert.ToString(first, CultureInfo.InvariantCulture) ?? string.Empty
            };
            return first != null;
        }
        catch
        {
            return false;
        }
    }

    public static bool TryExtractHtml(
        string content,
        IEnumerable<string> selectors,
        string? attributeName,
        out string value)
    {
        value = string.Empty;
        try
        {
            IDocument document = new HtmlParser().ParseDocument(content);
            foreach (string selector in selectors.Where(item => !string.IsNullOrWhiteSpace(item)))
            {
                IElement? element;
                try { element = document.QuerySelector(selector); }
                catch { continue; }
                if (element == null) continue;
                string? candidate = string.IsNullOrWhiteSpace(attributeName)
                    ? Normalize(element.TextContent)
                    : element.GetAttribute(attributeName);
                if (candidate == null) continue;
                value = candidate;
                return true;
            }
            return false;
        }
        catch
        {
            return false;
        }
    }

    private static bool TryInspectJson(string content, out ApiResponseInspectionResult? result)
    {
        try
        {
            using JsonDocument document = JsonDocument.Parse(content, new JsonDocumentOptions { MaxDepth = 64 });
            int count = 0;
            var root = BuildJsonNode("$", "$", document.RootElement, ref count);
            result = Result(ApiResponseFormat.Json, content, [root]);
            return true;
        }
        catch (JsonException)
        {
            result = null;
            return false;
        }
    }

    private static ApiResponseField BuildJsonNode(string name, string path, JsonElement element, ref int count)
    {
        var children = new List<ApiResponseField>();
        if (count < MaxFields && element.ValueKind == JsonValueKind.Object)
        {
            foreach (JsonProperty property in element.EnumerateObject())
            {
                if (++count > MaxFields) break;
                string childPath = AppendJsonProperty(path, property.Name);
                children.Add(BuildJsonNode(property.Name, childPath, property.Value, ref count));
            }
        }
        else if (count < MaxFields && element.ValueKind == JsonValueKind.Array)
        {
            int index = 0;
            foreach (JsonElement item in element.EnumerateArray())
            {
                if (++count > MaxFields) break;
                string childPath = $"{path}[{index}]";
                children.Add(BuildJsonNode($"[{index}]", childPath, item, ref count));
                index++;
            }
        }

        bool selectable = element.ValueKind is not (JsonValueKind.Object or JsonValueKind.Array);
        return new ApiResponseField
        {
            Name = name,
            Path = path,
            Preview = selectable ? Preview(JsonScalar(element)) : LocalizationService.Translate($"{children.Count} 项"),
            ExtractionKind = DynamicDataExtractionKind.JsonPath,
            Rule = path,
            IsSelectable = selectable,
            Children = children
        };
    }

    private static bool TryInspectXml(string content, out ApiResponseInspectionResult? result)
    {
        try
        {
            XDocument document = XDocument.Parse(content, LoadOptions.None);
            if (document.Root == null) throw new InvalidOperationException();
            int count = 0;
            ApiResponseField root = BuildXmlNode(
                document.Root,
                $"/*[local-name()={XPathLiteral(document.Root.Name.LocalName)}][1]",
                ref count);
            result = Result(ApiResponseFormat.Xml, content, [root]);
            return true;
        }
        catch
        {
            result = null;
            return false;
        }
    }

    private static ApiResponseField BuildXmlNode(XElement element, string path, ref int count)
    {
        var children = new List<ApiResponseField>();
        foreach (XAttribute attribute in element.Attributes())
        {
            if (++count > MaxFields) break;
            children.Add(new ApiResponseField
            {
                Name = $"@{attribute.Name.LocalName}",
                Path = $"{path}/@*[local-name()={XPathLiteral(attribute.Name.LocalName)}]",
                Rule = $"{path}/@*[local-name()={XPathLiteral(attribute.Name.LocalName)}]", Preview = Preview(attribute.Value),
                ExtractionKind = DynamicDataExtractionKind.XmlPath, IsSelectable = true
            });
        }

        var siblingIndexes = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (XElement child in element.Elements())
        {
            if (++count > MaxFields) break;
            string key = child.Name.LocalName;
            siblingIndexes[key] = siblingIndexes.GetValueOrDefault(key) + 1;
            children.Add(BuildXmlNode(
                child,
                $"{path}/*[local-name()={XPathLiteral(key)}][{siblingIndexes[key]}]",
                ref count));
        }

        bool selectable = !element.HasElements && !string.IsNullOrWhiteSpace(element.Value);
        return new ApiResponseField
        {
            Name = element.Name.LocalName, Path = path, Rule = path,
            Preview = selectable ? Preview(element.Value) : LocalizationService.Translate($"{children.Count} 项"),
            ExtractionKind = DynamicDataExtractionKind.XmlPath, IsSelectable = selectable, Children = children
        };
    }

    private static bool TryInspectHtml(string content, out ApiResponseInspectionResult? result)
    {
        try
        {
            IDocument document = new HtmlParser().ParseDocument(content);
            var fields = new List<ApiResponseField>();
            foreach (IElement element in document.All)
            {
                if (fields.Count >= MaxFields) break;
                if (element.Children.Length > 0 || element.LocalName is "script" or "style" or "head") continue;
                string value = Normalize(element.TextContent);
                if (string.IsNullOrWhiteSpace(value)) continue;
                string selector = BuildCssSelector(element);
                fields.Add(new ApiResponseField
                {
                    Name = $"<{element.LocalName}>", Path = selector, Rule = selector,
                    Preview = Preview(value), ExtractionKind = DynamicDataExtractionKind.CssText, IsSelectable = true
                });
            }
            result = Result(ApiResponseFormat.Html, content, fields);
            return true;
        }
        catch
        {
            result = null;
            return false;
        }
    }

    private static ApiResponseInspectionResult InspectText(string content)
    {
        var fields = new List<ApiResponseField>();
        string[] lines = content.Replace("\r\n", "\n").Split('\n');
        for (int index = 0; index < lines.Length && fields.Count < MaxFields; index++)
        {
            string line = lines[index].Trim();
            if (line.Length == 0) continue;
            Match pair = KeyValueLineRegex().Match(line);
            string name;
            string rule;
            string preview;
            if (pair.Success)
            {
                name = pair.Groups["key"].Value.Trim();
                preview = pair.Groups["value"].Value.Trim();
                rule = $@"(?m)^\s*{Regex.Escape(name)}\s*[:=]\s*(.*?)\s*$";
            }
            else
            {
                name = $"第 {index + 1} 行";
                preview = line;
                rule = $@"(?m)^(?:[^\r\n]*\r?\n){{{index}}}([^\r\n]*)";
            }
            fields.Add(new ApiResponseField
            {
                Name = name, Path = name, Rule = rule, Preview = Preview(preview),
                ExtractionKind = DynamicDataExtractionKind.Regex, IsSelectable = true
            });
        }
        return Result(ApiResponseFormat.Text, content, fields);
    }

    private static ApiResponseInspectionResult Result(ApiResponseFormat format, string content, List<ApiResponseField> fields) => new()
    {
        Format = format,
        Fields = fields,
        RawPreview = content.Length <= 4000 ? content : content[..4000] + "…"
    };

    private static string AppendJsonProperty(string path, string propertyName) =>
        SimpleJsonPropertyRegex().IsMatch(propertyName)
            ? $"{path}.{propertyName}"
            : $"{path}['{propertyName.Replace("\\", "\\\\").Replace("'", "\\'")}']";

    private static string XPathLiteral(string value) => value.Contains('\'')
        ? $"\"{value.Replace("\"", string.Empty)}\""
        : $"'{value}'";

    private static string JsonScalar(JsonElement element) => element.ValueKind switch
    {
        JsonValueKind.String => element.GetString() ?? string.Empty,
        JsonValueKind.Null => "null",
        _ => element.GetRawText()
    };

    private static string BuildCssSelector(IElement element)
    {
        string? id = element.Id;
        if (!string.IsNullOrWhiteSpace(id))
            return $"[id=\"{id.Replace("\\", "\\\\").Replace("\"", "\\\"")}\"]";

        var parts = new Stack<string>();
        IElement? current = element;
        while (current != null && current.LocalName != "html" && parts.Count < 6)
        {
            int position = current.ParentElement?.Children
                .Where(sibling => sibling.LocalName == current.LocalName)
                .TakeWhile(sibling => !ReferenceEquals(sibling, current)).Count() + 1 ?? 1;
            parts.Push($"{current.LocalName}:nth-of-type({position})");
            current = current.ParentElement;
        }
        return string.Join(" > ", parts);
    }

    private static string Preview(string value)
    {
        string normalized = Normalize(value);
        return normalized.Length > MaxPreviewLength ? normalized[..MaxPreviewLength] + "…" : normalized;
    }
    private static string Normalize(string value) => WhitespaceRegex().Replace(value, " ").Trim();
    private static bool LooksLikeJson(string text, string? contentType) =>
        contentType?.Contains("json", StringComparison.OrdinalIgnoreCase) == true || text.StartsWith('{') || text.StartsWith('[');
    private static bool LooksLikeHtml(string text, string? contentType) =>
        contentType?.Contains("html", StringComparison.OrdinalIgnoreCase) == true ||
        text.StartsWith("<!doctype html", true, CultureInfo.InvariantCulture) || text.StartsWith("<html", true, CultureInfo.InvariantCulture);
    private static bool LooksLikeXml(string text, string? contentType) =>
        contentType?.Contains("xml", StringComparison.OrdinalIgnoreCase) == true || text.StartsWith('<');

    [GeneratedRegex(@"^[A-Za-z_$][A-Za-z0-9_$]*$")]
    private static partial Regex SimpleJsonPropertyRegex();
    [GeneratedRegex(@"^(?<key>[^:=]{1,120})\s*[:=]\s*(?<value>.+)$")]
    private static partial Regex KeyValueLineRegex();
    [GeneratedRegex(@"\s+")]
    private static partial Regex WhitespaceRegex();
}
