using System.IO;
using System.Net;
using System.Net.Http;
using NewDesk.Models;
using NewDesk.Models.Ai;
using NewDesk.Models.Ai.Configuration;
using NewDesk.Services;
using NewDesk.Services.Ai;
using NewDesk.Services.Ai.Configuration;
using Xunit;

namespace NewDesk.Tests;

public sealed class DynamicDataAiConfigurationTests : IDisposable
{
    private readonly string _testRoot = Path.Combine(Path.GetTempPath(), $"NewDeskDynamicAi_{Guid.NewGuid():N}");

    public DynamicDataAiConfigurationTests() => AppEnvironment.SetTestEnvironment(_testRoot);

    public void Dispose()
    {
        DynamicDataService.HttpSenderOverride = null;
        AppEnvironment.ResetToNormalEnvironment();
        if (Directory.Exists(_testRoot)) Directory.Delete(_testRoot, recursive: true);
    }

    [Fact]
    public async Task AiConfigurator_UsesExistingRawResponse()
    {
        var client = new FakeModelClient(ValidRecommendation());
        var service = new DynamicDataAiConfigurationService(client);

        var result = await service.ConfigureFromRawAsync(Source(), "first price", "{\"items\":[{\"price\":42}]}");

        Assert.True(result.IsSuccess);
        Assert.Contains("\"price\":42", client.Requests.Single().UserPrompt);
    }

    [Fact]
    public async Task AiConfigurator_DoesNotSecondRequest()
    {
        int requests = 0;
        DynamicDataService.HttpSenderOverride = _ =>
        {
            requests++;
            return Task.FromResult(Response("{\"items\":[{\"price\":42}]}"));
        };
        var service = new DynamicDataAiConfigurationService(new FakeModelClient(ValidRecommendation()));

        var result = await service.ConfigureAsync(Source(), "first price");

        Assert.True(result.IsSuccess);
        Assert.Equal(1, requests);
    }

    [Fact]
    public async Task AiConfigurator_RedactsSecrets()
    {
        var client = new FakeModelClient(ValidRecommendation());
        var service = new DynamicDataAiConfigurationService(client);
        const string secret = "sk-123456789012345678901234567890";

        await service.ConfigureFromRawAsync(Source(), "price", $"{{\"token\":\"{secret}\",\"items\":[{{\"price\":42}}]}}");

        Assert.DoesNotContain(secret, client.Requests.Single().UserPrompt, StringComparison.Ordinal);
        Assert.Contains("••", client.Requests.Single().UserPrompt);
    }

    [Fact]
    public async Task AiConfigurator_UnknownJsonPath_Rejected()
    {
        var client = new FakeModelClient(InvalidRecommendation(), InvalidRecommendation());
        var result = await new DynamicDataAiConfigurationService(client)
            .ConfigureFromRawAsync(Source(), "price", "{\"items\":[{\"price\":42}]}");
        Assert.False(result.IsSuccess);
        Assert.Equal(2, result.ModelRequestCount);
    }

    [Fact]
    public async Task AiConfigurator_ValidJsonPath_Previews()
    {
        var result = await new DynamicDataAiConfigurationService(new FakeModelClient(ValidRecommendation()))
            .ConfigureFromRawAsync(Source(), "price", "{\"items\":[{\"price\":42}]}");
        Assert.True(result.IsSuccess);
        Assert.Equal("$42 USD", result.RecommendedPreview);
    }

    [Fact]
    public async Task AiConfigurator_CanGenerateValidatedTransformScript()
    {
        const string recommendation = "{\"name\":\"Distance\",\"extractionType\":\"JsonPath\",\"extractionRule\":\"$.meters\",\"formatPrefix\":\"\",\"formatSuffix\":\" km\",\"transformMode\":\"script\",\"transformScript\":\"{\\\"version\\\":1,\\\"steps\\\":[{\\\"op\\\":\\\"divide\\\",\\\"value\\\":1000},{\\\"op\\\":\\\"format\\\",\\\"format\\\":\\\"0.00\\\"}]}\"}";
        var result = await new DynamicDataAiConfigurationService(new FakeModelClient(recommendation))
            .ConfigureFromRawAsync(Source(), "convert meters to kilometers", "{\"meters\":12345}");

        Assert.True(result.IsSuccess, result.Error);
        Assert.Equal(DynamicDataTransformMode.Script, result.Draft!.TransformMode);
        Assert.Equal("12.35 km", result.RecommendedPreview);
    }

    [Fact]
    public async Task AiConfigurator_RejectsUnsafeTransformScript()
    {
        const string unsafeRecommendation = "{\"name\":\"Unsafe\",\"extractionType\":\"JsonPath\",\"extractionRule\":\"$.value\",\"formatPrefix\":\"\",\"formatSuffix\":\"\",\"transformMode\":\"script\",\"transformScript\":\"{\\\"version\\\":1,\\\"steps\\\":[{\\\"op\\\":\\\"runPowerShell\\\"}]}\"}";
        var result = await new DynamicDataAiConfigurationService(new FakeModelClient(unsafeRecommendation, unsafeRecommendation))
            .ConfigureFromRawAsync(Source(), "run a command", "{\"value\":42}");

        Assert.False(result.IsSuccess);
        Assert.Equal(2, result.ModelRequestCount);
    }

    [Fact]
    public async Task AiConfigurator_DoesNotModifyHeaders()
    {
        var source = Source();
        source.Headers["Accept"] = "application/json";
        source.SecretHeaders["Authorization"] = "secret-id";
        var result = await new DynamicDataAiConfigurationService(new FakeModelClient(ValidRecommendation()))
            .ConfigureFromRawAsync(source, "price", "{\"items\":[{\"price\":42}]}");
        Assert.Equal(source.Headers, result.Draft!.Headers);
        Assert.Equal(source.SecretHeaders, result.Draft.SecretHeaders);
    }

    [Fact]
    public void WeatherPreset_London_CreatesValidSource()
    {
        var source = BuiltInDynamicDataPresetFactory.CreateWeather("London");
        Assert.Equal("https://wttr.in/London?format=j1", source.Url);
        Assert.Equal("$.current_condition[0].temp_C", source.ExtractionRule);
        Assert.Empty(source.Headers);
        Assert.Empty(source.SecretHeaders);
    }

    [Fact]
    public void AiTextCloud_NotBackgroundAuthorized_DoesNotAutoEnable()
    {
        var provider = new AiProviderConfig
        {
            ProviderId = "cloud",
            BaseUrl = "https://example.com/v1",
            SelectedModel = "model"
        };
        var source = DynamicDataDraftMaterializer.Materialize(
            [new DynamicDataDraft
            {
                DraftRef = "cloud_text",
                Kind = DynamicDataDraftKind.AiText,
                ProviderId = provider.ProviderId,
                AiPrompt = "Generate a short phrase",
                RefreshIntervalMinutes = 1
            }],
            [provider]).Sources.Single();
        Assert.False(source.AllowBackgroundCloudRequests);
        Assert.True(source.RefreshIntervalMinutes >= 15);
    }

    private static DynamicDataSource Source() => new()
    {
        Id = "source",
        Name = "Prices",
        Type = DynamicDataSourceType.Http,
        Url = "https://example.com/data",
        ExtractionType = "Raw"
    };

    private static string ValidRecommendation() =>
        "{\"name\":\"USD Price\",\"extractionType\":\"JsonPath\",\"extractionRule\":\"$.items[0].price\",\"formatPrefix\":\"$\",\"formatSuffix\":\" USD\"}";

    private static string InvalidRecommendation() =>
        "{\"name\":\"USD Price\",\"extractionType\":\"JsonPath\",\"extractionRule\":\"$.missing.price\",\"formatPrefix\":\"\",\"formatSuffix\":\"\"}";

    private static HttpResponseMessage Response(string json) => new(HttpStatusCode.OK)
    {
        Content = new StringContent(json)
    };

    private sealed class FakeModelClient(params string[] responses) : IDynamicDataAiModelClient
    {
        private readonly Queue<string> _responses = new(responses);
        public List<AiTurnRequest> Requests { get; } = new();

        public Task<string> CompleteAsync(AiTurnRequest request, CancellationToken cancellationToken)
        {
            Requests.Add(request);
            return Task.FromResult(_responses.Dequeue());
        }
    }
}
