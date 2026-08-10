using System.IO;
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

        var current = state.Wallpapers.FirstOrDefault(wallpaper =>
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
        var snapshot = AiConfigurationSnapshotBuilder.Build(
            before.Settings,
            before.Wallpapers,
            before.DynamicDataSources,
            AiProviderRegistry.GetAllProviders());
        var validation = _validator.Validate(plan, snapshot, mode);
        if (!validation.IsValid)
        {
            return new AiConfigurationApplyResult
            {
                Message = $"配置方案验证失败：{string.Join("；", validation.Errors)}"
            };
        }

        var diff = ConfigurationDiffService.Create(before.Settings, before.WindowsAutoStart, plan);
        var skippedHighRisk = diff
            .Where(item => item.RiskLevel == ConfigurationRiskLevel.High && !options.PrivacyChangesApproved)
            .Select(item => item.PropertyName)
            .ToList();
        AiConfigurationState candidate = AiConfigurationStateCloner.Clone(before);
        ApplySettingsPatch(candidate, plan.Settings, diff, options);
        MaterializeDynamicDataDrafts(candidate, plan.DynamicDataDrafts);
        if (plan.Wallpaper != null)
        {
            var baseWallpaper = candidate.Wallpapers.FirstOrDefault(wallpaper =>
                    string.Equals(wallpaper.Name, candidate.Settings.CurrentWallpaperName, StringComparison.Ordinal))
                ?? candidate.Wallpapers.FirstOrDefault(wallpaper =>
                    string.Equals(wallpaper.Name, plan.Wallpaper.Name, StringComparison.Ordinal));
            var layout = WallpaperLayoutEngine.CreateDraft(
                plan.Wallpaper,
                baseWallpaper,
                dataSourceIds: candidate.DynamicDataSources.Select(source => source.Id).ToList());
            if (!layout.IsValid)
            {
                return new AiConfigurationApplyResult
                {
                    Message = $"壁纸布局验证失败：{string.Join("；", layout.Errors)}"
                };
            }

            int existingIndex = candidate.Wallpapers.FindIndex(wallpaper =>
                string.Equals(wallpaper.Name, layout.Draft.Name, StringComparison.Ordinal));
            if (existingIndex >= 0) candidate.Wallpapers[existingIndex] = layout.Draft;
            else candidate.Wallpapers.Add(layout.Draft);
            candidate.Settings.EnableWallpaper = true;
            candidate.Settings.CurrentWallpaperName = layout.Draft.Name;
        }

        string checkpointPath;
        try
        {
            checkpointPath = _checkpointService.CreateCheckpoint(before);
        }
        catch (Exception ex)
        {
            return new AiConfigurationApplyResult { Message = $"无法创建撤销检查点：{ex.Message}" };
        }

        try
        {
            await _backend.ApplyStateAsync(candidate, cancellationToken);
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
            try
            {
                await _backend.ApplyStateAsync(before, CancellationToken.None);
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
        var checkpoint = _checkpointService.LoadLatest();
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

    private static void ApplySettingsPatch(
        AiConfigurationState state,
        AppSettingsPatch patch,
        IReadOnlyList<ConfigurationDiffItem> diff,
        AiConfigurationApplyOptions options)
    {
        bool ShouldApply(string propertyName)
        {
            var item = diff.FirstOrDefault(candidate => candidate.PropertyName == propertyName);
            if (item == null || item.RiskLevel == ConfigurationRiskLevel.Forbidden) return false;
            if (options.SelectedProperties != null && !options.SelectedProperties.Contains(propertyName)) return false;
            if (options.ApplyOnlyLowRisk && item.RiskLevel != ConfigurationRiskLevel.Low) return false;
            if (item.RiskLevel == ConfigurationRiskLevel.High && !options.PrivacyChangesApproved) return false;
            return true;
        }

        var settings = state.Settings;
        if (patch.Theme is { } theme && ShouldApply(nameof(patch.Theme))) settings.Theme = theme;
        if (patch.StartupBehavior is { } startup && ShouldApply(nameof(patch.StartupBehavior))) settings.StartupBehavior = startup;
        if (patch.CloseBehavior is { } close && ShouldApply(nameof(patch.CloseBehavior))) settings.CloseBehavior = close;
        if (patch.AutoLockMinutes is { } autoLock && ShouldApply(nameof(patch.AutoLockMinutes))) settings.AutoLockMinutes = autoLock;
        if (patch.EnablePasswords is { } passwords && ShouldApply(nameof(patch.EnablePasswords))) settings.EnablePasswords = passwords;
        if (patch.EnableReminders is { } reminders && ShouldApply(nameof(patch.EnableReminders))) settings.EnableReminders = reminders;
        if (patch.EnableWallpaper is { } wallpaper && ShouldApply(nameof(patch.EnableWallpaper))) settings.EnableWallpaper = wallpaper;
        if (patch.EnableDynamicInfo is { } dynamicInfo && ShouldApply(nameof(patch.EnableDynamicInfo))) settings.EnableDynamicInfo = dynamicInfo;
        if (patch.EnableNotifications is { } notifications && ShouldApply(nameof(patch.EnableNotifications))) settings.EnableNotifications = notifications;
        if (patch.EnableAiAssistant is { } assistant && ShouldApply(nameof(patch.EnableAiAssistant))) settings.EnableAiAssistant = assistant;
        if (patch.IsWallpaperRotationEnabled is { } rotation && ShouldApply(nameof(patch.IsWallpaperRotationEnabled))) settings.IsWallpaperRotationEnabled = rotation;
        if (patch.WallpaperRotationIntervalMinutes is { } interval && ShouldApply(nameof(patch.WallpaperRotationIntervalMinutes))) settings.WallpaperRotationIntervalMinutes = interval;
        if (patch.WallpaperRotationMode is { } rotationMode && ShouldApply(nameof(patch.WallpaperRotationMode))) settings.WallpaperRotationMode = rotationMode;
        if (patch.WindowsAutoStart is { } autoStart && ShouldApply(nameof(patch.WindowsAutoStart))) state.WindowsAutoStart = autoStart;
        if (patch.MainWindowHotkey is { } mainHotkey && ShouldApply(nameof(patch.MainWindowHotkey))) settings.MainWindowHotkey = CloneHotkey(mainHotkey);
        if (patch.AiQuickHotkey is { } aiHotkey && ShouldApply(nameof(patch.AiQuickHotkey))) settings.AiQuickHotkey = CloneHotkey(aiHotkey);
        if (patch.CommandPaletteHotkey is { } paletteHotkey && ShouldApply(nameof(patch.CommandPaletteHotkey))) settings.CommandPaletteHotkey = CloneHotkey(paletteHotkey);
        if (patch.ClipboardAiHotkey is { } clipboardHotkey && ShouldApply(nameof(patch.ClipboardAiHotkey))) settings.ClipboardAiHotkey = CloneHotkey(clipboardHotkey);
        if (patch.AiNetworkMode is { } networkMode && ShouldApply(nameof(patch.AiNetworkMode))) settings.AiNetworkMode = networkMode;
        if (patch.AllowAiClipboard is { } clipboard && ShouldApply(nameof(patch.AllowAiClipboard))) settings.AllowAiClipboard = clipboard;
        if (patch.AllowAiReminderContext is { } reminderContext && ShouldApply(nameof(patch.AllowAiReminderContext))) settings.AllowAiReminderContext = reminderContext;
        if (patch.AllowAiWallpaperContext is { } wallpaperContext && ShouldApply(nameof(patch.AllowAiWallpaperContext))) settings.AllowAiWallpaperContext = wallpaperContext;
        if (patch.AllowAiDynamicDataContext is { } dynamicContext && ShouldApply(nameof(patch.AllowAiDynamicDataContext))) settings.AllowAiDynamicDataContext = dynamicContext;
        if (patch.AllowAiSystemInfo is { } systemInfo && ShouldApply(nameof(patch.AllowAiSystemInfo))) settings.AllowAiSystemInfo = systemInfo;
        if (patch.AllowBackgroundCloudRequests is { } backgroundCloud && ShouldApply(nameof(patch.AllowBackgroundCloudRequests))) settings.AllowBackgroundCloudRequests = backgroundCloud;
    }

    private static HotkeyBinding CloneHotkey(HotkeyBinding binding) => new(binding.Modifiers, binding.Key);

    private static void MaterializeDynamicDataDrafts(
        AiConfigurationState state,
        IEnumerable<DynamicDataDraft> drafts)
    {
        var materialized = DynamicDataDraftMaterializer.Materialize(drafts, AiProviderRegistry.GetAllProviders());
        foreach (var source in materialized.Sources)
        {
            int existingIndex = state.DynamicDataSources.FindIndex(item => item.Id == source.Id);
            if (existingIndex >= 0) state.DynamicDataSources[existingIndex] = source;
            else state.DynamicDataSources.Add(source);
            state.Settings.EnableDynamicInfo = true;
        }
    }

    private static AiConfigurationApplyResult SuccessWithoutApply(string message) => new()
    {
        IsSuccess = true,
        Message = message
    };
}
