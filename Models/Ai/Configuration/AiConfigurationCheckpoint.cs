using NewDesk.Models;

namespace NewDesk.Models.Ai.Configuration;

public sealed class AiConfigurationState
{
    public AppSettings Settings { get; set; } = new();
    public List<WallpaperState> Wallpapers { get; set; } = new();
    public List<DynamicDataSource> DynamicDataSources { get; set; } = new();
    public bool WindowsAutoStart { get; set; }
}

public sealed class AiConfigurationCheckpoint
{
    public int Version { get; set; } = 1;
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
    public AiConfigurationState State { get; set; } = new();
}
