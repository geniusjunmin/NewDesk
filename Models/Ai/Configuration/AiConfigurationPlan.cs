namespace NewDesk.Models.Ai.Configuration;

public sealed class AiConfigurationPlan
{
    public int Version { get; set; } = 1;
    public string Title { get; set; } = string.Empty;
    public string Summary { get; set; } = string.Empty;
    public bool NeedsClarification { get; set; }
    public List<string> Questions { get; set; } = new();
    public AppSettingsPatch Settings { get; set; } = new();
    public WallpaperDesignPlan? Wallpaper { get; set; }
    public List<DynamicDataDraft> DynamicDataDrafts { get; set; } = new();
    public List<ConfigurationChangeReason> Reasons { get; set; } = new();
    public List<string> Warnings { get; set; } = new();
}

public sealed class ConfigurationChangeReason
{
    public string PropertyName { get; set; } = string.Empty;
    public string Reason { get; set; } = string.Empty;
}
