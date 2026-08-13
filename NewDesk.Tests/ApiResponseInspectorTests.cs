using System.Net;
using System.Net.Http;
using NewDesk.Models;
using NewDesk.Models.DynamicData;
using NewDesk.Services;
using NewDesk.Services.DynamicData;
using Xunit;

namespace NewDesk.Tests;

public sealed class ApiResponseInspectorTests : IDisposable
{
    public void Dispose() => DynamicDataService.HttpSenderOverride = null;

    [Fact]
    public void JsonResponse_BuildsSelectableNestedFieldWithFullPath()
    {
        ApiResponseInspectionResult result = ApiResponseInspector.Inspect(
            "{\"weather\":{\"daily\":[{\"temperature\":18}]}}",
            "application/json");

        ApiResponseField field = Flatten(result.Fields).Single(item => item.Name == "temperature");

        Assert.Equal(ApiResponseFormat.Json, result.Format);
        Assert.True(field.IsSelectable);
        Assert.Equal("$.weather.daily[0].temperature", field.Rule);
        Assert.Equal("18", field.Preview);
    }

    [Fact]
    public void JsonResponse_QuotesPropertyNamesThatAreNotDotSafe()
    {
        ApiResponseInspectionResult result = ApiResponseInspector.Inspect(
            "{\"price.current\":{\"GBP value\":12.5}}",
            "application/json");

        ApiResponseField field = Flatten(result.Fields).Single(item => item.Name == "GBP value");

        Assert.Equal("$['price.current']['GBP value']", field.Rule);
        Assert.True(JsonPathExtractor.TryExtract("{\"price.current\":{\"GBP value\":12.5}}", field.Rule, out string value));
        Assert.Equal("12.5", value);
    }

    [Fact]
    public void XmlResponse_BuildsXPathAndRuntimeExtractsIt()
    {
        const string xml = "<weather><current unit=\"C\"><temperature>18</temperature></current></weather>";
        ApiResponseInspectionResult result = ApiResponseInspector.Inspect(xml, "application/xml");
        ApiResponseField field = Flatten(result.Fields).Single(item => item.Name == "temperature");

        Assert.Equal(ApiResponseFormat.Xml, result.Format);
        Assert.Equal("/*[local-name()='weather'][1]/*[local-name()='current'][1]/*[local-name()='temperature'][1]", field.Rule);
        Assert.True(ApiResponseInspector.TryExtractXml(xml, field.Rule, out string value));
        Assert.Equal("18", value);
    }

    [Fact]
    public void NamespacedXmlResponse_SelectedPathStillExtractsValue()
    {
        const string xml = "<feed xmlns=\"urn:example\"><entry><price>88</price></entry></feed>";
        ApiResponseInspectionResult result = ApiResponseInspector.Inspect(xml, "application/xml");
        ApiResponseField field = Flatten(result.Fields).Single(item => item.Name == "price");

        Assert.True(ApiResponseInspector.TryExtractXml(xml, field.Rule, out string value));
        Assert.Equal("88", value);
    }

    [Fact]
    public void HtmlResponse_BuildsCssSelectorAndRuntimeExtractsIt()
    {
        const string html = "<html><body><main><span id=\"price\"> 42.50 </span></main></body></html>";
        ApiResponseInspectionResult result = ApiResponseInspector.Inspect(html, "text/html");
        ApiResponseField field = result.Fields.Single(item => item.Preview == "42.50");

        Assert.Equal(ApiResponseFormat.Html, result.Format);
        Assert.Equal("[id=\"price\"]", field.Rule);
        Assert.True(ApiResponseInspector.TryExtractHtml(html, [field.Rule], null, out string value));
        Assert.Equal("42.50", value);
    }

    [Fact]
    public void PlainTextResponse_BuildsKeyValueRegex()
    {
        const string text = "temperature: 18\nstatus=ok";
        ApiResponseInspectionResult result = ApiResponseInspector.Inspect(text, "text/plain");
        ApiResponseField field = result.Fields.Single(item => item.Name == "temperature");

        ExtractionResult extraction = DynamicDataService.Extract(text, "Regex", field.Rule);

        Assert.Equal(ApiResponseFormat.Text, result.Format);
        Assert.True(extraction.IsSuccess);
        Assert.Equal("18", extraction.Value);
    }

    [Theory]
    [InlineData(DynamicDataExtractionKind.XmlPath, "/root[1]/value[1]")]
    [InlineData(DynamicDataExtractionKind.CssText, "#price")]
    public async Task SelectedRules_AreUsedByHttpRuntime(
        DynamicDataExtractionKind kind,
        string rule)
    {
        string content = kind == DynamicDataExtractionKind.XmlPath
            ? "<root><value>77</value></root>"
            : "<html><body><span id=\"price\">77</span></body></html>";
        DynamicDataService.HttpSenderOverride = _ => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(content)
        });
        var recipe = new DynamicExtractionRecipe
        {
            AcquisitionKind = DynamicDataAcquisitionKind.HttpApi,
            ExtractionKind = kind,
            RequestUrl = "https://example.test/data",
            XmlPath = kind == DynamicDataExtractionKind.XmlPath ? rule : null,
            CssSelectors = kind == DynamicDataExtractionKind.CssText ? [rule] : []
        };
        var source = new DynamicDataSource { Name = "test", Recipe = recipe };

        DynamicDataTestResult result = await DynamicDataService.TestSourceAsync(source);

        Assert.True(result.Success, result.Error);
        Assert.Equal("77", result.Value);
    }

    [Fact]
    public async Task AnalyzeRequest_ReturnsDetectedFieldsWithoutNeedingExtractionRule()
    {
        DynamicDataService.HttpSenderOverride = _ => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("{\"price\":123}", null, "application/json")
        });
        var source = new DynamicDataSource
        {
            Recipe = new DynamicExtractionRecipe
            {
                AcquisitionKind = DynamicDataAcquisitionKind.HttpApi,
                ExtractionKind = DynamicDataExtractionKind.Raw,
                RequestUrl = "https://example.test/data"
            }
        };

        OperationResult<ApiResponseInspectionResult> result = await DynamicDataService.InspectHttpResponseAsync(source);

        Assert.True(result.IsSuccess, result.Message);
        Assert.Equal("$.price", Flatten(result.Value!.Fields).Single(item => item.Name == "price").Rule);
    }

    private static IEnumerable<ApiResponseField> Flatten(IEnumerable<ApiResponseField> fields)
    {
        foreach (ApiResponseField field in fields)
        {
            yield return field;
            foreach (ApiResponseField child in Flatten(field.Children)) yield return child;
        }
    }
}
