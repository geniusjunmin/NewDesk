using System.Text.Json;
using System.Text.RegularExpressions;
using NewDesk.Models.Ai.Configuration;

namespace NewDesk.Services.Ai.Configuration;

public sealed class AiConfigurationValidationResult
{
    public bool IsValid => Errors.Count == 0;
    public List<string> Errors { get; } = new();
    public List<string> Warnings { get; } = new();
}

public sealed class AiConfigurationPlanValidator
{
    private static readonly HashSet<int> AllowedAutoLockMinutes = [0, 5, 15, 30, 60];
    private static readonly HashSet<string> AllowedElementTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        "Text", "GregorianDate", "LunarDate", "DayOfWeek", "DataSource"
    };
    private static readonly Regex ColorPattern = new("^#(?:[0-9A-Fa-f]{6}|[0-9A-Fa-f]{8})$", RegexOptions.Compiled);
    private static readonly Regex LocalPathPattern = new(@"(?:[A-Za-z]:\\|\\\\|/(?:home|Users)/)", RegexOptions.Compiled | RegexOptions.IgnoreCase);

    public AiConfigurationValidationResult Validate(
        AiConfigurationPlan plan,
        AiConfigurationSnapshot snapshot,
        AiSetupMode mode)
    {
        var result = new AiConfigurationValidationResult();
        if (plan.Version != 1) result.Errors.Add("不支持的配置方案版本。");
        if (string.IsNullOrWhiteSpace(plan.Title)) result.Errors.Add("配置方案缺少标题。");
        if (plan.NeedsClarification && plan.Questions.Count == 0) result.Errors.Add("方案要求澄清，但没有提供问题。");

        ValidateSettings(plan.Settings, mode, result);
        ValidateDynamicData(plan, snapshot, result);
        ValidateWallpaper(plan.Wallpaper, snapshot, plan.DynamicDataDrafts, result);
        ValidateForbiddenContent(plan, result);
        return result;
    }

    private static void ValidateSettings(
        AppSettingsPatch patch,
        AiSetupMode mode,
        AiConfigurationValidationResult result)
    {
        if (patch.AutoLockMinutes is int autoLock && !AllowedAutoLockMinutes.Contains(autoLock))
            result.Errors.Add("AutoLockMinutes 只能是 0、5、15、30 或 60。");
        if (patch.WallpaperRotationIntervalMinutes is int interval && interval < 5)
            result.Errors.Add("壁纸轮换间隔不能小于 5 分钟。");
        if (patch.AutoClearClipboardSeconds is int clearSeconds && clearSeconds is < 5 or > 3600)
            result.Errors.Add("剪贴板自动清理时间必须在 5 到 3600 秒之间。");

        if (mode == AiSetupMode.WallpaperOnly)
        {
            bool changesNonWallpaperSetting =
                patch.Theme != null || patch.StartupBehavior != null || patch.CloseBehavior != null ||
                patch.AutoLockMinutes != null || patch.LockOnWindowsLock != null || patch.EnablePasswords != null || patch.EnableReminders != null ||
                patch.EnableNotifications != null || patch.EnableAiAssistant != null || patch.WindowsAutoStart != null ||
                patch.AutoClearClipboard != null || patch.AutoClearClipboardSeconds != null ||
                patch.MainWindowHotkey != null || patch.AiQuickHotkey != null || patch.CommandPaletteHotkey != null ||
                patch.ClipboardAiHotkey != null || patch.AiNetworkMode != null || patch.AllowAiClipboard != null ||
                patch.AllowAiReminderContext != null || patch.AllowAiWallpaperContext != null ||
                patch.AllowAiDynamicDataContext != null || patch.AllowAiSystemInfo != null ||
                patch.AllowAiPasswordMetadata != null || patch.AllowAiLogAnalysis != null ||
                patch.AllowBackgroundCloudRequests != null;
            if (changesNonWallpaperSetting)
                result.Errors.Add("WallpaperOnly 模式不能修改非壁纸设置。");
        }
    }

    private static void ValidateDynamicData(
        AiConfigurationPlan plan,
        AiConfigurationSnapshot snapshot,
        AiConfigurationValidationResult result)
    {
        var existingIds = snapshot.DynamicDataSources.Select(source => source.Id).ToHashSet(StringComparer.Ordinal);
        var draftRefs = new HashSet<string>(StringComparer.Ordinal);
        var providers = snapshot.Providers.ToDictionary(provider => provider.ProviderId, StringComparer.Ordinal);

        foreach (var draft in plan.DynamicDataDrafts)
        {
            if (string.IsNullOrWhiteSpace(draft.DraftRef))
            {
                result.Errors.Add("DynamicData DraftRef 不能为空。");
            }
            else
            {
                if (!draftRefs.Add(draft.DraftRef))
                    result.Errors.Add($"DynamicData DraftRef 重复：{draft.DraftRef}");
                if (existingIds.Contains(draft.DraftRef))
                    result.Errors.Add($"DynamicData DraftRef 不能覆盖已有数据源 ID：{draft.DraftRef}");
            }

            switch (draft.Kind)
            {
                case DynamicDataDraftKind.Existing:
                    if (string.IsNullOrWhiteSpace(draft.ExistingDataSourceId) || !existingIds.Contains(draft.ExistingDataSourceId))
                        result.Errors.Add($"动态数据源不存在：{draft.ExistingDataSourceId}");
                    break;
                case DynamicDataDraftKind.WeatherPreset:
                    if (!string.Equals(draft.Preset, "Weather", StringComparison.OrdinalIgnoreCase) || string.IsNullOrWhiteSpace(draft.City))
                        result.Errors.Add("天气草稿必须使用 Weather 预设并提供城市。");
                    break;
                case DynamicDataDraftKind.AiText:
                    if (string.IsNullOrWhiteSpace(draft.ProviderId) || !providers.TryGetValue(draft.ProviderId, out var provider))
                    {
                        result.Errors.Add($"AI Text Provider 不存在：{draft.ProviderId}");
                        break;
                    }
                    if (!string.IsNullOrWhiteSpace(draft.ModelId) && !string.Equals(draft.ModelId, provider.SelectedModel, StringComparison.Ordinal))
                        result.Errors.Add($"AI Text Model 不存在：{draft.ModelId}");
                    if (string.IsNullOrWhiteSpace(draft.AiPrompt)) result.Errors.Add("AI Text 草稿缺少 Prompt。");
                    break;
                default:
                    result.Errors.Add("未知 DynamicData 草稿类型。");
                    break;
            }
        }
    }

    private static void ValidateWallpaper(
        WallpaperDesignPlan? wallpaper,
        AiConfigurationSnapshot snapshot,
        IReadOnlyCollection<DynamicDataDraft> drafts,
        AiConfigurationValidationResult result)
    {
        if (wallpaper == null) return;
        if (wallpaper.Elements.Count > 12) result.Errors.Add("壁纸元素不能超过 12 个。");
        if (!ColorPattern.IsMatch(wallpaper.Background.Color1) || !ColorPattern.IsMatch(wallpaper.Background.Color2))
            result.Errors.Add("壁纸背景颜色格式无效。");

        var existingIds = snapshot.DynamicDataSources.Select(source => source.Id).ToHashSet(StringComparer.Ordinal);
        var draftRefCounts = drafts
            .Where(draft => !string.IsNullOrWhiteSpace(draft.DraftRef))
            .GroupBy(draft => draft.DraftRef!, StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => group.Count(), StringComparer.Ordinal);

        foreach (var element in wallpaper.Elements)
        {
            if (!AllowedElementTypes.Contains(element.ElementType)) result.Errors.Add($"未知壁纸元素类型：{element.ElementType}");
            if (element.FontSize is < 8 or > 300) result.Errors.Add($"壁纸元素字体大小超出范围：{element.FontSize}");
            if (!ColorPattern.IsMatch(element.Color)) result.Errors.Add($"壁纸元素颜色格式无效：{element.Color}");
            if (element.OffsetXPercent is < -25 or > 25 || element.OffsetYPercent is < -25 or > 25)
                result.Errors.Add("壁纸元素偏移比例超出安全范围。");

            bool isDataSource = string.Equals(element.ElementType, "DataSource", StringComparison.OrdinalIgnoreCase);
            if (isDataSource && string.IsNullOrWhiteSpace(element.DataSourceRef))
            {
                result.Errors.Add("DataSource 壁纸元素必须提供 DataSourceRef。");
                continue;
            }
            if (!isDataSource && !string.IsNullOrWhiteSpace(element.DataSourceRef))
            {
                result.Errors.Add($"非 DataSource 壁纸元素不能引用动态数据：{element.DataSourceRef}");
                continue;
            }
            if (string.IsNullOrWhiteSpace(element.DataSourceRef)) continue;

            int resolutionCount = (existingIds.Contains(element.DataSourceRef) ? 1 : 0) +
                                  (draftRefCounts.TryGetValue(element.DataSourceRef, out int count) ? count : 0);
            if (resolutionCount == 0)
                result.Errors.Add($"壁纸引用了不存在的 DynamicDataSource：{element.DataSourceRef}");
            else if (resolutionCount > 1)
                result.Errors.Add($"壁纸动态数据引用存在歧义：{element.DataSourceRef}");
        }
    }

    private static void ValidateForbiddenContent(AiConfigurationPlan plan, AiConfigurationValidationResult result)
    {
        string json = JsonSerializer.Serialize(plan);
        if (LocalPathPattern.IsMatch(json)) result.Errors.Add("配置方案不能包含本地文件路径。");
        if (json.Contains("secret://", StringComparison.OrdinalIgnoreCase)) result.Errors.Add("配置方案不能包含 Secret 引用。");
    }
}
