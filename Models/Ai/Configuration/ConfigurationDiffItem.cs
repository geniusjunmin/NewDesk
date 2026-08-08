namespace NewDesk.Models.Ai.Configuration;

public enum ConfigurationRiskLevel
{
    Low,
    Medium,
    High,
    Forbidden
}

public sealed class ConfigurationDiffItem
{
    public string PropertyName { get; set; } = string.Empty;
    public string DisplayName { get; set; } = string.Empty;
    public string CurrentValue { get; set; } = string.Empty;
    public string RecommendedValue { get; set; } = string.Empty;
    public string Reason { get; set; } = string.Empty;
    public ConfigurationRiskLevel RiskLevel { get; set; }
    public bool IsSelected { get; set; }
    public bool RequiresExplicitPrivacyConsent => RiskLevel == ConfigurationRiskLevel.High;
}
