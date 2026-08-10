using System.Text.Json.Serialization;

namespace NewDesk.Models.Ai.Configuration;

public enum WallpaperPlanBackgroundMode
{
    Auto,
    Image,
    Solid,
    LinearGradient
}

public enum WallpaperAnchor
{
    TopLeft,
    TopCenter,
    TopRight,
    CenterLeft,
    Center,
    CenterRight,
    BottomLeft,
    BottomCenter,
    BottomRight
}

public sealed class WallpaperDesignPlan
{
    public string Name { get; set; } = string.Empty;
    public double DesignWidth { get; set; } = 1920;
    public double DesignHeight { get; set; } = 1080;
    public WallpaperBackgroundPlan Background { get; set; } = new();
    public List<WallpaperElementPlan> Elements { get; set; } = new();
    public int RefreshIntervalMinutes { get; set; }
    public string ReasoningSummary { get; set; } = string.Empty;
    [JsonIgnore]
    public string? PendingLocalBackgroundPath { get; set; }
}

public sealed class WallpaperBackgroundPlan
{
    public WallpaperPlanBackgroundMode Mode { get; set; } = WallpaperPlanBackgroundMode.Auto;
    public string Color1 { get; set; } = "#0F172A";
    public string Color2 { get; set; } = "#1E293B";
    public double GradientAngle { get; set; }
}

public sealed class WallpaperElementPlan
{
    public string ElementType { get; set; } = string.Empty;
    public string Text { get; set; } = string.Empty;
    public string? DataSourceRef { get; set; }
    public WallpaperAnchor Anchor { get; set; } = WallpaperAnchor.TopLeft;
    public double OffsetXPercent { get; set; }
    public double OffsetYPercent { get; set; }
    public double FontSize { get; set; } = 36;
    public string FontFamily { get; set; } = "Microsoft YaHei";
    public string Color { get; set; } = "#FFFFFF";
    public bool Bold { get; set; }
    public bool Italic { get; set; }
    public bool Underline { get; set; }
    public bool Shadow { get; set; }
    public bool Stroke { get; set; }
    public bool Background { get; set; }
    public int ZIndex { get; set; }
}
