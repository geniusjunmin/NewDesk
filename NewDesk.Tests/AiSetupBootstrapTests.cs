using NewDesk.Models.Ai;
using NewDesk.Services.Ai;
using Xunit;

namespace NewDesk.Tests;

public sealed class AiSetupBootstrapTests
{
    [Fact]
    public async Task ExistingProvider_DoesNotScanOrSave()
    {
        var existing = Provider(AiProviderKind.OpenAI, "https://api.openai.com/v1", "gpt-test");
        int scans = 0;
        int saves = 0;
        var service = new AiSetupBootstrapService(
            () => existing,
            _ => { scans++; return Task.FromResult(new List<AiProviderConfig>()); },
            _ => saves++);

        var result = await service.DiscoverAsync();

        Assert.Same(existing, result.ExistingProvider);
        Assert.Equal(0, scans);
        Assert.Equal(0, saves);
    }

    [Fact]
    public async Task Scan_DoesNotSaveOrAutoSelectModel()
    {
        int saves = 0;
        var local = Provider(AiProviderKind.Ollama, "http://localhost:11434/v1", string.Empty);
        local.AvailableModels = ["qwen-local", "llama-local"];
        var service = new AiSetupBootstrapService(
            () => null,
            _ => Task.FromResult(new List<AiProviderConfig> { local }),
            _ => saves++);

        var result = await service.DiscoverAsync();

        var candidate = Assert.Single(result.DetectedProviders);
        Assert.Empty(candidate.SelectedModel);
        Assert.Equal(0, saves);
    }

    [Fact]
    public async Task CloudCandidate_IsNeverAutoSelected()
    {
        var cloud = Provider(AiProviderKind.OpenAI, "https://api.openai.com/v1", string.Empty);
        cloud.AvailableModels = ["cloud-model"];
        var service = new AiSetupBootstrapService(
            () => null,
            _ => Task.FromResult(new List<AiProviderConfig> { cloud }),
            _ => throw new Xunit.Sdk.XunitException("Cloud provider must not be saved."));

        var result = await service.DiscoverAsync();

        Assert.Empty(result.DetectedProviders);
        Assert.True(result.RequiresManualConfiguration);
    }

    [Fact]
    public void UseDetectedProvider_RequiresExplicitListedModel()
    {
        var local = Provider(AiProviderKind.LMStudio, "http://localhost:1234/v1", string.Empty);
        local.AvailableModels = ["local-model"];
        var service = new AiSetupBootstrapService(saveProvider: _ => { });

        Assert.Throws<InvalidOperationException>(() => service.UseDetectedProvider(local, string.Empty));
        Assert.Throws<InvalidOperationException>(() => service.UseDetectedProvider(local, "invented-model"));
    }

    [Fact]
    public void UseDetectedProvider_SavesOnlyExplicitLocalSelection()
    {
        AiProviderConfig? saved = null;
        var local = Provider(AiProviderKind.Ollama, "http://127.0.0.1:11434/v1", string.Empty);
        local.AvailableModels = ["qwen-local", "llama-local"];
        var service = new AiSetupBootstrapService(saveProvider: provider => saved = provider);

        var selected = service.UseDetectedProvider(local, "llama-local");

        Assert.Same(selected, saved);
        Assert.Equal("llama-local", selected.SelectedModel);
        Assert.True(selected.IsDefault);
        Assert.Null(selected.SecretId);
    }

    private static AiProviderConfig Provider(AiProviderKind kind, string endpoint, string model) => new()
    {
        ProviderId = Guid.NewGuid().ToString("N"),
        Kind = kind,
        Name = kind.ToString(),
        BaseUrl = endpoint,
        SelectedModel = model,
        IsEnabled = true
    };
}
