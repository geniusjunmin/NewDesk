using System;

namespace NewDesk.Models.DynamicData;

public sealed class WebNetworkResponseCandidate
{
    public string RequestUrl { get; init; } = string.Empty;
    public string Method { get; init; } = "GET";
    public int StatusCode { get; init; }
    public string MimeType { get; init; } = string.Empty;
    public string ResourceType { get; init; } = string.Empty;
    public string ResponseBody { get; init; } = string.Empty;
    public int ResponseSize { get; init; }
    public DateTime ResponseTimestamp { get; init; }
}
