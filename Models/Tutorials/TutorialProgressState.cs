namespace NewDesk.Models.Tutorials;

public enum TutorialProgressStatus { NotStarted, InProgress, Completed }

public sealed class TutorialProgressState
{
    public string TutorialId { get; set; } = string.Empty;
    public int TutorialVersion { get; set; }
    public TutorialProgressStatus Status { get; set; }
    public string? LastCheckpointStepId { get; set; }
    public DateTime? CompletedTime { get; set; }
}
