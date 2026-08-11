using System.Text.Json;
using NewDesk.Services.WebCapture;
using Xunit;

namespace NewDesk.Tests;

public sealed class WebCaptureSecurityTests
{
    [Theory]
    [InlineData("https://example.test/path")]
    [InlineData("http://localhost:8080/value")]
    [InlineData("example.test/value")]
    public void NavigationPolicy_AllowsOnlyHttpAndHttpsExamples(string input)
    {
        Assert.True(WebNavigationPolicy.TryNormalizeHttpUrl(input, out Uri? uri));
        Assert.NotNull(uri);
        Assert.True(uri!.Scheme is "http" or "https");
    }

    [Theory]
    [InlineData("javascript:alert(1)")]
    [InlineData("file:///C:/secret.txt")]
    [InlineData("data:text/plain,value")]
    [InlineData("edge://settings")]
    [InlineData("devtools://devtools")]
    [InlineData("about:blank")]
    [InlineData("newdesk://capture")]
    public void NavigationPolicy_RejectsForbiddenSchemes(string input)
    {
        Assert.False(WebNavigationPolicy.IsAllowed(input));
    }

    [Fact]
    public void SelectionMessage_ParsesBoundedMetadata()
    {
        string json = ValidSelectionJson();

        WebSelectionParseResult result = WebSelectionMessageParser.Parse(
            json,
            "https://prices.example.test/frame",
            "https://prices.example.test/page");

        Assert.True(result.IsSuccess, result.Error);
        Assert.NotNull(result.Selection);
        Assert.Equal("£1,234.56", result.Selection!.SelectedText);
        Assert.Equal("span", result.Selection.TagName);
        Assert.Equal("price", result.Selection.AttributeCandidates["id"]);
        Assert.Equal(2, result.Selection.SelectorCandidates.Count);
        Assert.Equal(120, result.Selection.BoundingRect.X);
    }

    [Fact]
    public void SelectionMessage_RejectsCrossOriginFrame()
    {
        WebSelectionParseResult result = WebSelectionMessageParser.Parse(
            ValidSelectionJson(),
            "https://untrusted.example/frame",
            "https://prices.example.test/page");

        Assert.False(result.IsSuccess);
        Assert.Contains("非当前页面来源", result.Error);
    }

    [Fact]
    public void SelectionMessage_RejectsPayloadOver64Kb()
    {
        string json = JsonSerializer.Serialize(new
        {
            type = "elementSelected",
            pageUrl = "https://prices.example.test/page",
            tagName = "span",
            text = new string('x', WebSelectionMessageParser.MaxMessageBytes)
        });

        WebSelectionParseResult result = WebSelectionMessageParser.Parse(
            json,
            "https://prices.example.test/page",
            "https://prices.example.test/page");

        Assert.False(result.IsSuccess);
        Assert.Contains("64 KB", result.Error);
    }

    [Theory]
    [InlineData("password", "")]
    [InlineData("text", "current-password")]
    [InlineData("text", "new-password")]
    public void PasswordField_IsRejected(string type, string autocomplete)
    {
        string json = JsonSerializer.Serialize(new
        {
            type = "elementSelected",
            pageUrl = "https://prices.example.test/page",
            tagName = "input",
            text = "",
            attributes = new Dictionary<string, string>
            {
                ["type"] = type,
                ["autocomplete"] = autocomplete
            }
        });

        WebSelectionParseResult result = WebSelectionMessageParser.Parse(
            json,
            "https://prices.example.test/page",
            "https://prices.example.test/page");

        Assert.False(result.IsSuccess);
        Assert.Contains("密码字段", result.Error);
    }

    [Theory]
    [InlineData("cookie")]
    [InlineData("localStorage")]
    [InlineData("sessionStorage")]
    [InlineData("outerHtml")]
    [InlineData("authorization")]
    [InlineData("csrfToken")]
    public void SensitiveMetadataProperty_IsRejected(string propertyName)
    {
        var payload = new Dictionary<string, object?>
        {
            ["type"] = "elementSelected",
            ["pageUrl"] = "https://prices.example.test/page",
            ["tagName"] = "span",
            ["text"] = "123",
            [propertyName] = "secret"
        };

        WebSelectionParseResult result = WebSelectionMessageParser.Parse(
            JsonSerializer.Serialize(payload),
            "https://prices.example.test/page",
            "https://prices.example.test/page");

        Assert.False(result.IsSuccess);
        Assert.Contains("敏感字段", result.Error);
    }

    [Fact]
    public void FixedSelectionScript_DoesNotReadBrowserSecretsOrFullHtml()
    {
        string script = WebSelectionScriptProvider.LoadFixedScript();

        Assert.DoesNotContain("document.cookie", script, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("localStorage", script, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("sessionStorage", script, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("outerHTML", script, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("element.value", script, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("target.value", script, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("selectionMode", script);
        Assert.Contains("event.preventDefault()", script);
        Assert.Contains("window.chrome.webview.postMessage(payload)", script);
    }

    private static string ValidSelectionJson() => JsonSerializer.Serialize(new
    {
        type = "elementSelected",
        pageUrl = "https://prices.example.test/page",
        pageTitle = "Market Price",
        tagName = "span",
        text = "£1,234.56",
        innerText = "£1,234.56",
        attributes = new Dictionary<string, string>
        {
            ["id"] = "price",
            ["class"] = "current-price"
        },
        selectorCandidates = new[] { "#price", ".market .current-price" },
        xpathFallback = "/html[1]/body[1]/span[1]",
        rect = new { x = 120, y = 80, width = 160, height = 32 },
        nearbyText = "GBP / USD £1,234.56",
        parentTag = "div"
    });
}
