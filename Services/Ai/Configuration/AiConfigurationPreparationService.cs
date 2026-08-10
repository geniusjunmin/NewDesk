using System.Text.Json;
using NewDesk.Models;
using NewDesk.Models.Ai;
using NewDesk.Models.Ai.Configuration;

namespace NewDesk.Services.Ai.Configuration;

public sealed class AiConfigurationPreparationService
{
    private readonly AiConfigurationPlanValidator _validator;

    public AiConfigurationPreparationService(AiConfigurationPlanValidator? validator = null)
    {
        _validator = validator ?? new AiConfigurationPlanValidator();
    }

    public AiConfigurationPreparationResult Prepare(
        AiConfigurationPlan plan,
        AiConfigurationState currentState,
        AiSetupMode mode,
        IEnumerable<AiProviderConfig>? providers = null)
    {
        try
        {
            List<AiProviderConfig> providerList = (providers ?? AiProviderRegistry.GetAllProviders()).ToList();
            AiConfigurationState original = AiConfigurationStateCloner.Clone(currentState);
            AiConfigurationSnapshot snapshot = AiConfigurationSnapshotBuilder.Build(
                original.Settings,
                original.Wallpapers,
                original.DynamicDataSources,
                providerList);
            AiConfigurationValidationResult validation = _validator.Validate(plan, snapshot, mode);
            if (!validation.IsValid)
            {
                return new AiConfigurationPreparationResult
                {
                    Error = $"配置方案验证失败：{string.Join("；", validation.Errors)}"
                };
            }

            IReadOnlyList<ConfigurationDiffItem> diff = ConfigurationDiffService.Create(
                original.Settings,
                original.WindowsAutoStart,
                plan,
                snapshot);
            AiConfigurationState candidate = AiConfigurationStateCloner.Clone(original);
            ApplyAllPermittedSettings(candidate, plan.Settings, diff);

            DynamicDataMaterializationResult materialized = DynamicDataDraftMaterializer.Materialize(
                plan.DynamicDataDrafts,
                providerList);
            foreach (DynamicDataSource source in materialized.Sources)
                candidate.DynamicDataSources.Add(Clone(source));
            if (materialized.Sources.Count > 0) candidate.Settings.EnableDynamicInfo = true;

            WallpaperState? preparedWallpaper = null;
            var warnings = new List<string>(plan.Warnings);
            warnings.AddRange(validation.Warnings);
            if (plan.Wallpaper != null)
            {
                WallpaperDesignPlan resolvedPlan = CloneWallpaperPlan(plan.Wallpaper);
                foreach (WallpaperElementPlan element in resolvedPlan.Elements)
                {
                    if (!string.IsNullOrWhiteSpace(element.DataSourceRef) &&
                        materialized.ReferenceMap.TryGetValue(element.DataSourceRef, out string? actualId))
                    {
                        element.DataSourceRef = actualId;
                    }
                }

                WallpaperState? baseWallpaper = candidate.Wallpapers.FirstOrDefault(wallpaper =>
                        string.Equals(wallpaper.Name, candidate.Settings.CurrentWallpaperName, StringComparison.Ordinal))
                    ?? candidate.Wallpapers.FirstOrDefault(wallpaper =>
                        string.Equals(wallpaper.Name, resolvedPlan.Name, StringComparison.Ordinal));
                WallpaperLayoutResult layout = WallpaperLayoutEngine.CreateDraft(
                    resolvedPlan,
                    baseWallpaper,
                    dataSourceIds: candidate.DynamicDataSources.Select(source => source.Id).ToList());
                if (!layout.IsValid)
                {
                    return new AiConfigurationPreparationResult
                    {
                        Error = $"壁纸布局验证失败：{string.Join("；", layout.Errors)}"
                    };
                }

                preparedWallpaper = Clone(layout.Draft);
                int existingIndex = candidate.Wallpapers.FindIndex(wallpaper =>
                    string.Equals(wallpaper.Name, preparedWallpaper.Name, StringComparison.Ordinal));
                if (existingIndex >= 0) candidate.Wallpapers[existingIndex] = Clone(preparedWallpaper);
                else candidate.Wallpapers.Add(Clone(preparedWallpaper));
                candidate.Settings.EnableWallpaper = true;
                candidate.Settings.CurrentWallpaperName = preparedWallpaper.Name;
            }

            return new AiConfigurationPreparationResult
            {
                Prepared = new PreparedAiConfiguration
                {
                    Plan = plan,
                    Mode = mode,
                    OriginalState = original,
                    CandidateState = candidate,
                    Diff = diff,
                    DynamicDataReferenceMap = new Dictionary<string, string>(materialized.ReferenceMap, StringComparer.Ordinal),
                    PreparedWallpaper = preparedWallpaper,
                    Warnings = warnings,
                    StateFingerprint = AiConfigurationStateFingerprint.Compute(original)
                }
            };
        }
        catch (Exception ex)
        {
            return new AiConfigurationPreparationResult { Error = $"无法准备配置方案：{ex.Message}" };
        }
    }

    private static void ApplyAllPermittedSettings(
        AiConfigurationState candidate,
        AppSettingsPatch patch,
        IReadOnlyList<ConfigurationDiffItem> diff)
    {
        foreach (ConfigurationDiffItem item in diff.Where(item =>
                     item.ComponentType == ConfigurationComponentType.Setting &&
                     item.RiskLevel != ConfigurationRiskLevel.Forbidden))
        {
            object? value = typeof(AppSettingsPatch).GetProperty(item.PropertyName)?.GetValue(patch);
            if (value == null) continue;
            if (item.PropertyName == nameof(AppSettingsPatch.WindowsAutoStart))
            {
                candidate.WindowsAutoStart = (bool)value;
                continue;
            }

            var targetProperty = typeof(AppSettings).GetProperty(item.PropertyName);
            if (targetProperty?.CanWrite == true) targetProperty.SetValue(candidate.Settings, CloneObject(value));
        }
    }

    private static WallpaperDesignPlan CloneWallpaperPlan(WallpaperDesignPlan plan)
    {
        string json = JsonSerializer.Serialize(plan, AiStructuredPlanParser.StrictOptions);
        WallpaperDesignPlan clone = JsonSerializer.Deserialize<WallpaperDesignPlan>(json, AiStructuredPlanParser.StrictOptions)
            ?? throw new InvalidOperationException("无法复制壁纸设计方案。");
        clone.LocalBackgroundImagePath = plan.LocalBackgroundImagePath;
        return clone;
    }

    private static object CloneObject(object value)
    {
        Type type = value.GetType();
        if (type.IsValueType || value is string) return value;
        string json = JsonSerializer.Serialize(value, type);
        return JsonSerializer.Deserialize(json, type) ?? value;
    }

    private static T Clone<T>(T value)
    {
        string json = JsonSerializer.Serialize(value);
        return JsonSerializer.Deserialize<T>(json)
            ?? throw new InvalidOperationException($"无法复制 {typeof(T).Name}。");
    }
}
