namespace NewDesk.Models;

public sealed class WallpaperImageAnalysisResult
{
    public int Width { get; set; }
    public int Height { get; set; }
    public double AspectRatio { get; set; }
    public int SourceCropX { get; set; }
    public int SourceCropY { get; set; }
    public int SourceCropWidth { get; set; }
    public int SourceCropHeight { get; set; }
    public double GlobalLuminance { get; set; }
    public double GlobalContrast { get; set; }
    public List<string> TopDominantColors { get; set; } = new();
    public string RecommendedLightTextColor { get; set; } = "#FFFFFF";
    public string RecommendedDarkTextColor { get; set; } = "#111111";
    public List<WallpaperImageGridCell> GridAnalysis { get; set; } = new();
    public List<WallpaperSafeTextZone> SafeTextZones { get; set; } = new();
}

public sealed class WallpaperImageGridCell
{
    public int Column { get; set; }
    public int Row { get; set; }
    public double AverageLuminance { get; set; }
    public double LuminanceVariance { get; set; }
    public double EdgeDensity { get; set; }
}

public sealed class WallpaperSafeTextZone
{
    public string Name { get; set; } = string.Empty;
    public double Brightness { get; set; }
    public double LuminanceVariance { get; set; }
    public double EdgeDensity { get; set; }
    public double SafetyScore { get; set; }
    public string RecommendedTextColor { get; set; } = "#FFFFFF";
}
