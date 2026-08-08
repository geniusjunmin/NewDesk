using NewDesk.Models.Ai;
using NewDesk.Services.Security;

namespace NewDesk.Services.Ai;

public sealed class AiSetupBootstrapResult
{
    public AiProviderConfig? ExistingProvider { get; init; }
    public IReadOnlyList<AiProviderConfig> DetectedProviders { get; init; } = Array.Empty<AiProviderConfig>();
    public bool RequiresManualConfiguration => ExistingProvider == null && DetectedProviders.Count == 0;
}

public sealed class AiSetupBootstrapService
{
    private readonly Func<AiProviderConfig?> _getDefaultProvider;
    private readonly Func<CancellationToken, Task<List<AiProviderConfig>>> _scanLocalModels;
    private readonly Action<AiProviderConfig> _saveProvider;

    public AiSetupBootstrapService(
        Func<AiProviderConfig?>? getDefaultProvider = null,
        Func<CancellationToken, Task<List<AiProviderConfig>>>? scanLocalModels = null,
        Action<AiProviderConfig>? saveProvider = null)
    {
        _getDefaultProvider = getDefaultProvider ?? AiProviderRegistry.GetDefaultProvider;
        _scanLocalModels = scanLocalModels ?? LocalModelScannerService.ScanLocalModelsAsync;
        _saveProvider = saveProvider ?? AiProviderRegistry.SaveProvider;
    }

    public async Task<AiSetupBootstrapResult> DiscoverAsync(CancellationToken cancellationToken = default)
    {
        var existing = _getDefaultProvider();
        if (existing != null)
        {
            return new AiSetupBootstrapResult { ExistingProvider = existing };
        }

        var detected = await _scanLocalModels(cancellationToken).ConfigureAwait(true);
        var safeLocalCandidates = detected
            .Where(provider =>
                provider.IsEnabled &&
                provider.Kind is AiProviderKind.Ollama or AiProviderKind.LMStudio &&
                NetworkEndpointClassifier.IsLocalEndpoint(provider.BaseUrl))
            .Select(provider => provider.Clone())
            .ToList();

        return new AiSetupBootstrapResult { DetectedProviders = safeLocalCandidates };
    }

    public AiProviderConfig UseDetectedProvider(AiProviderConfig provider, string selectedModel)
    {
        ArgumentNullException.ThrowIfNull(provider);
        selectedModel = selectedModel.Trim();
        if (provider.Kind is not (AiProviderKind.Ollama or AiProviderKind.LMStudio) ||
            !NetworkEndpointClassifier.IsLocalEndpoint(provider.BaseUrl))
        {
            throw new InvalidOperationException("AI 引导只能直接采用已检测到的本地服务。");
        }

        if (string.IsNullOrWhiteSpace(selectedModel) ||
            provider.AvailableModels.Count == 0 ||
            !provider.AvailableModels.Contains(selectedModel, StringComparer.Ordinal))
        {
            throw new InvalidOperationException("请选择扫描结果中明确列出的模型。");
        }

        var selected = provider.Clone();
        selected.SelectedModel = selectedModel;
        selected.IsDefault = true;
        selected.SecretId = null;
        _saveProvider(selected);
        return selected;
    }
}
