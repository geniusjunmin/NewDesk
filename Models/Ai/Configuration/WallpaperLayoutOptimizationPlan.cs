using System.Text.Json.Serialization;

namespace NewDesk.Models.Ai.Configuration;

public sealed class WallpaperLayoutOptimizationPlan
{
    public List<WallpaperElementLayoutPatch> Elements { get; set; } = new();
    public string Summary { get; set; } = string.Empty;
}

public sealed class WallpaperElementLayoutPatch
{
    [JsonPropertyName("id")]
    public string Id { get; set; } = string.Empty;
    public double? X { get; set; }
    public double? Y { get; set; }
    public double? FontSize { get; set; }
    public string? FontFamily { get; set; }
    public string? Color { get; set; }
    public string? Alignment { get; set; }
    public bool? Bold { get; set; }
    public bool? Italic { get; set; }
    public bool? Underline { get; set; }
    public bool? ShadowEnabled { get; set; }
    public bool? StrokeEnabled { get; set; }
    public bool? BackgroundEnabled { get; set; }
}
