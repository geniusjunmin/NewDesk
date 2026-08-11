using System;
using System.Threading;
using System.Threading.Tasks;
using NewDesk.Models.DynamicData;

namespace NewDesk.Services.WebCapture;

public interface IBrowserDomExtractionBackend
{
    Task<BrowserDomExtractionResult> ExtractAsync(
        DynamicExtractionRecipe recipe,
        CancellationToken cancellationToken);
}

public sealed class BrowserDomExtractionService
{
    public const int MaxConcurrency = 1;
    public const int OverallTimeoutSeconds = 15;
    private readonly SemaphoreSlim _queue = new(MaxConcurrency, MaxConcurrency);
    private readonly Lazy<IBrowserDomExtractionBackend> _backend;

    public static BrowserDomExtractionService Instance { get; } = new();

    public BrowserDomExtractionService(IBrowserDomExtractionBackend? backend = null)
    {
        _backend = new Lazy<IBrowserDomExtractionBackend>(() =>
            backend ?? new WebView2BrowserDomExtractionBackend());
    }

    public async Task<BrowserDomExtractionResult> ExtractAsync(
        DynamicExtractionRecipe recipe,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(recipe);
        await _queue.WaitAsync(cancellationToken);
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(TimeSpan.FromSeconds(OverallTimeoutSeconds));
            try
            {
                return await _backend.Value.ExtractAsync(recipe, timeout.Token);
            }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                return new BrowserDomExtractionResult
                {
                    Error = "浏览器读取超过 15 秒安全超时。",
                    Health = DynamicDataSourceHealth.Broken
                };
            }
        }
        finally
        {
            _queue.Release();
        }
    }
}
