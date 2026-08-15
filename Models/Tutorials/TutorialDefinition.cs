using System.Text.Json.Serialization;

namespace NewDesk.Models.Tutorials;

public sealed class TutorialDefinition
{
    public string Id { get; init; } = string.Empty;
    public int Version { get; init; } = 1;
    public string Category { get; init; } = string.Empty;
    public string TitleKey { get; init; } = string.Empty;
    public string DescriptionKey { get; init; } = string.Empty;
    public string Icon { get; init; } = "📘";
    public string? RequiredFeature { get; init; }
    public IReadOnlyList<TutorialStepDefinition> Steps { get; init; } = [];
}

public sealed class TutorialStepDefinition
{
    public string Id { get; init; } = string.Empty;
    public string TitleKey { get; init; } = string.Empty;
    public string BodyKey { get; init; } = string.Empty;
    public string? Route { get; init; }
    public string? TargetId { get; init; }
    public string? ContextVariable { get; init; }
    [JsonConverter(typeof(JsonStringEnumConverter))]
    public TutorialCoachmarkPlacement Placement { get; init; } = TutorialCoachmarkPlacement.Auto;
    [JsonConverter(typeof(JsonStringEnumConverter))]
    public TutorialCompletionMode CompletionMode { get; init; } = TutorialCompletionMode.ManualNext;
    public string? CompletionEvent { get; init; }
    public string? ExpectedValueKey { get; init; }
    public bool AllowSkip { get; init; } = true;
    public bool PersistentCheckpoint { get; init; }
    public string? BranchCondition { get; init; }
    public string? BranchTargetStepId { get; init; }
}

public enum TutorialCompletionMode
{
    ManualNext,
    TargetClick,
    TextEntered,
    SelectionChanged,
    SemanticEvent,
    WindowOpened,
    TargetAppeared
}

public enum TutorialCoachmarkPlacement { Auto, Top, Bottom, Left, Right, Center }
