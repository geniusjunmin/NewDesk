namespace NewDesk.Models;

public enum SettingsDiagnosticSeverity
{
    Info,
    Warning,
    Error
}

public sealed class SettingsDiagnosticIssue
{
    public string Code { get; init; } = string.Empty;
    public SettingsDiagnosticSeverity Severity { get; init; }
    public string Title { get; init; } = string.Empty;
    public string Message { get; init; } = string.Empty;
}
