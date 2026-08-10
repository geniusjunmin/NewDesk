using System.IO;
using System.Text.Json;
using NewDesk.Models;
using NewDesk.Models.Ai.Configuration;
using NewDesk.Services.Ai.Configuration;
using Xunit;

namespace NewDesk.Tests;

public sealed class FullSafeAutoTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), $"NewDeskFullSafe_{Guid.NewGuid():N}");

    public void Dispose()
    {
        if (Directory.Exists(_root)) Directory.Delete(_root, recursive: true);
    }

    [Fact]
    public async Task FullSafeAuto_AppliesLowRisk()
    {
        var backend = new FakeBackend();
        var plan = new AiConfigurationPlan
        {
            Title = "Safe auto",
            Settings = new AppSettingsPatch { Theme = ThemeMode.Dark }
        };

        AiConfigurationApplyResult result = await Service(backend).ApplyAsync(
            plan,
            AiSetupMode.FullSafeAuto,
            new AiConfigurationApplyOptions { UserApproved = true });

        Assert.True(result.IsSuccess, result.Message);
        Assert.Equal(ThemeMode.Dark, backend.State.Settings.Theme);
    }

    [Fact]
    public async Task FullSafeAuto_DoesNotAutoApplyHighRisk()
    {
        var backend = new FakeBackend();
        var plan = new AiConfigurationPlan
        {
            Title = "Mixed",
            Settings = new AppSettingsPatch
            {
                Theme = ThemeMode.Dark,
                AllowAiClipboard = true,
                WindowsAutoStart = true
            }
        };

        AiConfigurationApplyResult result = await Service(backend).ApplyAsync(
            plan,
            AiSetupMode.FullSafeAuto,
            new AiConfigurationApplyOptions { UserApproved = true });

        Assert.True(result.IsSuccess, result.Message);
        Assert.Equal(ThemeMode.Dark, backend.State.Settings.Theme);
        Assert.False(backend.State.Settings.AllowAiClipboard);
        Assert.False(backend.State.WindowsAutoStart);
        Assert.Contains(nameof(AppSettingsPatch.AllowAiClipboard), result.SkippedHighRiskProperties);
    }

    [Fact]
    public void SettingsCoverage_AssignsSpecifiedRiskLevels()
    {
        var current = new AppSettings();
        var plan = new AiConfigurationPlan
        {
            Title = "Coverage",
            Settings = new AppSettingsPatch
            {
                LockOnWindowsLock = false,
                AutoClearClipboard = false,
                AutoClearClipboardSeconds = 60,
                AllowAiPasswordMetadata = true,
                AllowAiLogAnalysis = true
            }
        };

        IReadOnlyList<ConfigurationDiffItem> diff = ConfigurationDiffService.Create(current, false, plan);

        Assert.Equal(ConfigurationRiskLevel.Low, Risk(nameof(AppSettingsPatch.LockOnWindowsLock)));
        Assert.Equal(ConfigurationRiskLevel.Medium, Risk(nameof(AppSettingsPatch.AutoClearClipboard)));
        Assert.Equal(ConfigurationRiskLevel.Medium, Risk(nameof(AppSettingsPatch.AutoClearClipboardSeconds)));
        Assert.Equal(ConfigurationRiskLevel.High, Risk(nameof(AppSettingsPatch.AllowAiPasswordMetadata)));
        Assert.Equal(ConfigurationRiskLevel.High, Risk(nameof(AppSettingsPatch.AllowAiLogAnalysis)));
        return;

        ConfigurationRiskLevel Risk(string property) => diff.Single(item => item.PropertyName == property).RiskLevel;
    }

    private AiConfigurationApplyService Service(FakeBackend backend) => new(
        backend,
        new AiConfigurationCheckpointService(_root),
        new AiConfigurationPlanValidator());

    private sealed class FakeBackend : IAiConfigurationBackend
    {
        public AiConfigurationState State { get; private set; } = new() { Settings = new AppSettings() };
        public AiConfigurationState CaptureState() => Clone(State);
        public Task ApplyStateAsync(AiConfigurationState state, CancellationToken cancellationToken)
        {
            State = Clone(state);
            return Task.CompletedTask;
        }
        private static AiConfigurationState Clone(AiConfigurationState state) =>
            JsonSerializer.Deserialize<AiConfigurationState>(JsonSerializer.Serialize(state))!;
    }
}
