namespace NewDesk.Models.DynamicData;

public sealed class BrowserDomExtractionResult
{
    public bool Success { get; init; }
    public string Value { get; init; } = string.Empty;
    public string Error { get; init; } = string.Empty;
    public int? LastWorkingSelectorIndex { get; init; }
    public bool RecoveredDeterministically { get; init; }
    public DynamicDataSourceHealth Health { get; init; } = DynamicDataSourceHealth.Broken;
}
