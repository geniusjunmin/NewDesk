namespace NewDesk.Models.DynamicData;

public enum DynamicDataStabilityRating
{
    Low = 1,
    Medium = 3,
    High = 4,
    VeryHigh = 5
}

public enum DynamicDataResourceCost
{
    Low,
    Medium,
    High
}

public sealed class DynamicDataCandidateValidation
{
    public bool IsValid { get; set; }
    public bool IndependentlyVerified { get; set; }
    public bool UniqueMatch { get; set; }
    public bool NeedsAuthentication { get; set; }
    public string Message { get; set; } = string.Empty;
}

public sealed class DynamicDataDiscoveryCandidate
{
    public string Id { get; set; } = string.Empty;
    public DynamicDataAcquisitionKind AcquisitionKind { get; set; }
    public DynamicDataExtractionKind ExtractionKind { get; set; }
    public string DisplayValue { get; set; } = string.Empty;
    public string SourceDescription { get; set; } = string.Empty;
    public int ConfidenceScore { get; set; }
    public DynamicDataStabilityRating StabilityRating { get; set; }
    public DynamicDataResourceCost ResourceCost { get; set; }
    public DynamicExtractionRecipe Recipe { get; set; } = new();
    public DynamicDataCandidateValidation ValidationResult { get; set; } = new();
    public string Warning { get; set; } = string.Empty;
}

public sealed class DynamicDataDiscoveryResult
{
    public List<DynamicDataDiscoveryCandidate> Candidates { get; set; } = [];
    public DynamicDataDiscoveryCandidate? RecommendedCandidate { get; set; }
    public bool IsAmbiguous { get; set; }
    public string Message { get; set; } = string.Empty;
}
