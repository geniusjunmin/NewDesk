using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using System.Windows;
using NewDesk.Models;
using NewDesk.Models.Ai;
using NewDesk.Models.Ai.Configuration;

namespace NewDesk.Services.Ai.Configuration;

public interface IAiWallpaperLayoutModelClient
{
    Task<string> CompleteAsync(AiTurnRequest request, CancellationToken cancellationToken);
}

public sealed class OrchestratorWallpaperLayoutModelClient : IAiWallpaperLayoutModelClient
{
    public async Task<string> CompleteAsync(AiTurnRequest request, CancellationToken cancellationToken) =>
        (await AiOrchestrator.ExecuteTurnAsync(request, cancellationToken: cancellationToken)).Content;
}

public sealed class WallpaperLayoutOptimizationResult
{
    public bool IsSuccess => Draft != null;
    public WallpaperState? Draft { get; init; }
    public string Summary { get; init; } = string.Empty;
    public string Error { get; init; } = string.Empty;
    public string? AiError { get; init; }
    public bool UsedLocalFallback { get; init; }
    public int ModelRequestCount { get; init; }
}

public sealed partial class WallpaperLayoutOptimizationService
{
    private const string SystemPrompt = """
        You are the NewDesk wallpaper layout optimizer.
        Optimize every existing element for readability, visual hierarchy, spacing, and balance.
        Return exactly one JSON object. Do not use Markdown.
        Never add, remove, rename, or invent element IDs.
        Never return or change text, dynamic type, data source, image path, URL, or application settings.
        Coordinates are absolute pixels in the supplied design canvas.
        X and Y always describe the visual top-left corner; alignment does not change the coordinate anchor.
        Prefer one coherent vertical group with a shared left, center, or right visual edge and even spacing.
        Keep every element inside the canvas with at least a 3% margin and avoid overlap.
        Font size must be between 8 and 300.
        Allowed alignment values are Left, Center, Right.
        Color must be #RRGGBB or #AARRGGBB.
        Return every supplied element exactly once using this schema only:
        {"elements":[{"id":"exact-id","x":0,"y":0,"fontSize":36,"fontFamily":"Microsoft YaHei","color":"#FFFFFF","alignment":"Left","bold":false,"italic":false,"underline":false,"shadowEnabled":true,"strokeEnabled":false,"backgroundEnabled":false}],"summary":"short explanation"}
        """;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow
    };

    private readonly IAiWallpaperLayoutModelClient _modelClient;
    private readonly WallpaperImageAnalysisService _imageAnalysisService;

    public WallpaperLayoutOptimizationService(
        IAiWallpaperLayoutModelClient? modelClient = null,
        WallpaperImageAnalysisService? imageAnalysisService = null)
    {
        _modelClient = modelClient ?? new OrchestratorWallpaperLayoutModelClient();
        _imageAnalysisService = imageAnalysisService ?? new WallpaperImageAnalysisService();
    }

    public async Task<WallpaperLayoutOptimizationResult> OptimizeAsync(
        WallpaperState current,
        AiProviderConfig provider,
        Func<CloudSendPreview, Task<bool>>? cloudConsentCallback = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(current);
        ArgumentNullException.ThrowIfNull(provider);
        if (current.TextElements.Count == 0)
            return new WallpaperLayoutOptimizationResult { Error = "当前壁纸没有可优化的文字元素。" };

        WallpaperImageAnalysisResult? analysis = await TryAnalyzeBackgroundAsync(current, cancellationToken);
        string originalPrompt = BuildPrompt(current, analysis);
        var request = CreateTurnRequest(originalPrompt, provider, cloudConsentCallback);
        string response;
        int requestCount = 0;
        try
        {
            response = await _modelClient.CompleteAsync(request, cancellationToken);
            requestCount++;
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception ex)
        {
            return CreateFallback(current, analysis, $"AI 请求失败：{ex.Message}", requestCount);
        }

        var parsed = Parse(response);
        string validationError = string.Empty;
        WallpaperState? draft = null;
        if (parsed.Plan != null)
            draft = ApplyAndNormalize(current, parsed.Plan, analysis, out validationError);

        if (draft == null)
        {
            string firstError = parsed.Error ?? validationError;
            request.UserPrompt = BuildRepairPrompt(originalPrompt, response, firstError);
            try
            {
                response = await _modelClient.CompleteAsync(request, cancellationToken);
                requestCount++;
                parsed = Parse(response);
                if (parsed.Plan != null)
                    draft = ApplyAndNormalize(current, parsed.Plan, analysis, out validationError);
            }
            catch (OperationCanceledException) { throw; }
            catch (Exception ex)
            {
                return CreateFallback(current, analysis, $"AI 修复请求失败：{ex.Message}", requestCount);
            }
        }

        if (draft == null)
        {
            string error = parsed.Error ?? validationError;
            return CreateFallback(current, analysis, $"AI 返回布局无效：{error}", requestCount);
        }

        return new WallpaperLayoutOptimizationResult
        {
            Draft = draft,
            Summary = string.IsNullOrWhiteSpace(parsed.Plan!.Summary) ? "已优化全部元素的层级、字号和间距。" : parsed.Plan.Summary,
            ModelRequestCount = requestCount
        };
    }

    internal static WallpaperState? ApplyAndNormalize(
        WallpaperState current,
        WallpaperLayoutOptimizationPlan plan,
        WallpaperImageAnalysisResult? analysis,
        out string error)
    {
        error = string.Empty;
        var currentIds = current.TextElements.Select(element => element.Id.ToString("D")).ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (plan.Elements.Count != currentIds.Count)
        {
            error = $"AI 必须返回全部 {currentIds.Count} 个现有元素，实际返回 {plan.Elements.Count} 个。";
            return null;
        }

        foreach (var patch in plan.Elements)
        {
            if (!Guid.TryParse(patch.Id, out var parsedId))
            {
                error = $"AI 返回了无效元素 ID：{patch.Id}";
                return null;
            }
            patch.Id = parsedId.ToString("D");
        }
        var duplicates = plan.Elements.GroupBy(patch => patch.Id, StringComparer.OrdinalIgnoreCase)
            .FirstOrDefault(group => group.Count() > 1);
        if (duplicates != null)
        {
            error = $"AI 重复返回元素 ID：{duplicates.Key}";
            return null;
        }
        if (plan.Elements.Any(patch => !currentIds.Contains(patch.Id)))
        {
            error = "AI 返回了不存在的元素 ID。";
            return null;
        }

        var draft = DeepClone(current);
        var patches = plan.Elements.ToDictionary(patch => patch.Id, StringComparer.OrdinalIgnoreCase);
        foreach (var element in draft.TextElements)
        {
            var patch = patches[element.Id.ToString("D")];
            if (!ApplyPatch(element, patch, out error)) return null;
        }

        NormalizeFontSizes(draft);
        ArrangeAsCoherentGroup(draft, analysis);
        if (!ArrangeWithinCanvas(draft, out var rects, out error)) return null;
        var validation = WallpaperLayoutValidator.Validate(draft, rects, analysis,
            DynamicDataService.LoadSources().Select(source => source.Id).ToList());
        if (!validation.IsValid)
        {
            error = string.Join("；", validation.Errors);
            return null;
        }
        return draft;
    }

    internal static WallpaperState CreateDeterministicLayout(
        WallpaperState current,
        WallpaperImageAnalysisResult? analysis = null)
    {
        var draft = DeepClone(current);
        double height = Math.Max(1, draft.DesignHeight);
        foreach (var element in draft.TextElements)
        {
            element.FontFamily = InstalledFontService.ResolveFont(element.FontFamily);
            element.FontSize = element.DynamicType switch
            {
                "GregorianDate" => Math.Clamp(height * 0.065, 42, 86),
                "DayOfWeek" => Math.Clamp(height * 0.048, 30, 62),
                "LunarDate" => Math.Clamp(height * 0.038, 26, 50),
                "Api" or "DataSource" => Math.Clamp(height * 0.045, 28, 58),
                _ => Math.Clamp(height * 0.026, 18, 36)
            };
            element.ShadowEnabled = true;
        }

        ArrangeAsCoherentGroup(draft, analysis);
        ArrangeWithinCanvas(draft, out _, out _);
        return draft;
    }

    private static void NormalizeFontSizes(WallpaperState draft)
    {
        double height = Math.Max(1, draft.DesignHeight);
        foreach (var element in draft.TextElements)
        {
            (double minRatio, double maxRatio) = element.DynamicType switch
            {
                "GregorianDate" => (0.048, 0.078),
                "DayOfWeek" => (0.032, 0.058),
                "LunarDate" => (0.028, 0.050),
                "Api" or "DataSource" => (0.026, 0.050),
                _ => (0.018, 0.060)
            };
            double minimum = Math.Clamp(height * minRatio, 12, 300);
            double maximum = Math.Clamp(height * maxRatio, minimum, 300);
            element.FontSize = Math.Clamp(element.FontSize, minimum, maximum);
        }
    }

    private static void ArrangeAsCoherentGroup(
        WallpaperState draft,
        WallpaperImageAnalysisResult? analysis)
    {
        if (draft.TextElements.Count == 0) return;

        double width = Math.Max(1, draft.DesignWidth);
        double height = Math.Max(1, draft.DesignHeight);
        string zoneName = analysis?.SafeTextZones.FirstOrDefault()?.Name ?? DeterminePreferredZone(draft);
        bool right = zoneName.Contains("Right", StringComparison.Ordinal);
        bool center = !right && !zoneName.Contains("Left", StringComparison.Ordinal);
        double marginX = width * 0.04;
        double marginY = height * 0.05;
        double gap = Math.Max(10, height * 0.018);
        var orderedElements = draft.TextElements
            .Where(element => !element.IsLocked)
            .OrderBy(GetSemanticOrder)
            .ThenBy(element => element.Y)
            .ToList();
        if (orderedElements.Count == 0) return;

        List<Size> sizes = orderedElements.Select(MeasureForOptimization).ToList();
        for (int attempt = 0; attempt < 20; attempt++)
        {
            double totalHeight = sizes.Sum(size => size.Height) + gap * Math.Max(0, sizes.Count - 1);
            bool fits = totalHeight <= height - (marginY * 2) &&
                        sizes.All(size => size.Width <= width - (marginX * 2));
            if (fits) break;

            foreach (var element in orderedElements)
                element.FontSize = Math.Max(8, element.FontSize * 0.92);
            gap = Math.Max(6, gap * 0.94);
            sizes = orderedElements.Select(MeasureForOptimization).ToList();
        }

        double groupHeight = sizes.Sum(size => size.Height) + gap * Math.Max(0, sizes.Count - 1);
        double y = zoneName.StartsWith("Bottom", StringComparison.Ordinal)
            ? height - marginY - groupHeight
            : zoneName.StartsWith("Center", StringComparison.Ordinal)
                ? (height - groupHeight) / 2
                : Math.Max(marginY, height * 0.06);
        y = Math.Clamp(y, marginY, Math.Max(marginY, height - marginY - groupHeight));

        for (int index = 0; index < orderedElements.Count; index++)
        {
            var element = orderedElements[index];
            var size = sizes[index];
            element.X = right
                ? width - marginX - size.Width
                : center ? (width - size.Width) / 2 : marginX;
            element.Y = y;
            element.Alignment = right ? "Right" : center ? "Center" : "Left";
            y += size.Height + gap;
        }
    }

    private static string DeterminePreferredZone(WallpaperState draft)
    {
        double averageCenterX = draft.TextElements
            .Select(element => element.X + (MeasureForOptimization(element).Width / 2))
            .Average();
        string horizontal = averageCenterX >= draft.DesignWidth * 0.55
            ? "Right"
            : averageCenterX <= draft.DesignWidth * 0.45 ? "Left" : "";
        double averageY = draft.TextElements.Average(element => element.Y);
        string vertical = averageY >= draft.DesignHeight * 0.62
            ? "Bottom"
            : averageY >= draft.DesignHeight * 0.36 ? "Center" : "Top";
        return vertical + horizontal;
    }

    private static int GetSemanticOrder(TextElementState element) => element.DynamicType switch
    {
        "GregorianDate" => 0,
        "LunarDate" => 1,
        "DayOfWeek" => 2,
        "Api" or "DataSource" => 3,
        _ => 4
    };

    internal static Size MeasureForOptimization(TextElementState element)
    {
        var sample = element.Clone();
        sample.DynamicType = null;
        sample.DataSourceId = null;
        sample.Text = element.DynamicType switch
        {
            "GregorianDate" => "2026-08-08",
            "LunarDate" => "农历 六月廿六",
            "DayOfWeek" => "星期六",
            "Api" or "DataSource" => "8888888888888888",
            _ => string.IsNullOrWhiteSpace(element.Text) ? "示例文本" : element.Text
        };
        return WallpaperLayoutEngine.MeasureElement(sample);
    }

    private async Task<WallpaperImageAnalysisResult?> TryAnalyzeBackgroundAsync(
        WallpaperState current,
        CancellationToken cancellationToken)
    {
        string path = WallpaperService.ResolveAssetPath(current.BackgroundImagePath, current.BackgroundAssetId);
        if (string.IsNullOrWhiteSpace(path)) return null;
        try { return await _imageAnalysisService.AnalyzeAsync(path, cancellationToken); }
        catch (OperationCanceledException) { throw; }
        catch (Exception ex)
        {
            AppDataPath.LogError("WallpaperLayoutOptimizationService.ImageAnalysis", ex);
            return null;
        }
    }

    private static AiTurnRequest CreateTurnRequest(
        string prompt,
        AiProviderConfig provider,
        Func<CloudSendPreview, Task<bool>>? cloudConsentCallback) => new()
    {
        UserPrompt = prompt,
        PreferredProvider = provider,
        DataSensitivity = DataSensitivity.Personal,
        DataCategories = AiDataCategory.UserPrompt | AiDataCategory.Wallpaper,
        OneTimeAllowedCategories = AiDataCategory.Wallpaper,
        CloudRequestMode = CloudRequestMode.Interactive,
        CloudConsentCallback = cloudConsentCallback,
        SystemPromptOverride = SystemPrompt,
        Temperature = 0.15,
        MaxTokens = 2500,
        EnableTools = false,
        TaskProfile = AiTaskProfile.WallpaperGeneration
    };

    private static string BuildPrompt(WallpaperState state, WallpaperImageAnalysisResult? analysis)
    {
        var payload = new
        {
            instruction = "一键优化当前桌面的全部文字元素：建立清晰层级，修正过大或过小字号，保持均匀间距并避开重叠。",
            canvas = new { width = state.DesignWidth, height = state.DesignHeight },
            backgroundAnalysis = analysis == null ? null : new
            {
                analysis.GlobalLuminance,
                analysis.GlobalContrast,
                safeZones = analysis.SafeTextZones.Select(zone => new
                {
                    zone.Name,
                    zone.SafetyScore,
                    zone.RecommendedTextColor
                })
            },
            elements = state.TextElements.Select(element => new
            {
                id = element.Id.ToString("D"),
                type = element.DynamicType ?? "Text",
                sampleText = GetSafeSampleText(element),
                element.X,
                element.Y,
                element.FontSize,
                element.FontFamily,
                element.Color,
                element.Alignment,
                element.Bold,
                element.Italic,
                element.Underline,
                element.ShadowEnabled,
                element.StrokeEnabled,
                element.BackgroundEnabled
            })
        };
        return "Optimize this existing layout. Return every exact ID once.\n" + JsonSerializer.Serialize(payload, JsonOptions);
    }

    private static string BuildRepairPrompt(string originalPrompt, string invalidResponse, string error)
    {
        string safeResponse = SecretRedactor.Redact(invalidResponse);
        if (safeResponse.Length > 8_192) safeResponse = safeResponse[..8_192];
        return $"""
            The previous response was invalid: {error}
            Correct only the JSON structure. Return the exact schema and every supplied element ID once.
            Original request:
            {originalPrompt}
            Previous response:
            {safeResponse}
            """;
    }

    private static string GetSafeSampleText(TextElementState element) => element.DynamicType switch
    {
        "GregorianDate" => "2026-08-08",
        "LunarDate" => "农历六月廿五",
        "DayOfWeek" => "星期六",
        "Api" or "DataSource" => "动态数据示例",
        _ => element.Text.Length <= 120 ? element.Text : element.Text[..120]
    };

    private static (WallpaperLayoutOptimizationPlan? Plan, string? Error) Parse(string response)
    {
        if (string.IsNullOrWhiteSpace(response)) return (null, "AI 返回内容为空。");
        string candidate = response.Trim();
        if (candidate.StartsWith("```", StringComparison.Ordinal))
        {
            int lineEnd = candidate.IndexOf('\n');
            if (lineEnd >= 0 && candidate.EndsWith("```", StringComparison.Ordinal))
                candidate = candidate[(lineEnd + 1)..^3].Trim();
        }
        candidate = ExtractFirstJsonObject(candidate) ?? candidate;
        try
        {
            var plan = JsonSerializer.Deserialize<WallpaperLayoutOptimizationPlan>(candidate, JsonOptions);
            return plan == null ? (null, "AI 返回布局为空。") : (plan, null);
        }
        catch (JsonException ex) { return (null, ex.Message); }
    }

    private static string? ExtractFirstJsonObject(string value)
    {
        int start = value.IndexOf('{');
        if (start < 0) return null;
        int depth = 0;
        bool inString = false;
        bool escaped = false;
        for (int index = start; index < value.Length; index++)
        {
            char character = value[index];
            if (inString)
            {
                if (escaped) escaped = false;
                else if (character == '\\') escaped = true;
                else if (character == '"') inString = false;
                continue;
            }
            if (character == '"') inString = true;
            else if (character == '{') depth++;
            else if (character == '}' && --depth == 0) return value[start..(index + 1)];
        }
        return null;
    }

    private static bool ApplyPatch(TextElementState element, WallpaperElementLayoutPatch patch, out string error)
    {
        error = string.Empty;
        if (!element.IsLocked && patch.X is { } x) element.X = x;
        if (!element.IsLocked && patch.Y is { } y) element.Y = y;
        if (patch.FontSize is { } size)
        {
            if (size is < 8 or > 300) { error = $"元素 {patch.Id} 字号超出 8-300。"; return false; }
            element.FontSize = size;
        }
        if (!string.IsNullOrWhiteSpace(patch.FontFamily)) element.FontFamily = InstalledFontService.ResolveFont(patch.FontFamily);
        if (!string.IsNullOrWhiteSpace(patch.Color))
        {
            if (!ColorPattern().IsMatch(patch.Color)) { error = $"元素 {patch.Id} 颜色无效。"; return false; }
            element.Color = patch.Color;
        }
        if (!string.IsNullOrWhiteSpace(patch.Alignment))
        {
            if (patch.Alignment is not ("Left" or "Center" or "Right")) { error = $"元素 {patch.Id} 对齐方式无效。"; return false; }
            element.Alignment = patch.Alignment;
        }
        if (patch.Bold is { } bold) element.Bold = bold;
        if (patch.Italic is { } italic) element.Italic = italic;
        if (patch.Underline is { } underline) element.Underline = underline;
        if (patch.ShadowEnabled is { } shadow) element.ShadowEnabled = shadow;
        if (patch.StrokeEnabled is { } stroke) element.StrokeEnabled = stroke;
        if (patch.BackgroundEnabled is { } background) element.BackgroundEnabled = background;
        return true;
    }

    private static bool ArrangeWithinCanvas(WallpaperState draft, out List<Rect> rects, out string error)
    {
        rects = new List<Rect>();
        error = string.Empty;
        double marginX = Math.Max(1, draft.DesignWidth * 0.03);
        double marginY = Math.Max(1, draft.DesignHeight * 0.03);
        foreach (TextElementState locked in draft.TextElements.Where(element => element.IsLocked))
        {
            Size size = MeasureForOptimization(locked);
            if (locked.X < 0 || locked.Y < 0 || locked.X + size.Width > draft.DesignWidth || locked.Y + size.Height > draft.DesignHeight)
            {
                error = "锁定元素超出画布，请先解锁或手动调整。";
                return false;
            }
            rects.Add(new Rect(locked.X, locked.Y, size.Width, size.Height));
        }

        foreach (var element in draft.TextElements.Where(element => !element.IsLocked))
        {
            Size size = MeasureForOptimization(element);
            while ((size.Width > draft.DesignWidth - marginX * 2 || size.Height > draft.DesignHeight - marginY * 2) && element.FontSize > 8)
            {
                element.FontSize = Math.Max(8, element.FontSize * 0.9);
                size = MeasureForOptimization(element);
            }
            double x = Math.Clamp(element.X, marginX, Math.Max(marginX, draft.DesignWidth - marginX - size.Width));
            double y = Math.Clamp(element.Y, marginY, Math.Max(marginY, draft.DesignHeight - marginY - size.Height));
            var candidate = new Rect(x, y, size.Width, size.Height);
            if (rects.Any(rect => WallpaperLayoutValidator.GetOverlapRatio(candidate, rect) > 0.2))
            {
                candidate = FindFreePosition(candidate, rects, draft.DesignWidth, draft.DesignHeight, marginX, marginY);
                if (rects.Any(rect => WallpaperLayoutValidator.GetOverlapRatio(candidate, rect) > 0.2))
                {
                    error = "无法在画布中为全部元素找到无重叠位置。";
                    return false;
                }
            }
            element.X = candidate.X;
            element.Y = candidate.Y;
            rects.Add(candidate);
        }
        return true;
    }

    private static Rect FindFreePosition(
        Rect original,
        IReadOnlyList<Rect> existing,
        double width,
        double height,
        double marginX,
        double marginY)
    {
        double stepX = Math.Max(24, width * 0.04);
        double stepY = Math.Max(18, height * 0.04);
        for (int radius = 1; radius <= 20; radius++)
        {
            foreach (int dx in Enumerable.Range(-radius, radius * 2 + 1))
            foreach (int dy in new[] { -radius, radius })
            {
                var candidate = ClampRect(original.X + dx * stepX, original.Y + dy * stepY, original.Size, width, height, marginX, marginY);
                if (!existing.Any(rect => WallpaperLayoutValidator.GetOverlapRatio(candidate, rect) > 0.2)) return candidate;
            }
            foreach (int dy in Enumerable.Range(-radius + 1, Math.Max(1, radius * 2 - 1)))
            foreach (int dx in new[] { -radius, radius })
            {
                var candidate = ClampRect(original.X + dx * stepX, original.Y + dy * stepY, original.Size, width, height, marginX, marginY);
                if (!existing.Any(rect => WallpaperLayoutValidator.GetOverlapRatio(candidate, rect) > 0.2)) return candidate;
            }
        }
        return original;
    }

    private static Rect ClampRect(double x, double y, Size size, double width, double height, double marginX, double marginY) => new(
        Math.Clamp(x, marginX, Math.Max(marginX, width - marginX - size.Width)),
        Math.Clamp(y, marginY, Math.Max(marginY, height - marginY - size.Height)),
        size.Width,
        size.Height);

    private static WallpaperLayoutOptimizationResult CreateFallback(
        WallpaperState current,
        WallpaperImageAnalysisResult? analysis,
        string aiError,
        int requestCount)
    {
        AppDataPath.LogError("WallpaperLayoutOptimizationService.AiFallback", new InvalidOperationException(aiError));
        return new WallpaperLayoutOptimizationResult
        {
            Draft = CreateDeterministicLayout(current, analysis),
            Summary = "AI 返回未通过布局校验，已自动使用本地安全排版完成优化。",
            AiError = aiError,
            UsedLocalFallback = true,
            ModelRequestCount = requestCount
        };
    }

    private static WallpaperState DeepClone(WallpaperState state) =>
        JsonSerializer.Deserialize<WallpaperState>(JsonSerializer.Serialize(state))!;

    [GeneratedRegex("^#[0-9A-Fa-f]{6}([0-9A-Fa-f]{2})?$")]
    private static partial Regex ColorPattern();
}
