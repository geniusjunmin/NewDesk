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
                if (snapshot.Display.PrimaryWidth > 0 && snapshot.Display.PrimaryHeight > 0)
                {
                    resolvedPlan.DesignWidth = snapshot.Display.PrimaryWidth;
                    resolvedPlan.DesignHeight = snapshot.Display.PrimaryHeight;
                }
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
                var representativeValues = BuildRepresentativeValues(
                    candidate.DynamicDataSources,
                    plan.DynamicDataDrafts,
                    materialized.ReferenceMap);
                WallpaperImageAnalysisResult? imageAnalysis = null;
                string imagePath = resolvedPlan.PendingLocalBackgroundPath
                    ?? WallpaperService.ResolveAssetPath(baseWallpaper?.BackgroundImagePath, baseWallpaper?.BackgroundAssetId);
                if (!string.IsNullOrWhiteSpace(imagePath))
                {
                    try
                    {
                        imageAnalysis = new WallpaperImageAnalysisService().AnalyzeForTarget(
                            imagePath,
                            resolvedPlan.DesignWidth,
                            resolvedPlan.DesignHeight);
                    }
                    catch (Exception ex)
                    {
                        warnings.Add($"无法分析壁纸可见裁剪区域：{ex.Message}");
                    }
                }
                WallpaperLayoutResult layout = WallpaperLayoutEngine.CreateDraft(
                    resolvedPlan,
                    baseWallpaper,
                    imageAnalysis,
                    candidate.DynamicDataSources.Select(source => source.Id).ToList(),
                    representativeValues);
                if (!layout.IsValid)
                {
                    return new AiConfigurationPreparationResult
                    {
                        Error = $"壁纸布局验证失败：{string.Join("；", layout.Errors)}"
                    };
                }
                warnings.AddRange(layout.Warnings);

                preparedWallpaper = Clone(layout.Draft);
                DeriveWallpaperRefresh(preparedWallpaper, candidate.DynamicDataSources, snapshot, warnings);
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
                    PreparedWallpaperFingerprint = preparedWallpaper == null ? null : WallpaperDesignFingerprint.Compute(preparedWallpaper),
                    Warnings = warnings,
                    StateFingerprint = AiConfigurationStateFingerprint.Compute(original),
                    PendingLocalBackgroundPath = plan.Wallpaper?.PendingLocalBackgroundPath
                }
            };
        }
        catch (Exception ex)
        {
            return new AiConfigurationPreparationResult { Error = $"无法准备配置方案：{ex.Message}" };
        }
    }

    public AiConfigurationPreparationResult PrepareExactWallpaper(
        WallpaperState wallpaper,
        AiConfigurationState currentState,
        AiSetupMode mode,
        string? pendingLocalBackgroundPath = null)
    {
        if (string.IsNullOrWhiteSpace(wallpaper.Name) || wallpaper.DesignWidth <= 0 || wallpaper.DesignHeight <= 0)
            return new AiConfigurationPreparationResult { Error = "壁纸候选缺少有效名称或设计尺寸。" };

        AiConfigurationState original = AiConfigurationStateCloner.Clone(currentState);
        AiConfigurationState candidate = AiConfigurationStateCloner.Clone(original);
        WallpaperState exact = Clone(wallpaper);
        if (!string.IsNullOrWhiteSpace(pendingLocalBackgroundPath))
        {
            exact.BackgroundImagePath = pendingLocalBackgroundPath;
            exact.BackgroundAssetId = null;
        }

        int index = candidate.Wallpapers.FindIndex(item =>
            string.Equals(item.Name, exact.Name, StringComparison.Ordinal));
        if (index >= 0) candidate.Wallpapers[index] = Clone(exact);
        else candidate.Wallpapers.Add(Clone(exact));
        candidate.Settings.EnableWallpaper = true;
        candidate.Settings.CurrentWallpaperName = exact.Name;

        var plan = new AiConfigurationPlan
        {
            Title = "AI 壁纸设计",
            Summary = "应用已预览的精确壁纸候选。"
        };
        var diff = new List<ConfigurationDiffItem>
        {
            new()
            {
                ComponentType = ConfigurationComponentType.Wallpaper,
                ComponentId = "wallpaper",
                PropertyName = "wallpaper",
                DisplayName = "AI 桌面设计",
                CurrentValue = original.Settings.CurrentWallpaperName ?? "未启用",
                RecommendedValue = exact.Name,
                Reason = "应用已预览的精确壁纸布局。",
                RiskLevel = ConfigurationRiskLevel.Low,
                IsSelected = true
            }
        };
        return new AiConfigurationPreparationResult
        {
            Prepared = new PreparedAiConfiguration
            {
                Plan = plan,
                Mode = mode,
                OriginalState = original,
                CandidateState = candidate,
                Diff = diff,
                DynamicDataReferenceMap = new Dictionary<string, string>(StringComparer.Ordinal),
                PreparedWallpaper = exact,
                PreparedWallpaperFingerprint = WallpaperDesignFingerprint.Compute(exact),
                PendingLocalBackgroundPath = pendingLocalBackgroundPath,
                StateFingerprint = AiConfigurationStateFingerprint.Compute(original)
            }
        };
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

    private static IReadOnlyDictionary<string, string> BuildRepresentativeValues(
        IEnumerable<DynamicDataSource> sources,
        IEnumerable<DynamicDataDraft> drafts,
        IReadOnlyDictionary<string, string> referenceMap)
    {
        var values = sources
            .Where(source => !string.IsNullOrWhiteSpace(source.Id))
            .ToDictionary(
                source => source.Id,
                source => !string.IsNullOrWhiteSpace(source.LastCachedValue)
                    ? source.LastCachedValue!
                    : string.IsNullOrWhiteSpace(source.Name) ? "动态数据：123,456" : $"{source.Name}：123,456",
                StringComparer.Ordinal);
        foreach (DynamicDataDraft draft in drafts)
        {
            if (string.IsNullOrWhiteSpace(draft.DraftRef) ||
                !referenceMap.TryGetValue(draft.DraftRef, out string? actualId)) continue;
            values[actualId] = draft.Kind switch
            {
                DynamicDataDraftKind.WeatherPreset => $"{draft.City ?? "London"}：18°C",
                DynamicDataDraftKind.AiText => "今天专注完成最重要的一件事",
                _ => values.GetValueOrDefault(actualId, "动态数据：123,456")
            };
        }
        return values;
    }

    private static void DeriveWallpaperRefresh(
        WallpaperState wallpaper,
        IReadOnlyCollection<DynamicDataSource> sources,
        AiConfigurationSnapshot snapshot,
        ICollection<string> warnings)
    {
        if (wallpaper.RefreshIntervalMinutes > 0) return;
        HashSet<string> boundIds = wallpaper.TextElements
            .Where(element => !string.IsNullOrWhiteSpace(element.DataSourceId))
            .Select(element => element.DataSourceId!)
            .ToHashSet(StringComparer.Ordinal);
        var intervals = new List<int>();
        foreach (DynamicDataSource source in sources.Where(source =>
                     boundIds.Contains(source.Id) && source.RefreshIntervalMinutes > 0))
        {
            bool isCloudAi = source.Type == DynamicDataSourceType.AiText &&
                             snapshot.Providers.FirstOrDefault(provider =>
                                 string.Equals(provider.ProviderId, source.AiProviderId, StringComparison.Ordinal))?.IsLocal != true;
            if (isCloudAi && !source.AllowBackgroundCloudRequests)
            {
                warnings.Add($"动态数据“{source.Name}”需要后台 Cloud AI 授权，未自动启用壁纸刷新。");
                continue;
            }
            intervals.Add(source.RefreshIntervalMinutes);
        }
        if (intervals.Count > 0) wallpaper.RefreshIntervalMinutes = intervals.Min();
    }

    private static WallpaperDesignPlan CloneWallpaperPlan(WallpaperDesignPlan plan)
    {
        string json = JsonSerializer.Serialize(plan, AiStructuredPlanParser.StrictOptions);
        WallpaperDesignPlan clone = JsonSerializer.Deserialize<WallpaperDesignPlan>(json, AiStructuredPlanParser.StrictOptions)
            ?? throw new InvalidOperationException("无法复制壁纸设计方案。");
        clone.PendingLocalBackgroundPath = plan.PendingLocalBackgroundPath;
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
