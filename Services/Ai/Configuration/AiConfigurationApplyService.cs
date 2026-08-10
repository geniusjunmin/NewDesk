using System.IO;
using System.Text.Json;
using System.Windows;
using NewDesk.Models;
using NewDesk.Models.Ai.Configuration;

namespace NewDesk.Services.Ai.Configuration;

public sealed class AiConfigurationApplyOptions
{
    public bool UserApproved { get; set; }
    public bool ApplyOnlyLowRisk { get; set; }
    public bool PrivacyChangesApproved { get; set; }
    public HashSet<string>? SelectedProperties { get; set; }
    public HashSet<string>? SelectedComponents { get; set; }
}

public sealed class AiConfigurationApplyResult
{
    public bool IsSuccess { get; init; }
    public bool Applied { get; init; }
    public bool RolledBack { get; init; }
    public string Message { get; init; } = string.Empty;
    public IReadOnlyList<string> SkippedHighRiskProperties { get; init; } = [];
}

public interface IAiConfigurationBackend
{
    AiConfigurationState CaptureState();
    Task ApplyStateAsync(AiConfigurationState state, CancellationToken cancellationToken);
}

public sealed class DefaultAiConfigurationBackend : IAiConfigurationBackend
{
    public AiConfigurationState CaptureState()
    {
        return new AiConfigurationState
        {
            Settings = SettingsService.LoadSettings(),
            Wallpapers = WallpaperService.LoadWallpapers(),
            DynamicDataSources = DynamicDataService.LoadSources(),
            WindowsAutoStart = WindowsStartupService.IsEnabled()
        };
    }

    public async Task ApplyStateAsync(AiConfigurationState state, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        SettingsService.SaveSettings(state.Settings);
        ThemeManager.ApplyTheme(state.Settings.Theme);

        if (Application.Current?.MainWindow is MainWindow mainWindow)
        {
            var hotkeyResult = mainWindow.TryApplyHotkeyConfiguration(state.Settings);
            if (!hotkeyResult.Success) throw new InvalidOperationException(hotkeyResult.ErrorMessage);
        }

        WindowsStartupService.SetEnabled(state.WindowsAutoStart);
        var wallpaperSave = WallpaperService.SaveWallpapers(state.Wallpapers);
        if (!wallpaperSave.IsSuccess) throw wallpaperSave.Exception ?? new IOException(wallpaperSave.Message);
        var dynamicSave = DynamicDataService.SaveSources(state.DynamicDataSources);
        if (!dynamicSave.IsSuccess) throw dynamicSave.Exception ?? new IOException(dynamicSave.Message);

        cancellationToken.ThrowIfCancellationRequested();
        await RefreshWallpaperRuntimeAsync(state, cancellationToken);
    }

    private static async Task RefreshWallpaperRuntimeAsync(
        AiConfigurationState state,
        CancellationToken cancellationToken)
    {
        WallpaperService.StopRotation();
        WallpaperService.StopAutoRefresh();
        if (!state.Settings.EnableWallpaper) return;

        if (state.Settings.IsWallpaperRotationEnabled)
        {
            WallpaperService.StartRotation(
                state.Wallpapers,
                state.Settings.WallpaperRotationIntervalMinutes,
                state.Settings.WallpaperRotationMode);
            return;
        }

        WallpaperState? current = state.Wallpapers.FirstOrDefault(wallpaper =>
            string.Equals(wallpaper.Name, state.Settings.CurrentWallpaperName, StringComparison.Ordinal));
        if (current == null) return;
        cancellationToken.ThrowIfCancellationRequested();
        var applyResult = await WallpaperService.GenerateAndSetWallpaperAsync(current);
        if (!applyResult.IsSuccess) throw applyResult.Exception ?? new InvalidOperationException(applyResult.Message);
        WallpaperService.StartAutoRefresh(current);
    }
}

public sealed class AiConfigurationApplyService
{
    private readonly IAiConfigurationBackend _backend;
    private readonly AiConfigurationCheckpointService _checkpointService;
    private readonly AiConfigurationPlanValidator _validator;

    public AiConfigurationApplyService(
        IAiConfigurationBackend? backend = null,
        AiConfigurationCheckpointService? checkpointService = null,
        AiConfigurationPlanValidator? validator = null)
    {
        _backend = backend ?? new DefaultAiConfigurationBackend();
        _checkpointService = checkpointService ?? new AiConfigurationCheckpointService();
        _validator = validator ?? new AiConfigurationPlanValidator();
    }

    public async Task<AiConfigurationApplyResult> ApplyAsync(
        AiConfigurationPlan plan,
        AiSetupMode mode,
        AiConfigurationApplyOptions options,
        CancellationToken cancellationToken = default)
    {
        if (mode == AiSetupMode.SuggestOnly)
            return SuccessWithoutApply("建议模式不会修改任何设置。");
        if (!options.UserApproved)
            return SuccessWithoutApply("用户取消，未修改任何设置。");

        AiConfigurationState before = _backend.CaptureState();
        AiConfigurationPreparationResult preparation = new AiConfigurationPreparationService(_validator).Prepare(
            plan,
            before,
            mode,
            AiProviderRegistry.GetAllProviders());
        if (!preparation.IsSuccess || preparation.Prepared == null)
            return new AiConfigurationApplyResult { Message = preparation.Error };

        return await ApplyPreparedAsync(preparation.Prepared, options, cancellationToken);
    }

    public async Task<AiConfigurationApplyResult> ApplyPreparedAsync(
        PreparedAiConfiguration prepared,
        AiConfigurationApplyOptions options,
        CancellationToken cancellationToken = default)
    {
        if (prepared.Mode == AiSetupMode.SuggestOnly)
            return SuccessWithoutApply("建议模式不会修改任何设置。");
        if (!options.UserApproved)
            return SuccessWithoutApply("用户取消，未修改任何设置。");

        AiConfigurationState current = _backend.CaptureState();
        string currentFingerprint = AiConfigurationStateFingerprint.Compute(current);
        if (!string.Equals(currentFingerprint, prepared.StateFingerprint, StringComparison.Ordinal))
        {
            return new AiConfigurationApplyResult
            {
                Message = "NewDesk 设置在 AI 方案生成后发生了变化。请重新生成方案。"
            };
        }

        HashSet<string> requested = GetRequestedSelection(prepared, options);
        List<ConfigurationDiffItem> selectedItems = prepared.Diff
            .Where(item => requested.Contains(item.SelectionKey))
            .Where(item => item.RiskLevel != ConfigurationRiskLevel.Forbidden)
            .Where(item => !options.ApplyOnlyLowRisk || item.RiskLevel == ConfigurationRiskLevel.Low)
            .Where(item => item.RiskLevel != ConfigurationRiskLevel.High || options.PrivacyChangesApproved)
            .ToList();
        List<string> skippedHighRisk = prepared.Diff
            .Where(item => item.RiskLevel == ConfigurationRiskLevel.High && !selectedItems.Contains(item))
            .Select(item => item.ComponentId ?? item.PropertyName)
            .ToList();

        ConfigurationDiffItem? wallpaperItem = prepared.Diff.FirstOrDefault(item =>
            item.ComponentType == ConfigurationComponentType.Wallpaper);
        bool wallpaperSelected = wallpaperItem != null && selectedItems.Contains(wallpaperItem);
        HashSet<string> selectedDynamicRefs = selectedItems
            .Where(item => item.ComponentType == ConfigurationComponentType.DynamicData)
            .Select(item => item.ComponentId!)
            .ToHashSet(StringComparer.Ordinal);
        string? dependencyError = ValidateWallpaperDependencies(prepared, wallpaperSelected, selectedDynamicRefs);
        if (dependencyError != null)
        {
            return new AiConfigurationApplyResult
            {
                Message = dependencyError,
                SkippedHighRiskProperties = skippedHighRisk
            };
        }

        AiConfigurationState candidate = BuildSelectedCandidate(
            current,
            prepared,
            selectedItems,
            wallpaperSelected,
            selectedDynamicRefs);
        if (AiConfigurationStateFingerprint.Compute(candidate) == currentFingerprint)
        {
            return new AiConfigurationApplyResult
            {
                IsSuccess = true,
                Message = "没有选中可应用的配置变更。",
                SkippedHighRiskProperties = skippedHighRisk
            };
        }

        string checkpointPath;
        try
        {
            checkpointPath = _checkpointService.CreateCheckpoint(current);
        }
        catch (Exception ex)
        {
            return new AiConfigurationApplyResult { Message = $"无法创建撤销检查点：{ex.Message}" };
        }

        string? createdAssetId = null;
        if (wallpaperSelected && !string.IsNullOrWhiteSpace(prepared.PendingLocalBackgroundPath))
        {
            OperationResult<string> assetResult = WallpaperService.SaveWallpaperAsset(prepared.PendingLocalBackgroundPath);
            if (!assetResult.IsSuccess || string.IsNullOrWhiteSpace(assetResult.Value))
                return new AiConfigurationApplyResult { Message = assetResult.Message };
            createdAssetId = assetResult.Value;
            WallpaperState? selectedWallpaper = candidate.Wallpapers.FirstOrDefault(wallpaper =>
                string.Equals(wallpaper.Name, prepared.PreparedWallpaper?.Name, StringComparison.Ordinal));
            if (selectedWallpaper == null)
            {
                WallpaperService.DeleteWallpaperAsset(createdAssetId);
                return new AiConfigurationApplyResult { Message = "无法在候选状态中找到待提交的壁纸。" };
            }
            selectedWallpaper.BackgroundAssetId = createdAssetId;
            selectedWallpaper.BackgroundImagePath = null;
        }

        try
        {
            await _backend.ApplyStateAsync(candidate, cancellationToken);
            if (wallpaperSelected && prepared.PreparedWallpaper != null &&
                !string.IsNullOrWhiteSpace(prepared.PreparedWallpaperFingerprint))
            {
                AiConfigurationState persisted = _backend.CaptureState();
                WallpaperState? appliedWallpaper = persisted.Wallpapers.FirstOrDefault(wallpaper =>
                    string.Equals(wallpaper.Name, prepared.PreparedWallpaper.Name, StringComparison.Ordinal));
                if (appliedWallpaper == null ||
                    !string.Equals(
                        WallpaperDesignFingerprint.Compute(appliedWallpaper),
                        prepared.PreparedWallpaperFingerprint,
                        StringComparison.Ordinal))
                {
                    throw new InvalidOperationException("持久化壁纸与用户预览的设计不一致。");
                }
            }
            return new AiConfigurationApplyResult
            {
                IsSuccess = true,
                Applied = true,
                Message = $"配置已应用，可使用检查点撤销：{Path.GetFileName(checkpointPath)}",
                SkippedHighRiskProperties = skippedHighRisk
            };
        }
        catch (Exception applyException)
        {
            if (!string.IsNullOrWhiteSpace(createdAssetId))
            {
                OperationResult cleanup = WallpaperService.DeleteWallpaperAsset(createdAssetId);
                if (!cleanup.IsSuccess)
                    AppDataPath.LogError("AiConfigurationApplyService.AssetRollback", cleanup.Exception ?? new IOException(cleanup.Message));
            }
            try
            {
                await _backend.ApplyStateAsync(current, CancellationToken.None);
                return new AiConfigurationApplyResult
                {
                    RolledBack = true,
                    Message = $"应用失败，已恢复原配置：{applyException.Message}",
                    SkippedHighRiskProperties = skippedHighRisk
                };
            }
            catch (Exception rollbackException)
            {
                AppDataPath.LogError("AiConfigurationApplyService.Rollback", rollbackException);
                return new AiConfigurationApplyResult
                {
                    Message = $"应用失败且回滚失败：{applyException.Message}；{rollbackException.Message}",
                    SkippedHighRiskProperties = skippedHighRisk
                };
            }
        }
    }

    public async Task<AiConfigurationApplyResult> UndoLatestAsync(CancellationToken cancellationToken = default)
    {
        AiConfigurationCheckpoint? checkpoint = _checkpointService.LoadLatest();
        if (checkpoint == null) return new AiConfigurationApplyResult { Message = "没有可撤销的 AI 配置。" };

        AiConfigurationState current = _backend.CaptureState();
        try
        {
            await _backend.ApplyStateAsync(AiConfigurationStateCloner.Clone(checkpoint.State), cancellationToken);
            return new AiConfigurationApplyResult
            {
                IsSuccess = true,
                Applied = true,
                Message = "已恢复上一次 AI 配置检查点。"
            };
        }
        catch (Exception restoreException)
        {
            try
            {
                await _backend.ApplyStateAsync(current, CancellationToken.None);
                return new AiConfigurationApplyResult
                {
                    RolledBack = true,
                    Message = $"撤销失败，已恢复撤销前状态：{restoreException.Message}"
                };
            }
            catch (Exception rollbackException)
            {
                AppDataPath.LogError("AiConfigurationApplyService.UndoRollback", rollbackException);
                return new AiConfigurationApplyResult
                {
                    Message = $"撤销失败且无法恢复撤销前状态：{restoreException.Message}；{rollbackException.Message}"
                };
            }
        }
    }

    private static HashSet<string> GetRequestedSelection(
        PreparedAiConfiguration prepared,
        AiConfigurationApplyOptions options)
    {
        if (options.SelectedComponents != null)
            return new HashSet<string>(options.SelectedComponents, StringComparer.Ordinal);
        if (options.SelectedProperties != null)
        {
            return options.SelectedProperties
                .Select(property => ConfigurationDiffItem.CreateSelectionKey(ConfigurationComponentType.Setting, property))
                .ToHashSet(StringComparer.Ordinal);
        }
        if (prepared.Mode == AiSetupMode.FullSafeAuto)
        {
            return prepared.Diff
                .Where(item => item.RiskLevel == ConfigurationRiskLevel.Low && item.IsSelected)
                .Select(item => item.SelectionKey)
                .ToHashSet(StringComparer.Ordinal);
        }
        return prepared.Diff.Where(item => item.IsSelected)
            .Select(item => item.SelectionKey)
            .ToHashSet(StringComparer.Ordinal);
    }

    private static string? ValidateWallpaperDependencies(
        PreparedAiConfiguration prepared,
        bool wallpaperSelected,
        IReadOnlySet<string> selectedDynamicRefs)
    {
        if (!wallpaperSelected || prepared.PreparedWallpaper == null) return null;
        HashSet<string> existingIds = prepared.OriginalState.DynamicDataSources
            .Select(source => source.Id)
            .ToHashSet(StringComparer.Ordinal);
        foreach ((string draftRef, string actualId) in prepared.DynamicDataReferenceMap)
        {
            if (existingIds.Contains(actualId)) continue;
            bool isBound = prepared.PreparedWallpaper.TextElements.Any(element =>
                string.Equals(element.DataSourceId, actualId, StringComparison.Ordinal));
            if (isBound && !selectedDynamicRefs.Contains(draftRef))
                return $"壁纸依赖动态数据“{draftRef}”。请同时勾选该动态数据，或取消壁纸变更。";
        }
        return null;
    }

    private static AiConfigurationState BuildSelectedCandidate(
        AiConfigurationState current,
        PreparedAiConfiguration prepared,
        IReadOnlyCollection<ConfigurationDiffItem> selectedItems,
        bool wallpaperSelected,
        IReadOnlySet<string> selectedDynamicRefs)
    {
        AiConfigurationState candidate = AiConfigurationStateCloner.Clone(current);
        bool hasWallpaperComponent = prepared.Diff.Any(item => item.ComponentType == ConfigurationComponentType.Wallpaper);
        bool hasDynamicComponents = prepared.Diff.Any(item => item.ComponentType == ConfigurationComponentType.DynamicData);

        foreach (ConfigurationDiffItem item in selectedItems.Where(item =>
                     item.ComponentType == ConfigurationComponentType.Setting))
        {
            if (hasWallpaperComponent && !wallpaperSelected && item.PropertyName == nameof(AppSettingsPatch.EnableWallpaper))
                continue;
            if (hasDynamicComponents && selectedDynamicRefs.Count == 0 && item.PropertyName == nameof(AppSettingsPatch.EnableDynamicInfo))
                continue;
            CopyPreparedSetting(candidate, prepared.CandidateState, item.PropertyName);
        }

        foreach (string draftRef in selectedDynamicRefs)
        {
            if (!prepared.DynamicDataReferenceMap.TryGetValue(draftRef, out string? actualId)) continue;
            DynamicDataSource? preparedSource = prepared.CandidateState.DynamicDataSources.FirstOrDefault(source =>
                string.Equals(source.Id, actualId, StringComparison.Ordinal));
            if (preparedSource == null) continue;
            int index = candidate.DynamicDataSources.FindIndex(source =>
                string.Equals(source.Id, actualId, StringComparison.Ordinal));
            if (index >= 0) candidate.DynamicDataSources[index] = Clone(preparedSource);
            else candidate.DynamicDataSources.Add(Clone(preparedSource));
        }
        if (selectedDynamicRefs.Count > 0) candidate.Settings.EnableDynamicInfo = true;

        if (wallpaperSelected && prepared.PreparedWallpaper != null)
        {
            WallpaperState exactWallpaper = Clone(prepared.PreparedWallpaper);
            int index = candidate.Wallpapers.FindIndex(wallpaper =>
                string.Equals(wallpaper.Name, exactWallpaper.Name, StringComparison.Ordinal));
            if (index >= 0) candidate.Wallpapers[index] = exactWallpaper;
            else candidate.Wallpapers.Add(exactWallpaper);
            candidate.Settings.EnableWallpaper = true;
            candidate.Settings.CurrentWallpaperName = exactWallpaper.Name;
        }

        return candidate;
    }

    private static void CopyPreparedSetting(
        AiConfigurationState destination,
        AiConfigurationState preparedCandidate,
        string propertyName)
    {
        if (propertyName == nameof(AppSettingsPatch.WindowsAutoStart))
        {
            destination.WindowsAutoStart = preparedCandidate.WindowsAutoStart;
            return;
        }
        var property = typeof(AppSettings).GetProperty(propertyName);
        if (property?.CanRead != true || property.CanWrite != true) return;
        object? value = property.GetValue(preparedCandidate.Settings);
        property.SetValue(destination.Settings, value == null ? null : CloneObject(value));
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

    private static AiConfigurationApplyResult SuccessWithoutApply(string message) => new()
    {
        IsSuccess = true,
        Message = message
    };
}
