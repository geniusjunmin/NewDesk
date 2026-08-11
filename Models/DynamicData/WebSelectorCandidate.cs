namespace NewDesk.Models.DynamicData;

public sealed class WebSelectorCandidate
{
    public string Selector { get; set; } = string.Empty;
    public int MatchCount { get; set; }
    public int SelectedValueMatchCount { get; set; }
    public int ConfidenceScore { get; set; }
    public string Strategy { get; set; } = string.Empty;
}
