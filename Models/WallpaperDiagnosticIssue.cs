namespace NewDesk.Models;

public enum WallpaperDiagnosticSeverity { Info, Warning, Error }

public enum WallpaperDiagnosticKind
{
    OutOfBounds,
    Overlap,
    LowContrast,
    MissingFont,
    BrokenDataSource,
    NearEdge,
    MissingBackground
}

public sealed class WallpaperDiagnosticIssue
{
    public WallpaperDiagnosticKind Kind { get; init; }
    public WallpaperDiagnosticSeverity Severity { get; init; }
    public Guid? ElementId { get; init; }
    public string Message { get; init; } = string.Empty;
    public string Details { get; init; } = string.Empty;
    public bool CanAutoFix { get; init; }
    public bool CanReconfigure { get; init; }
    public string SeveritySymbol => Severity switch
    {
        WallpaperDiagnosticSeverity.Error => "✕",
        WallpaperDiagnosticSeverity.Warning => "⚠",
        _ => "✓"
    };
    public string ActionLabel => CanAutoFix ? "自动修正" : CanReconfigure ? "重新配置" : string.Empty;
    public bool HasAction => CanAutoFix || CanReconfigure;
}

public sealed class WallpaperDiagnosticReport
{
    public List<WallpaperDiagnosticIssue> Issues { get; init; } = [];
    public bool HasErrors => Issues.Any(issue => issue.Severity == WallpaperDiagnosticSeverity.Error);
    public int WarningCount => Issues.Count(issue => issue.Severity == WallpaperDiagnosticSeverity.Warning);
}
