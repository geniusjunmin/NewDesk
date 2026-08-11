using NewDesk.Models;
using NewDesk.Models.DynamicData;
using NewDesk.Services.DynamicData;
using NewDesk.Services.WebCapture;
using Xunit;

namespace NewDesk.Tests;

public sealed class BrowserDomAndHealthTests
{
    [Fact]
    public async Task BrowserDomQueue_NeverRunsMoreThanOneExtractionConcurrently()
    {
        var backend = new ConcurrencyTrackingBackend();
        var service = new BrowserDomExtractionService(backend);
        DynamicExtractionRecipe recipe = BrowserRecipe();

        await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => service.ExtractAsync(recipe)));

        Assert.Equal(1, backend.MaxObservedConcurrency);
        Assert.Equal(8, backend.CallCount);
        Assert.Equal(1, BrowserDomExtractionService.MaxConcurrency);
    }

    [Fact]
    public async Task BrowserDomFetcher_AppliesTransformAndReportsFallbackSelector()
    {
        var backend = new FixedBackend(new BrowserDomExtractionResult
        {
            Success = true,
            Value = " 1234 ",
            LastWorkingSelectorIndex = 2,
            Health = DynamicDataSourceHealth.Healthy
        });
        var fetcher = new BrowserDomDynamicDataFetcher(new BrowserDomExtractionService(backend));
        var source = new DynamicDataSource
        {
            Recipe = BrowserRecipe(),
            TransformMode = DynamicDataTransformMode.Script,
            TransformScript = "{\"version\":1,\"steps\":[{\"op\":\"trim\"},{\"op\":\"divide\",\"value\":100},{\"op\":\"format\",\"format\":\"0.00\"}]}",
            FormatPrefix = "$"
        };

        DynamicFetchResult result = await fetcher.FetchAsync(source, CancellationToken.None);

        Assert.True(result.Success, result.Error);
        Assert.Equal("$12.34", result.Value);
        Assert.Equal(2, result.LastWorkingSelectorIndex);
    }

    [Fact]
    public void BrokenSelector_WithCacheReturnsCachedValueAndDegradedHealth()
    {
        var source = new DynamicDataSource
        {
            LastCachedValue = "18°C",
            LastCachedTime = DateTime.Now.AddMinutes(-20),
            Health = DynamicDataSourceHealth.Healthy
        };
        DynamicFetchResult failure = DynamicFetchResult.Failed("所有选择器均已失效。");

        DynamicFetchResult resolved = DynamicDataFetchStateResolver.Apply(source, failure, DateTime.Now);

        Assert.True(resolved.Success);
        Assert.True(resolved.IsFromCache);
        Assert.Equal("18°C", resolved.Value);
        Assert.Equal(DynamicDataSourceHealth.Degraded, source.Health);
        Assert.Equal("所有选择器均已失效。", source.LastError);
    }

    [Fact]
    public void AllSelectorsFailWithoutCache_IsBrokenAndNotFakeSuccess()
    {
        var source = new DynamicDataSource();
        DynamicFetchResult failure = DynamicFetchResult.Failed("所有 CSS 选择器均未找到可用数据。");

        DynamicFetchResult resolved = DynamicDataFetchStateResolver.Apply(source, failure, DateTime.Now);

        Assert.False(resolved.Success);
        Assert.Equal(string.Empty, resolved.Value);
        Assert.Equal(DynamicDataSourceHealth.Broken, source.Health);
    }

    [Fact]
    public void FallbackSelectorSuccess_RecoversHealthyAndRecordsIndexWithoutDeletingSelectors()
    {
        var source = new DynamicDataSource
        {
            Health = DynamicDataSourceHealth.Degraded,
            Recipe = BrowserRecipe()
        };
        int selectorCount = source.Recipe!.CssSelectors.Count;
        DynamicFetchResult success = DynamicFetchResult.Succeeded(
            "18°C",
            lastWorkingSelectorIndex: 1);

        DynamicFetchResult resolved = DynamicDataFetchStateResolver.Apply(source, success, DateTime.Now);

        Assert.True(resolved.Success);
        Assert.Equal(DynamicDataSourceHealth.Healthy, source.Health);
        Assert.Equal(1, source.Recipe.LastWorkingSelectorIndex);
        Assert.Equal(selectorCount, source.Recipe.CssSelectors.Count);
    }

    [Fact]
    public void Repair_PreservesSourceIdAndExistingWallpaperBindingKey()
    {
        var source = new DynamicDataSource
        {
            Id = "source-stable-id",
            Health = DynamicDataSourceHealth.Broken,
            LastCachedValue = "old"
        };
        var selection = new WebElementSelection
        {
            PageUrl = "https://example.test/new-page",
            PageTitle = "New Price"
        };
        var candidate = new DynamicDataDiscoveryCandidate
        {
            AcquisitionKind = DynamicDataAcquisitionKind.StaticHtml,
            Recipe = new DynamicExtractionRecipe
            {
                AcquisitionKind = DynamicDataAcquisitionKind.StaticHtml,
                ExtractionKind = DynamicDataExtractionKind.CssText,
                RequestUrl = selection.PageUrl,
                CssSelectors = ["#new-price"]
            }
        };

        DynamicDataSourceRepairService.ApplyVerifiedRepair(source, selection, candidate, DateTime.Now);

        Assert.Equal("source-stable-id", source.Id);
        Assert.Equal("old", source.LastCachedValue);
        Assert.Same(candidate.Recipe, source.Recipe);
        Assert.Equal(DynamicDataSourceType.WebPage, source.Type);
        Assert.Equal(DynamicDataSourceHealth.Unknown, source.Health);
    }

    [Fact]
    public void RecipeValidator_RejectsFormValueAndSensitiveFingerprintAttributes()
    {
        DynamicExtractionRecipe recipe = BrowserRecipe();
        recipe.ExtractionKind = DynamicDataExtractionKind.CssAttribute;
        recipe.AttributeName = "value";
        recipe.ElementFingerprint = new DomElementFingerprint
        {
            TagName = "input",
            StableAttributes = new Dictionary<string, string> { ["data-auth-token"] = "secret" }
        };

        DynamicExtractionRecipeValidationResult result = DynamicExtractionRecipeValidator.Validate(recipe);

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, error => error.Contains("禁止提取"));
        Assert.Contains(result.Errors, error => error.Contains("认证或会话"));
    }

    [Fact]
    public void FixedDomScript_UsesMessagesWithoutBrowserSecretsOrArbitraryCodeExecution()
    {
        string script = WebSelectionScriptProvider.LoadFixedDomExtractionScript();

        Assert.DoesNotContain("document.cookie", script, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("localStorage", script, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("sessionStorage", script, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("outerHTML", script, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("eval(", script, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("new Function", script, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("element.value", script, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("message.selectors", script);
        Assert.Contains("postMessage", script);
    }

    private static DynamicExtractionRecipe BrowserRecipe() => new()
    {
        AcquisitionKind = DynamicDataAcquisitionKind.BrowserDom,
        ExtractionKind = DynamicDataExtractionKind.CssText,
        RequestUrl = "https://example.test/page",
        CssSelectors = ["#primary", "[data-testid=\"value\"]", ".fallback"]
    };

    private sealed class FixedBackend(BrowserDomExtractionResult result) : IBrowserDomExtractionBackend
    {
        public Task<BrowserDomExtractionResult> ExtractAsync(
            DynamicExtractionRecipe recipe,
            CancellationToken cancellationToken) => Task.FromResult(result);
    }

    private sealed class ConcurrencyTrackingBackend : IBrowserDomExtractionBackend
    {
        private int _current;
        private int _max;
        private int _calls;
        public int MaxObservedConcurrency => _max;
        public int CallCount => _calls;

        public async Task<BrowserDomExtractionResult> ExtractAsync(
            DynamicExtractionRecipe recipe,
            CancellationToken cancellationToken)
        {
            Interlocked.Increment(ref _calls);
            int current = Interlocked.Increment(ref _current);
            int observed;
            while (current > (observed = _max))
                Interlocked.CompareExchange(ref _max, current, observed);
            try
            {
                await Task.Delay(25, cancellationToken);
                return new BrowserDomExtractionResult
                {
                    Success = true,
                    Value = "ok",
                    Health = DynamicDataSourceHealth.Healthy
                };
            }
            finally
            {
                Interlocked.Decrement(ref _current);
            }
        }
    }
}
