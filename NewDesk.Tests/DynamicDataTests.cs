using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using NewDesk.Models;
using NewDesk.Services;
using NewDesk.Services.Security;
using Xunit;

namespace NewDesk.Tests;

public sealed class DynamicDataTests : IDisposable
{
    private readonly string _testRoot = Path.Combine(Path.GetTempPath(), $"NewDeskDynamicDataTests_{Guid.NewGuid():N}");

    public DynamicDataTests() => AppEnvironment.SetTestEnvironment(_testRoot);

    public void Dispose()
    {
        DynamicDataService.HttpSenderOverride = null;
        AppEnvironment.ResetToNormalEnvironment();
        if (Directory.Exists(_testRoot)) Directory.Delete(_testRoot, true);
    }

    [Fact]
    public void JsonPath_TestThenSave_PreservesExtractionType()
    {
        var source = new DynamicDataSource
        {
            Name = "JSON",
            Url = "https://example.test/data",
            ExtractionType = "JsonPath",
            ExtractionRule = "$.weather.temperature"
        };

        Assert.True(DynamicDataService.SaveSources([source]).IsSuccess);
        var reloaded = DynamicDataService.LoadSources().Single(item => item.Id == source.Id);

        Assert.Equal("JsonPath", reloaded.ExtractionType);
        Assert.Equal("$.weather.temperature", reloaded.ExtractionRule);
    }

    [Fact]
    public async Task TestSource_UsesOneHttpRequest()
    {
        int requestCount = 0;
        DynamicDataService.HttpSenderOverride = _ =>
        {
            requestCount++;
            return Task.FromResult(JsonResponse("{\"temperature\":\"18\"}"));
        };
        var source = JsonSource();

        var result = await DynamicDataService.TestSourceAsync(source);

        Assert.True(result.Success);
        Assert.Equal("18", result.Value);
        Assert.Equal(1, requestCount);
    }

    [Fact]
    public void JsonPath_SelectedTreeNode_SavesFullPath()
    {
        const string raw = "{\"weather\":{\"daily\":[{\"temperature\":18}]}}";
        Assert.True(JsonPathExtractor.TryExtract(raw, "$.weather.daily[0].temperature", out var value));
        Assert.Equal("18", value);
    }

    [Fact]
    public async Task TestSource_Error_NotReportedSuccess()
    {
        DynamicDataService.HttpSenderOverride = _ => Task.FromResult(JsonResponse("{\"other\":1}"));
        var result = await DynamicDataService.TestSourceAsync(JsonSource());

        Assert.False(result.Success);
        Assert.Contains("JsonPath", result.Error);
    }

    [Fact]
    public async Task TestSource_AppliesSafeScriptBeforePrefixAndSuffix()
    {
        DynamicDataService.HttpSenderOverride = _ => Task.FromResult(JsonResponse("{\"distance\":12345}"));
        var source = new DynamicDataSource
        {
            Name = "distance",
            Url = "https://example.test/data",
            ExtractionType = "JsonPath",
            ExtractionRule = "$.distance",
            TransformMode = DynamicDataTransformMode.Script,
            TransformScript = "{\"version\":1,\"steps\":[{\"op\":\"divide\",\"value\":1000},{\"op\":\"format\",\"format\":\"0.00\"}]}",
            FormatPrefix = "距离：",
            FormatSuffix = " km"
        };

        var result = await DynamicDataService.TestSourceAsync(source);

        Assert.True(result.Success, result.Error);
        Assert.Equal("距离：12.35 km", result.Value);
    }

    [Fact]
    public void SafeTransformScript_SupportsTextAndNumericOperations()
    {
        const string script = "{\"version\":1,\"steps\":[{\"op\":\"trim\"},{\"op\":\"replace\",\"old\":\",\",\"new\":\"\"},{\"op\":\"divide\",\"value\":100},{\"op\":\"round\",\"digits\":1},{\"op\":\"suffix\",\"text\":\"%\"}]}";

        var result = DynamicValueTransformService.Apply(" 1,234 ", DynamicDataTransformMode.Script, script);

        Assert.True(result.IsSuccess, result.Error);
        Assert.Equal("12.3%", result.Value);
    }

    [Theory]
    [InlineData("{\"version\":1,\"steps\":[{\"op\":\"runPowerShell\"}]}")]
    [InlineData("{\"version\":1,\"steps\":[{\"op\":\"divide\",\"value\":0}]}")]
    [InlineData("not-json")]
    public void SafeTransformScript_RejectsUnsafeOrInvalidSteps(string script)
    {
        var result = DynamicValueTransformService.Apply("100", DynamicDataTransformMode.Script, script);

        Assert.False(result.IsSuccess);
        Assert.NotEmpty(result.Error);
    }

    [Theory]
    [InlineData("unit")]
    [InlineData("percent")]
    [InlineData("replace")]
    [InlineData("regex")]
    [InlineData("math")]
    [InlineData("number")]
    [InlineData("affix")]
    [InlineData("case")]
    public void BuiltInTransformTemplates_AreExecutable(string template)
    {
        string script = DynamicValueTransformService.GetTemplate(template);

        var result = DynamicValueTransformService.Apply("1000", DynamicDataTransformMode.Script, script);

        Assert.True(result.IsSuccess, result.Error);
    }

    [Fact]
    public void TransformConfiguration_SaveAndReload_PreservesModeAndScript()
    {
        var source = JsonSource();
        source.TransformMode = DynamicDataTransformMode.Script;
        source.TransformScript = "{\"version\":1,\"steps\":[{\"op\":\"multiply\",\"value\":100}]}";

        Assert.True(DynamicDataService.SaveSources([source]).IsSuccess);
        var reloaded = DynamicDataService.LoadSources().Single(item => item.Id == source.Id);

        Assert.Equal(DynamicDataTransformMode.Script, reloaded.TransformMode);
        Assert.Equal(source.TransformScript, reloaded.TransformScript);
    }

    [Fact]
    public void RealtimeConfiguration_SaveAndReload_PreservesTransportAndInterval()
    {
        var source = JsonSource();
        source.UpdateMode = DynamicDataUpdateMode.WebSocket;
        source.RefreshIntervalSeconds = 3;
        source.WebSocketSubscribeMessage = "{\"type\":\"subscribe\"}";

        Assert.True(DynamicDataService.SaveSources([source]).IsSuccess);
        var reloaded = DynamicDataService.LoadSources().Single(item => item.Id == source.Id);

        Assert.Equal(DynamicDataUpdateMode.WebSocket, reloaded.UpdateMode);
        Assert.Equal(3, reloaded.RefreshIntervalSeconds);
        Assert.Equal(source.WebSocketSubscribeMessage, reloaded.WebSocketSubscribeMessage);
    }

    [Fact]
    public async Task RuntimeHttpFetch_UsesConditionalRequestAndKeepsCachedValueOn304()
    {
        int requests = 0;
        bool sentEtag = false;
        DynamicDataService.HttpSenderOverride = request =>
        {
            requests++;
            if (requests == 1)
            {
                var response = JsonResponse("{\"temperature\":\"18\"}");
                response.Headers.ETag = new EntityTagHeaderValue("\"weather-v1\"");
                return Task.FromResult(response);
            }

            sentEtag = request.Headers.IfNoneMatch.Any(tag => tag.Tag == "\"weather-v1\"");
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotModified));
        };
        var source = JsonSource();

        var first = await DynamicDataService.FetchRuntimeValueAsync(source);
        var second = await DynamicDataService.FetchRuntimeValueAsync(source);

        Assert.True(first.Success);
        Assert.Equal("18", first.Value);
        Assert.True(second.Success);
        Assert.True(second.NotModified);
        Assert.Equal("18", second.Value);
        Assert.True(sentEtag);
    }

    [Fact]
    public void PushPayload_UsesSameExtractionAndSafeTransformPipeline()
    {
        var source = JsonSource();
        source.TransformMode = DynamicDataTransformMode.Script;
        source.TransformScript = "{\"version\":1,\"steps\":[{\"op\":\"multiply\",\"value\":2}]}";
        source.FormatSuffix = "°";

        var result = DynamicDataService.ProcessRuntimePayload(source, "{\"temperature\":\"18\"}");

        Assert.True(result.Success, result.Error);
        Assert.Equal("36°", result.Value);
    }

    [Fact]
    public async Task RealtimeCoordinator_SharesOneRequestAcrossElements()
    {
        int requests = 0;
        DynamicDataService.HttpSenderOverride = _ =>
        {
            Interlocked.Increment(ref requests);
            return Task.FromResult(JsonResponse("{\"temperature\":\"18\"}"));
        };
        var source = JsonSource();
        source.RefreshIntervalSeconds = 30;
        var state = new WallpaperState
        {
            TextElements =
            [
                new TextElementState { DynamicType = "DataSource", DataSourceId = source.Id },
                new TextElementState { DynamicType = "DataSource", DataSourceId = source.Id }
            ]
        };
        var published = new TaskCompletionSource<WallpaperRenderContext>(TaskCreationOptions.RunContinuationsAsynchronously);
        using var coordinator = new DynamicDataRefreshCoordinator(state, [source]);
        coordinator.ContextChanged += context => published.TrySetResult(context);

        coordinator.Start();
        Task completed = await Task.WhenAny(published.Task, Task.Delay(TimeSpan.FromSeconds(3)));

        Assert.Same(published.Task, completed);
        WallpaperRenderContext context = await published.Task;
        Assert.Equal("18", context.DataSourceValues[source.Id]);
        Assert.Equal(1, requests);
    }

    [Fact]
    public async Task SecretHeader_TestUsesSecretHeader()
    {
        const string secretId = "dynamic_test_auth";
        SecretStorageService.SaveSecret(secretId, "Bearer test-token");
        string? capturedAuthorization = null;
        DynamicDataService.HttpSenderOverride = request =>
        {
            capturedAuthorization = string.Join(" ", request.Headers.GetValues("Authorization"));
            return Task.FromResult(JsonResponse("{\"temperature\":\"18\"}"));
        };
        var source = JsonSource();
        source.SecretHeaders["Authorization"] = secretId;

        var result = await DynamicDataService.TestSourceAsync(source);

        Assert.True(result.Success);
        Assert.Equal("Bearer test-token", capturedAuthorization);
    }

    private static DynamicDataSource JsonSource() => new()
    {
        Name = "weather",
        Url = "https://example.test/data",
        ExtractionType = "JsonPath",
        ExtractionRule = "$.temperature"
    };

    private static HttpResponseMessage JsonResponse(string json) => new(HttpStatusCode.OK)
    {
        Content = new StringContent(json)
    };
}
