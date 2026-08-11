using System.Threading;
using System.Threading.Tasks;
using NewDesk.Models;
using NewDesk.Models.DynamicData;
using NewDesk.Services.WebCapture;

namespace NewDesk.Services.DynamicData;

internal sealed class HttpApiDynamicDataFetcher : IDynamicDataFetcher
{
    public DynamicDataAcquisitionKind AcquisitionKind => DynamicDataAcquisitionKind.HttpApi;

    public Task<DynamicFetchResult> FetchAsync(DynamicDataSource source, CancellationToken cancellationToken) =>
        DynamicDataService.FetchHttpRecipeAsync(source, cancellationToken);
}

internal sealed class AiTextDynamicDataFetcher : IDynamicDataFetcher
{
    public DynamicDataAcquisitionKind AcquisitionKind => DynamicDataAcquisitionKind.AiText;

    public Task<DynamicFetchResult> FetchAsync(DynamicDataSource source, CancellationToken cancellationToken) =>
        DynamicDataService.FetchAiTextRecipeAsync(source, cancellationToken);
}

internal sealed class StaticHtmlDynamicDataFetcher : IDynamicDataFetcher
{
    private readonly StaticHtmlExtractionService _extractionService;

    public StaticHtmlDynamicDataFetcher(StaticHtmlExtractionService? extractionService = null)
    {
        _extractionService = extractionService ?? new StaticHtmlExtractionService();
    }

    public DynamicDataAcquisitionKind AcquisitionKind => DynamicDataAcquisitionKind.StaticHtml;

    public async Task<DynamicFetchResult> FetchAsync(
        DynamicDataSource source,
        CancellationToken cancellationToken)
    {
        DynamicExtractionRecipe recipe = LegacyDynamicDataRecipeAdapter.Resolve(source);
        StaticHtmlExtractionResult extraction = await _extractionService.ExtractAsync(recipe, cancellationToken);
        if (!extraction.Success)
            return DynamicFetchResult.Failed(extraction.Error);

        DynamicValueTransformResult transformed = DynamicValueTransformService.Apply(
            extraction.Value,
            source.TransformMode,
            source.TransformScript);
        if (!transformed.IsSuccess)
            return DynamicFetchResult.Failed(transformed.Error);

        string value = (source.FormatPrefix ?? string.Empty) + transformed.Value + (source.FormatSuffix ?? string.Empty);
        return DynamicFetchResult.Succeeded(
            value,
            lastWorkingSelectorIndex: extraction.LastWorkingSelectorIndex);
    }
}

internal sealed class BrowserDomDynamicDataFetcher : IDynamicDataFetcher
{
    private readonly BrowserDomExtractionService _extractionService;

    public BrowserDomDynamicDataFetcher(BrowserDomExtractionService? extractionService = null)
    {
        _extractionService = extractionService ?? BrowserDomExtractionService.Instance;
    }

    public DynamicDataAcquisitionKind AcquisitionKind => DynamicDataAcquisitionKind.BrowserDom;

    public async Task<DynamicFetchResult> FetchAsync(
        DynamicDataSource source,
        CancellationToken cancellationToken)
    {
        DynamicExtractionRecipe recipe = LegacyDynamicDataRecipeAdapter.Resolve(source);
        BrowserDomExtractionResult extraction = await _extractionService.ExtractAsync(recipe, cancellationToken);
        if (!extraction.Success)
            return DynamicFetchResult.Failed(extraction.Error, extraction.Health);

        DynamicValueTransformResult transformed = DynamicValueTransformService.Apply(
            extraction.Value,
            source.TransformMode,
            source.TransformScript);
        if (!transformed.IsSuccess)
            return DynamicFetchResult.Failed(transformed.Error);

        string value = (source.FormatPrefix ?? string.Empty) + transformed.Value + (source.FormatSuffix ?? string.Empty);
        return DynamicFetchResult.Succeeded(
            value,
            health: DynamicDataSourceHealth.Healthy,
            lastWorkingSelectorIndex: extraction.LastWorkingSelectorIndex);
    }
}
