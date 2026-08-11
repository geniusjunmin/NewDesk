namespace NewDesk.Models.DynamicData;

public enum DynamicValuePresentationKind
{
    Raw,
    Number,
    Percent,
    Currency,
    FileSize,
    Custom
}

public sealed class DynamicValuePresentation
{
    public DynamicValuePresentationKind Kind { get; set; } = DynamicValuePresentationKind.Raw;
    public int DecimalPlaces { get; set; } = 2;
    public string Prefix { get; set; } = string.Empty;
    public string Suffix { get; set; } = string.Empty;
    public bool NormalizeWhitespace { get; set; } = true;
}

public sealed class DynamicValuePresentationResult
{
    public bool IsValid { get; init; }
    public DynamicDataTransformMode TransformMode { get; init; }
    public string TransformScript { get; init; } = string.Empty;
    public string Prefix { get; init; } = string.Empty;
    public string Suffix { get; init; } = string.Empty;
    public string Preview { get; init; } = string.Empty;
    public string Error { get; init; } = string.Empty;
}
