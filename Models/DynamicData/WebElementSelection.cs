using System.Collections.Generic;

namespace NewDesk.Models.DynamicData;

public sealed class WebElementSelection
{
    public string PageUrl { get; set; } = string.Empty;
    public string PageTitle { get; set; } = string.Empty;
    public string SelectedText { get; set; } = string.Empty;
    public string TagName { get; set; } = string.Empty;
    public Dictionary<string, string> AttributeCandidates { get; set; } = new();
    public List<string> SelectorCandidates { get; set; } = [];
    public List<WebSelectorCandidate> SelectorCandidateDetails { get; set; } = [];
    public string NearbyText { get; set; } = string.Empty;
    public string? ParentTag { get; set; }
    public string? XPathFallback { get; set; }
    public WebElementBoundingRect BoundingRect { get; set; } = new();
}

public sealed class WebElementBoundingRect
{
    public double X { get; set; }
    public double Y { get; set; }
    public double Width { get; set; }
    public double Height { get; set; }
}
