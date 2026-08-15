using System;
using System.Collections.Generic;

namespace NewDesk.Models.DynamicData;

public enum DynamicDataAcquisitionKind
{
    HttpApi = 0,
    StaticHtml = 1,
    BrowserDom = 2
}

public enum DynamicDataExtractionKind
{
    Raw,
    JsonPath,
    XmlPath,
    CssText,
    CssAttribute,
    Regex
}

public enum DynamicDataSourceHealth
{
    Unknown,
    Healthy,
    Degraded,
    Broken,
    NeedsLogin
}

public sealed class BrowserDomWaitPolicy
{
    public int NavigationTimeoutSeconds { get; set; } = 15;
    public int ElementTimeoutSeconds { get; set; } = 10;
    public int StabilizationMilliseconds { get; set; } = 300;
    public bool WaitForSelector { get; set; } = true;
}

public sealed class DynamicExtractionRecipe
{
    public int Version { get; set; } = 1;
    public DynamicDataAcquisitionKind AcquisitionKind { get; set; } = DynamicDataAcquisitionKind.HttpApi;
    public DynamicDataExtractionKind ExtractionKind { get; set; } = DynamicDataExtractionKind.Raw;
    public string RequestUrl { get; set; } = string.Empty;
    public string Method { get; set; } = "GET";
    public string? JsonPath { get; set; }
    public string? XmlPath { get; set; }
    public List<string> CssSelectors { get; set; } = [];
    public string? AttributeName { get; set; }
    public string? RegexPattern { get; set; }
    public BrowserDomWaitPolicy BrowserDomWaitPolicy { get; set; } = new();
    public string? ExpectedValueFingerprint { get; set; }
    public DomElementFingerprint? ElementFingerprint { get; set; }
    public int? LastWorkingSelectorIndex { get; set; }
}

public sealed class DomElementFingerprint
{
    public string TagName { get; set; } = string.Empty;
    public Dictionary<string, string> StableAttributes { get; set; } = new();
    public string NearbyText { get; set; } = string.Empty;
    public string ParentTag { get; set; } = string.Empty;
}
