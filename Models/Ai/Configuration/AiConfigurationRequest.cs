namespace NewDesk.Models.Ai.Configuration;

public enum AiSetupMode
{
    SuggestOnly,
    SmartApply,
    WallpaperOnly,
    FullSafeAuto
}

public sealed class AiConfigurationRequest
{
    public string UserIntent { get; set; } = string.Empty;
    public AiSetupMode Mode { get; set; } = AiSetupMode.SuggestOnly;
    public bool IncludeWallpaper { get; set; }
    public bool IncludeDynamicData { get; set; }
    public AiConfigurationSnapshot Snapshot { get; set; } = new();
}
