using System.Text;
using NewDesk.Models;
using NewDesk.Models.Ai;
using NewDesk.Models.Ai.Configuration;

namespace NewDesk.Services.Ai.Configuration;

public sealed class AiWallpaperDesignResult
{
    public bool IsSuccess => Draft != null;
    public WallpaperState? Draft { get; init; }
    public AiConfigurationPlan? ConfigurationPlan { get; init; }
    public WallpaperImageAnalysisResult? ImageAnalysis { get; init; }
    public IReadOnlyList<string> Warnings { get; init; } = [];
    public string Error { get; init; } = string.Empty;
}

public sealed class AiWallpaperDesignService
{
    private readonly AiConfigurationPlanner _planner;
    private readonly WallpaperImageAnalysisService _imageAnalysisService;

    public AiWallpaperDesignService(
        AiConfigurationPlanner? planner = null,
        WallpaperImageAnalysisService? imageAnalysisService = null)
    {
        _planner = planner ?? new AiConfigurationPlanner();
        _imageAnalysisService = imageAnalysisService ?? new WallpaperImageAnalysisService();
    }

    public async Task<AiWallpaperDesignResult> CreateDraftAsync(
        string userIntent,
        WallpaperState? currentWallpaper,
        AiProviderConfig? provider = null,
        Func<CloudSendPreview, Task<bool>>? cloudConsentCallback = null,
        CancellationToken cancellationToken = default,
        string? pendingLocalBackgroundPath = null)
    {
        WallpaperImageAnalysisResult? analysis = null;
        SanitizedDisplaySnapshot display = SanitizedDisplaySnapshotService.Capture();
        double targetWidth = currentWallpaper?.DesignWidth > 0 ? currentWallpaper.DesignWidth : display.PrimaryWidth;
        double targetHeight = currentWallpaper?.DesignHeight > 0 ? currentWallpaper.DesignHeight : display.PrimaryHeight;
        string localImagePath = !string.IsNullOrWhiteSpace(pendingLocalBackgroundPath)
            ? pendingLocalBackgroundPath
            : currentWallpaper == null
                ? string.Empty
                : WallpaperService.ResolveAssetPath(currentWallpaper.BackgroundImagePath, currentWallpaper.BackgroundAssetId);
        if (!string.IsNullOrEmpty(localImagePath))
        {
            analysis = await _imageAnalysisService.AnalyzeForTargetAsync(
                localImagePath,
                targetWidth,
                targetHeight,
                cancellationToken);
        }

        string safeIntent = string.IsNullOrWhiteSpace(localImagePath)
            ? userIntent
            : $"{userIntent}\n\nLocal image analysis metadata (the image and path are not provided):\n{BuildImageMetadata(analysis!)}";
        var configurationRequest = new AiConfigurationRequest
        {
            UserIntent = safeIntent,
            Mode = AiSetupMode.WallpaperOnly,
            IncludeWallpaper = true,
            IncludeDynamicData = true,
            Snapshot = AiConfigurationSnapshotBuilder.Build()
        };
        var plannerResult = await _planner.PlanAsync(
            configurationRequest,
            provider,
            cloudConsentCallback,
            cancellationToken);
        if (!plannerResult.IsSuccess || plannerResult.Plan?.Wallpaper == null)
        {
            return new AiWallpaperDesignResult
            {
                ConfigurationPlan = plannerResult.Plan,
                ImageAnalysis = analysis,
                Error = string.IsNullOrWhiteSpace(plannerResult.Error) ? "AI 没有返回壁纸设计方案。" : plannerResult.Error
            };
        }

        var design = plannerResult.Plan.Wallpaper;
        design.DesignWidth = targetWidth;
        design.DesignHeight = targetHeight;
        design.PendingLocalBackgroundPath = string.IsNullOrWhiteSpace(pendingLocalBackgroundPath)
            ? null
            : pendingLocalBackgroundPath;
        var sources = DynamicDataService.LoadSources();
        var layout = WallpaperLayoutEngine.CreateDraft(
            design,
            currentWallpaper,
            analysis,
            sources.Select(source => source.Id).ToList());
        if (!layout.IsValid)
        {
            return new AiWallpaperDesignResult
            {
                ConfigurationPlan = plannerResult.Plan,
                ImageAnalysis = analysis,
                Error = $"壁纸布局验证失败：{string.Join("；", layout.Errors)}"
            };
        }

        return new AiWallpaperDesignResult
        {
            Draft = layout.Draft,
            ConfigurationPlan = plannerResult.Plan,
            ImageAnalysis = analysis,
            Warnings = layout.Warnings
        };
    }

    public static string BuildImageMetadata(WallpaperImageAnalysisResult analysis)
    {
        var builder = new StringBuilder();
        builder.AppendLine($"Image dimensions: {analysis.Width}x{analysis.Height}");
        builder.AppendLine($"Aspect ratio: {analysis.AspectRatio:F3}");
        builder.AppendLine($"Global luminance: {analysis.GlobalLuminance:F3}");
        builder.AppendLine($"Global contrast: {analysis.GlobalContrast:F3}");
        builder.AppendLine($"Dominant colors: {string.Join(", ", analysis.TopDominantColors)}");
        builder.AppendLine("Safe zones:");
        foreach (var zone in analysis.SafeTextZones)
        {
            builder.AppendLine($"{zone.Name}: brightness={zone.Brightness:F2}, edgeDensity={zone.EdgeDensity:F2}, recommendedText={zone.RecommendedTextColor}");
        }
        return builder.ToString();
    }
}
