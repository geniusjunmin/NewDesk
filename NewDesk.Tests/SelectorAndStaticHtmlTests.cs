using System.IO;
using System.Net;
using System.Net.Http;
using NewDesk.Models;
using NewDesk.Models.DynamicData;
using NewDesk.Services;
using NewDesk.Services.DynamicData;
using NewDesk.Services.WebCapture;
using Xunit;

namespace NewDesk.Tests;

public sealed class SelectorAndStaticHtmlTests
{
    private readonly StaticHtmlExtractionService _service = new();

    [Fact]
    public void StableUniqueId_RanksAboveAttributeClassAndNthSelectors()
    {
        WebSelectorCandidate[] candidates =
        [
            Candidate("article:nth-of-type(2) > span:nth-of-type(3)", 1),
            Candidate(".quote.current", 1),
            Candidate("[data-testid=\"price\"]", 1),
            Candidate("#bitcoin-price", 1)
        ];

        IReadOnlyList<WebSelectorCandidate> ranked = SelectorCandidateScorer.Rank(candidates);

        Assert.Equal("#bitcoin-price", ranked[0].Selector);
        Assert.Equal("stable-id", ranked[0].Strategy);
        Assert.True(ranked[0].ConfidenceScore > ranked[1].ConfidenceScore);
    }

    [Theory]
    [InlineData(".css-1a2b3c")]
    [InlineData(".jsx-3829182")]
    [InlineData("._abcd123")]
    [InlineData("#550e8400-e29b-41d4-a716-446655440000")]
    [InlineData("#a94a8fe5ccb19ba61c4c")]
    public void RandomOrGeneratedSelector_DoesNotReceiveHighConfidence(string selector)
    {
        var candidate = Candidate(selector, 1);

        int score = SelectorCandidateScorer.Score(candidate);

        Assert.True(SelectorCandidateScorer.ContainsUnstableToken(selector));
        Assert.InRange(score, 0, 50);
    }

    [Fact]
    public async Task StaticPriceSelector_Extracts18Degrees()
    {
        string html = Fixture("static_price.html");
        DynamicExtractionRecipe recipe = CssTextRecipe(".price");

        StaticHtmlExtractionResult result = await _service.ExtractFromHtmlAsync(html, recipe);

        Assert.True(result.Success, result.Error);
        Assert.Equal("18°C", result.Value);
        Assert.Equal(0, result.LastWorkingSelectorIndex);
        Assert.Equal(1, result.MatchCount);
    }

    [Fact]
    public async Task MissingPrimarySelector_UsesFallbackAndRecordsIndex()
    {
        string html = Fixture("static_price.html");
        DynamicExtractionRecipe recipe = CssTextRecipe("#missing", "[data-testid=\"current-temperature\"]", ".temperature");

        StaticHtmlExtractionResult result = await _service.ExtractFromHtmlAsync(html, recipe);

        Assert.True(result.Success, result.Error);
        Assert.Equal("18°C", result.Value);
        Assert.Equal(1, result.LastWorkingSelectorIndex);
    }

    [Fact]
    public async Task StaticHtmlFetcher_AppliesFallbackTransformAndFormatting()
    {
        string html = Fixture("static_price.html");
        using var httpClient = new HttpClient(new MockHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(html)
        }));
        var fetcher = new StaticHtmlDynamicDataFetcher(new StaticHtmlExtractionService(httpClient));
        var source = new DynamicDataSource
        {
            Recipe = CssTextRecipe("#missing", ".price"),
            TransformMode = DynamicDataTransformMode.Script,
            TransformScript = "{\"version\":1,\"steps\":[{\"op\":\"replace\",\"old\":\"°C\",\"new\":\"\"}]}",
            FormatPrefix = "London: ",
            FormatSuffix = " degrees"
        };

        DynamicFetchResult result = await fetcher.FetchAsync(source, CancellationToken.None);

        Assert.True(result.Success, result.Error);
        Assert.Equal("London: 18 degrees", result.Value);
        Assert.Equal(1, result.LastWorkingSelectorIndex);
    }

    [Fact]
    public async Task AttributeRecipe_ReadsHrefWithoutReadingFullHtml()
    {
        string html = Fixture("static_price.html");
        var recipe = new DynamicExtractionRecipe
        {
            AcquisitionKind = DynamicDataAcquisitionKind.StaticHtml,
            ExtractionKind = DynamicDataExtractionKind.CssAttribute,
            RequestUrl = "https://example.test/weather",
            CssSelectors = ["a.details"],
            AttributeName = "href"
        };

        StaticHtmlExtractionResult result = await _service.ExtractFromHtmlAsync(html, recipe);

        Assert.True(result.Success, result.Error);
        Assert.Equal("/london/today", result.Value);
    }

    [Fact]
    public async Task ExpectedValue_MustBeUniqueWithinSelectorMatches()
    {
        string html = Fixture("duplicate_value.html");
        DynamicExtractionRecipe recipe = CssTextRecipe(".order span");

        StaticHtmlExtractionResult result = await _service.ExtractFromHtmlAsync(html, recipe, expectedValue: "100");

        Assert.False(result.Success);
        Assert.Contains("所有 CSS 选择器", result.Error);
    }

    [Fact]
    public async Task NestedStableAttribute_FindsUniqueSelectedPrice()
    {
        string html = Fixture("nested_price.html");
        DynamicExtractionRecipe recipe = CssTextRecipe("[itemprop=\"price\"]", ".quote strong");

        StaticHtmlExtractionResult result = await _service.ExtractFromHtmlAsync(
            html,
            recipe,
            expectedValue: "£1,234.56");

        Assert.True(result.Success, result.Error);
        Assert.Equal("£1,234.56", result.Value);
        Assert.Equal(0, result.LastWorkingSelectorIndex);
    }

    [Fact]
    public async Task OversizedHtml_IsRejectedBeforeParsing()
    {
        string html = new('x', StaticHtmlExtractionService.MaxHtmlCharacters + 1);

        StaticHtmlExtractionResult result = await _service.ExtractFromHtmlAsync(html, CssTextRecipe(".price"));

        Assert.False(result.Success);
        Assert.Contains("大小限制", result.Error);
    }

    private static WebSelectorCandidate Candidate(string selector, int matchCount) => new()
    {
        Selector = selector,
        MatchCount = matchCount,
        SelectedValueMatchCount = matchCount == 1 ? 1 : 0
    };

    private static DynamicExtractionRecipe CssTextRecipe(params string[] selectors) => new()
    {
        AcquisitionKind = DynamicDataAcquisitionKind.StaticHtml,
        ExtractionKind = DynamicDataExtractionKind.CssText,
        RequestUrl = "https://example.test/page",
        CssSelectors = [.. selectors]
    };

    private static string Fixture(string name) => File.ReadAllText(
        Path.Combine(AppContext.BaseDirectory, "Fixtures", "WebCapture", name));
}
