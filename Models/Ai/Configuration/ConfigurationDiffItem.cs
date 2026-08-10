namespace NewDesk.Models.Ai.Configuration;

public enum ConfigurationRiskLevel
{
    Low,
    Medium,
    High,
    Forbidden
}

public enum ConfigurationComponentType
{
    Setting,
    Wallpaper,
    DynamicData
}

public sealed class ConfigurationDiffItem
{
    public ConfigurationComponentType ComponentType { get; set; } = ConfigurationComponentType.Setting;
    public string? ComponentId { get; set; }
    public string PropertyName { get; set; } = string.Empty;
    public string DisplayName { get; set; } = string.Empty;
    public string CurrentValue { get; set; } = string.Empty;
    public string RecommendedValue { get; set; } = string.Empty;
    public string Reason { get; set; } = string.Empty;
    public ConfigurationRiskLevel RiskLevel { get; set; }
    public bool IsSelected { get; set; }
    public bool RequiresExplicitPrivacyConsent => RiskLevel == ConfigurationRiskLevel.High;
    public string SelectionKey => CreateSelectionKey(ComponentType, ComponentId ?? PropertyName);

    public static string CreateSelectionKey(ConfigurationComponentType type, string id) => $"{type}:{id}";
}
