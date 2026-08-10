namespace NewDesk.Models.Ai.Configuration;

public enum DynamicDataDraftKind
{
    Existing,
    WeatherPreset,
    AiText
}

public sealed class DynamicDataDraft
{
    public string? DraftRef { get; set; }
    public DynamicDataDraftKind Kind { get; set; }
    public string Name { get; set; } = string.Empty;
    public string? ExistingDataSourceId { get; set; }
    public string? Preset { get; set; }
    public string? City { get; set; }
    public string? ProviderId { get; set; }
    public string? ModelId { get; set; }
    public string? AiPrompt { get; set; }
    public int RefreshIntervalMinutes { get; set; }
    public int CacheTtlMinutes { get; set; } = 15;
}
