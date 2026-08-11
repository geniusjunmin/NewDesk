using System.IO;
using System.Net;
using System.Net.Http;
using System.Reflection;
using NewDesk.Models.DynamicData;
using NewDesk.Services;
using NewDesk.Services.WebCapture;
using Xunit;

namespace NewDesk.Tests;

public sealed class WebDataDiscoveryTests
{
    [Fact]
    public void CurrencySelection_NormalizesToRestrainedTextAndNumericCandidates()
    {
        NormalizedSelectedValue result = SelectedValueNormalizer.Normalize("  £1\u202F234.56  ");

        Assert.Contains("£1 234.56", result.TextCandidates);
        Assert.Contains("1 234.56", result.TextCandidates);
        Assert.Contains("1234.56", result.TextCandidates);
        Assert.Equal(1234.56m, result.NumericValue);
        Assert.True(SelectedValueNormalizer.AreEquivalent("£1,234.56", "1234.56"));
    }

    [Fact]
    public void UniqueCurrencyValue_MatchesPriceJsonPath()
    {
        string json = Fixture("price_response.json");

        JsonValueMatchResult result = JsonValueMatcher.FindMatches(json, "£1,234.56", "Bitcoin Price");

        Assert.True(result.IsSuccess, result.Error);
        Assert.False(result.IsAmbiguous);
        Assert.Equal("$.price", result.BestMatch!.JsonPath);
        Assert.True(result.BestMatch.IsNumericMatch);
    }

    [Fact]
    public void DuplicateJsonValue_IsAmbiguousInsteadOfChoosingFirstPath()
    {
        const string json = "{\"bid\":100,\"ask\":100}";

        JsonValueMatchResult result = JsonValueMatcher.FindMatches(json, "100");

        Assert.True(result.IsSuccess);
        Assert.True(result.IsAmbiguous);
        Assert.Equal(2, result.Matches.Count);
        Assert.Contains(result.Matches, match => match.JsonPath == "$.bid");
        Assert.Contains(result.Matches, match => match.JsonPath == "$.ask");
    }

    [Fact]
    public void JsonPathExtractor_SupportsSafelyQuotedPropertyNames()
    {
        const string json = "{\"price.current\":{\"GBP value\":1234.56}}";

        bool success = JsonPathExtractor.TryExtract(json, "$['price.current']['GBP value']", out string value);

        Assert.True(success);
        Assert.Equal("1234.56", value);
    }

    [Fact]
    public async Task PublicVerification_UsesFreshHeaderlessRequestAndValidatesJsonPath()
    {
        bool hasAuthorization = true;
        bool hasCookie = true;
        using var client = new HttpClient(new MockHttpMessageHandler(request =>
        {
            hasAuthorization = request.Headers.Contains("Authorization");
            hasCookie = request.Headers.Contains("Cookie");
            return MockHttpMessageHandler.CreateJsonResponse("{\"price\":1234.56}");
        }));
        var service = new PublicApiVerificationService(client);

        PublicApiVerificationResult result = await service.VerifyAsync(
            ApiRecipe("https://api.example.test/price", "$.price"),
            "£1,234.56");

        Assert.True(result.Success, result.Error);
        Assert.False(hasAuthorization);
        Assert.False(hasCookie);
        Assert.Equal("1234.56", result.Value);
        Assert.False(result.ValueChanged);
    }

    [Theory]
    [InlineData(HttpStatusCode.Unauthorized)]
    [InlineData(HttpStatusCode.Forbidden)]
    public async Task AuthenticationFailure_CannotBecomePublicApiRecipe(HttpStatusCode status)
    {
        using var client = new HttpClient(new MockHttpMessageHandler(_ => new HttpResponseMessage(status)));
        var service = new PublicApiVerificationService(client);

        PublicApiVerificationResult result = await service.VerifyAsync(
            ApiRecipe("https://api.example.test/private", "$.price"),
            "123");

        Assert.False(result.Success);
        Assert.True(result.NeedsAuthentication);
    }

    [Fact]
    public async Task SensitiveTokenQuery_IsRejectedWithoutSendingRequest()
    {
        int requestCount = 0;
        using var client = new HttpClient(new MockHttpMessageHandler(_ =>
        {
            requestCount++;
            return MockHttpMessageHandler.CreateJsonResponse("{\"price\":1}");
        }));
        var service = new PublicApiVerificationService(client);

        PublicApiVerificationResult result = await service.VerifyAsync(
            ApiRecipe("https://api.example.test/price?access_token=secret", "$.price"),
            "1");

        Assert.False(result.Success);
        Assert.Equal(0, requestCount);
    }

    [Fact]
    public async Task AmbiguousCapturedJson_IsNotVerifiedOrRecommendedAsPublicApi()
    {
        int publicRequests = 0;
        using var publicClient = new HttpClient(new MockHttpMessageHandler(_ =>
        {
            publicRequests++;
            return MockHttpMessageHandler.CreateJsonResponse("{\"bid\":100,\"ask\":100}");
        }));
        using var staticClient = new HttpClient(new MockHttpMessageHandler(_ =>
            new HttpResponseMessage(HttpStatusCode.NotFound)));
        var discovery = new WebDataDiscoveryService(
            new PublicApiVerificationService(publicClient),
            new StaticHtmlExtractionService(staticClient));
        WebElementSelection selection = WeatherSelection();
        selection.SelectedText = "100";

        DynamicDataDiscoveryResult result = await discovery.DiscoverAsync(
            selection,
            [NetworkJson("https://api.example.test/book", "{\"bid\":100,\"ask\":100}")]);

        Assert.Equal(0, publicRequests);
        Assert.DoesNotContain(result.Candidates, candidate =>
            candidate.AcquisitionKind == DynamicDataAcquisitionKind.HttpApi && candidate.ValidationResult.IsValid);
        Assert.Equal(DynamicDataAcquisitionKind.BrowserDom, result.RecommendedCandidate!.AcquisitionKind);
    }

    [Fact]
    public async Task FreshPublicJsonMatch_IsRecommendedWithHighConfidence()
    {
        using var publicClient = new HttpClient(new MockHttpMessageHandler(_ =>
            MockHttpMessageHandler.CreateJsonResponse("{\"price\":1234.56}")));
        int staticRequests = 0;
        using var staticClient = new HttpClient(new MockHttpMessageHandler(_ =>
        {
            staticRequests++;
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(Fixture("nested_price.html")) };
        }));
        var discovery = new WebDataDiscoveryService(
            new PublicApiVerificationService(publicClient),
            new StaticHtmlExtractionService(staticClient));

        DynamicDataDiscoveryResult result = await discovery.DiscoverAsync(
            PriceSelection(),
            [NetworkJson("https://api.example.test/price", Fixture("price_response.json"))]);

        Assert.NotNull(result.RecommendedCandidate);
        Assert.Equal(DynamicDataAcquisitionKind.HttpApi, result.RecommendedCandidate!.AcquisitionKind);
        Assert.True(result.RecommendedCandidate.ValidationResult.IndependentlyVerified);
        Assert.InRange(result.RecommendedCandidate.ConfidenceScore, 80, 100);
        Assert.Equal(0, staticRequests);
    }

    [Fact]
    public async Task UnavailablePublicApi_FallsBackToStaticHtml()
    {
        using var publicClient = new HttpClient(new MockHttpMessageHandler(_ =>
            new HttpResponseMessage(HttpStatusCode.ServiceUnavailable)));
        int staticRequests = 0;
        using var staticClient = new HttpClient(new MockHttpMessageHandler(_ =>
        {
            staticRequests++;
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(Fixture("static_price.html")) };
        }));
        var discovery = new WebDataDiscoveryService(
            new PublicApiVerificationService(publicClient),
            new StaticHtmlExtractionService(staticClient));
        WebElementSelection selection = WeatherSelection();

        DynamicDataDiscoveryResult result = await discovery.DiscoverAsync(
            selection,
            [NetworkJson("https://api.example.test/weather", "{\"temperature\":\"18°C\"}")]);

        Assert.Equal(1, staticRequests);
        Assert.NotNull(result.RecommendedCandidate);
        Assert.Equal(DynamicDataAcquisitionKind.StaticHtml, result.RecommendedCandidate!.AcquisitionKind);
        Assert.Equal("18°C", result.RecommendedCandidate.DisplayValue);
    }

    [Fact]
    public async Task StaticUnavailable_ChoosesBrowserDomWithHigherResourceCost()
    {
        using var publicClient = new HttpClient(new MockHttpMessageHandler(_ =>
            new HttpResponseMessage(HttpStatusCode.NotFound)));
        using var staticClient = new HttpClient(new MockHttpMessageHandler(_ =>
            new HttpResponseMessage(HttpStatusCode.NotFound)));
        var discovery = new WebDataDiscoveryService(
            new PublicApiVerificationService(publicClient),
            new StaticHtmlExtractionService(staticClient));

        DynamicDataDiscoveryResult result = await discovery.DiscoverAsync(WeatherSelection(), []);

        Assert.NotNull(result.RecommendedCandidate);
        Assert.Equal(DynamicDataAcquisitionKind.BrowserDom, result.RecommendedCandidate!.AcquisitionKind);
        Assert.Equal(DynamicDataResourceCost.High, result.RecommendedCandidate.ResourceCost);
    }

    [Fact]
    public void NetworkCaptureModel_CannotPersistAuthorizationOrCookies()
    {
        string[] propertyNames = typeof(WebNetworkResponseCandidate)
            .GetProperties(BindingFlags.Instance | BindingFlags.Public)
            .Select(property => property.Name)
            .ToArray();

        Assert.DoesNotContain(propertyNames, name => name.Contains("Authorization", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(propertyNames, name => name.Contains("Cookie", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(propertyNames, name => name.Contains("Header", StringComparison.OrdinalIgnoreCase));
        Assert.Equal(100, WebNetworkDiscoveryService.MaxCandidates);
        Assert.Equal(1024 * 1024, WebNetworkDiscoveryService.MaxResponseBodyBytes);
        Assert.Equal(16 * 1024 * 1024, WebNetworkDiscoveryService.MaxTotalBodyBytes);
    }

    [Fact]
    public void DiscoveryRanker_PrefersVerifiedPublicApiThenStaticThenBrowser()
    {
        DynamicDataDiscoveryCandidate publicApi = RankedCandidate(
            DynamicDataAcquisitionKind.HttpApi,
            DynamicDataResourceCost.Low,
            independentlyVerified: true);
        DynamicDataDiscoveryCandidate staticHtml = RankedCandidate(
            DynamicDataAcquisitionKind.StaticHtml,
            DynamicDataResourceCost.Low,
            independentlyVerified: true);
        DynamicDataDiscoveryCandidate browser = RankedCandidate(
            DynamicDataAcquisitionKind.BrowserDom,
            DynamicDataResourceCost.High,
            independentlyVerified: false);

        IReadOnlyList<DynamicDataDiscoveryCandidate> ranked =
            DynamicDataDiscoveryRanker.Rank([browser, staticHtml, publicApi]);

        Assert.Equal(DynamicDataAcquisitionKind.HttpApi, ranked[0].AcquisitionKind);
        Assert.Equal(DynamicDataAcquisitionKind.StaticHtml, ranked[1].AcquisitionKind);
        Assert.Equal(DynamicDataAcquisitionKind.BrowserDom, ranked[2].AcquisitionKind);
        Assert.Equal(90, ranked[0].ConfidenceScore);
        Assert.Equal(80, ranked[1].ConfidenceScore);
    }

    [Theory]
    [InlineData("https://example.test/api/price", 200, "application/json", "XHR", true)]
    [InlineData("https://example.test/image.png", 200, "image/png", "XHR", false)]
    [InlineData("https://google-analytics.com/collect", 200, "application/json", "Fetch", false)]
    [InlineData("https://example.test/page", 200, "text/html", "Document", false)]
    [InlineData("https://example.test/api", 401, "application/json", "XHR", false)]
    public void NetworkFilter_AcceptsOnlyReasonableJsonCandidates(
        string url,
        int status,
        string mime,
        string resourceType,
        bool expected)
    {
        Assert.Equal(expected, WebNetworkDiscoveryService.ShouldConsider(url, status, mime, resourceType));
    }

    private static DynamicExtractionRecipe ApiRecipe(string url, string path) => new()
    {
        AcquisitionKind = DynamicDataAcquisitionKind.HttpApi,
        ExtractionKind = DynamicDataExtractionKind.JsonPath,
        RequestUrl = url,
        JsonPath = path
    };

    private static DynamicDataDiscoveryCandidate RankedCandidate(
        DynamicDataAcquisitionKind kind,
        DynamicDataResourceCost cost,
        bool independentlyVerified) => new()
    {
        AcquisitionKind = kind,
        ResourceCost = cost,
        Recipe = new DynamicExtractionRecipe { AcquisitionKind = kind },
        ValidationResult = new DynamicDataCandidateValidation
        {
            IsValid = true,
            UniqueMatch = true,
            IndependentlyVerified = independentlyVerified
        }
    };

    private static WebNetworkResponseCandidate NetworkJson(string url, string json) => new()
    {
        RequestUrl = url,
        Method = "GET",
        StatusCode = 200,
        MimeType = "application/json",
        ResourceType = "XHR",
        ResponseBody = json,
        ResponseSize = json.Length,
        ResponseTimestamp = DateTime.UtcNow
    };

    private static WebElementSelection PriceSelection() => new()
    {
        PageUrl = "https://prices.example.test/market",
        PageTitle = "Bitcoin Price",
        SelectedText = "£1,234.56",
        NearbyText = "Bitcoin Price GBP",
        TagName = "strong",
        SelectorCandidates = ["[itemprop=\"price\"]"],
        SelectorCandidateDetails =
        [
            new WebSelectorCandidate
            {
                Selector = "[itemprop=\"price\"]",
                MatchCount = 1,
                SelectedValueMatchCount = 1,
                Strategy = "stable-attribute"
            }
        ]
    };

    private static WebElementSelection WeatherSelection() => new()
    {
        PageUrl = "https://weather.example.test/london",
        PageTitle = "London Weather",
        SelectedText = "18°C",
        NearbyText = "London Temperature",
        TagName = "span",
        SelectorCandidates = [".price"],
        SelectorCandidateDetails =
        [
            new WebSelectorCandidate
            {
                Selector = ".price",
                MatchCount = 1,
                SelectedValueMatchCount = 1,
                Strategy = "stable-class"
            }
        ]
    };

    private static string Fixture(string name) => File.ReadAllText(
        Path.Combine(AppContext.BaseDirectory, "Fixtures", "WebCapture", name));
}
