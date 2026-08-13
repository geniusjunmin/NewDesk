using System;
using NewDesk.Models;
using NewDesk.Models.DynamicData;

namespace NewDesk.Services.DynamicData;

public static class LegacyDynamicDataRecipeAdapter
{
    public static DynamicExtractionRecipe Resolve(DynamicDataSource source)
    {
        ArgumentNullException.ThrowIfNull(source);
        return source.Recipe ?? FromLegacyFields(source);
    }

    public static DynamicExtractionRecipe FromLegacyFields(DynamicDataSource source)
    {
        ArgumentNullException.ThrowIfNull(source);

        return new DynamicExtractionRecipe
        {
            AcquisitionKind = source.Type switch
            {
                DynamicDataSourceType.WebPage => DynamicDataAcquisitionKind.StaticHtml,
                _ => DynamicDataAcquisitionKind.HttpApi
            },
            ExtractionKind = ParseLegacyExtractionKind(source.ExtractionType),
            RequestUrl = source.Url ?? string.Empty,
            Method = string.IsNullOrWhiteSpace(source.Method) ? "GET" : source.Method,
            JsonPath = Is(source.ExtractionType, "JsonPath", "JSONPath", "Json")
                ? source.ExtractionRule
                : null,
            XmlPath = Is(source.ExtractionType, "XmlPath", "XPath", "Xml")
                ? source.ExtractionRule
                : null,
            RegexPattern = Is(source.ExtractionType, "Regex")
                ? source.ExtractionRule
                : null
        };
    }

    private static DynamicDataExtractionKind ParseLegacyExtractionKind(string? extractionType)
    {
        if (Is(extractionType, "JsonPath", "JSONPath", "Json"))
            return DynamicDataExtractionKind.JsonPath;
        if (Is(extractionType, "XmlPath", "XPath", "Xml"))
            return DynamicDataExtractionKind.XmlPath;
        if (Is(extractionType, "Regex"))
            return DynamicDataExtractionKind.Regex;
        return DynamicDataExtractionKind.Raw;
    }

    private static bool Is(string? value, params string[] candidates)
    {
        foreach (string candidate in candidates)
        {
            if (string.Equals(value, candidate, StringComparison.OrdinalIgnoreCase)) return true;
        }
        return false;
    }
}
