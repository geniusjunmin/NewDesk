using NewDesk.Models;

namespace NewDesk.Models.Ai.Configuration;

public sealed class PreparedAiConfiguration
{
    public required AiConfigurationPlan Plan { get; init; }
    public required AiSetupMode Mode { get; init; }
    public required AiConfigurationState OriginalState { get; init; }
    public required AiConfigurationState CandidateState { get; init; }
    public required IReadOnlyList<ConfigurationDiffItem> Diff { get; init; }
    public required IReadOnlyDictionary<string, string> DynamicDataReferenceMap { get; init; }
    public WallpaperState? PreparedWallpaper { get; init; }
    public string? PreparedWallpaperFingerprint { get; init; }
    public string? PendingLocalBackgroundPath { get; init; }
    public IReadOnlyList<string> Warnings { get; init; } = [];
    public required string StateFingerprint { get; init; }
}

public sealed class AiConfigurationPreparationResult
{
    public bool IsSuccess => Prepared != null;
    public PreparedAiConfiguration? Prepared { get; init; }
    public string Error { get; init; } = string.Empty;
}
