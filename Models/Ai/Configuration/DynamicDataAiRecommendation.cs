using NewDesk.Models;

namespace NewDesk.Models.Ai.Configuration;

public sealed class DynamicDataAiRecommendation
{
    public string Name { get; set; } = string.Empty;
    public string ExtractionType { get; set; } = "JsonPath";
    public string ExtractionRule { get; set; } = string.Empty;
    public string FormatPrefix { get; set; } = string.Empty;
    public string FormatSuffix { get; set; } = string.Empty;
    public DynamicDataTransformMode TransformMode { get; set; } = DynamicDataTransformMode.None;
    public string TransformScript { get; set; } = string.Empty;
}
