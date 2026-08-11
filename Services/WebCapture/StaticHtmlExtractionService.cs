using System;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using AngleSharp.Dom;
using AngleSharp.Html.Parser;
using NewDesk.Models.DynamicData;
using NewDesk.Models.Security;

namespace NewDesk.Services.WebCapture;

public sealed class StaticHtmlExtractionResult
{
    public bool Success { get; init; }
    public string Value { get; init; } = string.Empty;
    public string Error { get; init; } = string.Empty;
    public int? LastWorkingSelectorIndex { get; init; }
    public int MatchCount { get; init; }
}

public sealed partial class StaticHtmlExtractionService
{
    public const int MaxHtmlCharacters = 2 * 1024 * 1024;
    private static readonly HttpClient SharedHttpClient = new() { Timeout = TimeSpan.FromSeconds(15) };
    private readonly HttpClient _httpClient;

    public StaticHtmlExtractionService(HttpClient? httpClient = null)
    {
        _httpClient = httpClient ?? SharedHttpClient;
    }

    public async Task<StaticHtmlExtractionResult> ExtractAsync(
        DynamicExtractionRecipe recipe,
        CancellationToken cancellationToken = default) =>
        await ExtractFromUrlAsync(recipe, expectedValue: null, cancellationToken);

    public async Task<StaticHtmlExtractionResult> ExtractExpectedAsync(
        DynamicExtractionRecipe recipe,
        string expectedValue,
        CancellationToken cancellationToken = default) =>
        await ExtractFromUrlAsync(recipe, expectedValue, cancellationToken);

    private async Task<StaticHtmlExtractionResult> ExtractFromUrlAsync(
        DynamicExtractionRecipe recipe,
        string? expectedValue,
        CancellationToken cancellationToken)
    {
        if (recipe.AcquisitionKind != DynamicDataAcquisitionKind.StaticHtml)
            return Failure("该方案不是静态 HTML 获取方式。");

        try
        {
            EndpointSecurityPolicy.ValidateEndpoint(recipe.RequestUrl, transmitsSecrets: false);
            using var request = new HttpRequestMessage(HttpMethod.Get, recipe.RequestUrl);
            request.Headers.UserAgent.ParseAdd($"NewDesk/{AppVersionService.Version}");
            using HttpResponseMessage response = await _httpClient.SendAsync(
                request,
                HttpCompletionOption.ResponseHeadersRead,
                cancellationToken);
            response.EnsureSuccessStatusCode();
            if (response.Content.Headers.ContentLength > MaxHtmlCharacters * 4L)
                return Failure("网页内容超过静态提取的安全大小限制。");

            string html = await ReadBoundedHtmlAsync(response.Content, cancellationToken);
            return await ExtractFromHtmlAsync(html, recipe, expectedValue, cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            return Failure(ex.Message);
        }
    }

    public async Task<StaticHtmlExtractionResult> ExtractFromHtmlAsync(
        string html,
        DynamicExtractionRecipe recipe,
        string? expectedValue = null,
        CancellationToken cancellationToken = default)
    {
        if (html.Length > MaxHtmlCharacters) return Failure("网页内容超过静态提取的安全大小限制。");
        if (recipe.ExtractionKind is not (DynamicDataExtractionKind.CssText or DynamicDataExtractionKind.CssAttribute))
            return Failure("静态 HTML 提取只支持文字或属性选择器。");
        if (recipe.CssSelectors == null || recipe.CssSelectors.Count == 0)
            return Failure("静态 HTML 提取方案没有 CSS 选择器。");

        var parser = new HtmlParser();
        IDocument document = await parser.ParseDocumentAsync(html, cancellationToken);
        string? normalizedExpected = expectedValue == null ? null : Normalize(expectedValue);

        for (int index = 0; index < recipe.CssSelectors.Count; index++)
        {
            string selector = recipe.CssSelectors[index];
            if (string.IsNullOrWhiteSpace(selector)) continue;
            IHtmlCollection<IElement> elements;
            try
            {
                elements = document.QuerySelectorAll(selector);
            }
            catch
            {
                continue;
            }

            var values = elements
                .Select(element => ExtractElementValue(element, recipe))
                .Where(value => value != null)
                .Select(value => Normalize(value!))
                .Where(value => value.Length > 0)
                .ToList();
            if (values.Count == 0) continue;

            if (normalizedExpected != null)
            {
                var matching = values.Where(value => string.Equals(value, normalizedExpected, StringComparison.Ordinal)).ToList();
                if (matching.Count != 1) continue;
                return Success(matching[0], index, elements.Length);
            }

            return Success(values[0], index, elements.Length);
        }

        return Failure("所有 CSS 选择器均未找到可用数据。");
    }

    private static string? ExtractElementValue(IElement element, DynamicExtractionRecipe recipe) =>
        recipe.ExtractionKind == DynamicDataExtractionKind.CssAttribute
            ? element.GetAttribute(recipe.AttributeName ?? string.Empty)
            : element.TextContent;

    public static string Normalize(string value) => WhitespaceRegex().Replace(value, " ").Trim();

    private static async Task<string> ReadBoundedHtmlAsync(HttpContent content, CancellationToken cancellationToken)
    {
        await using Stream stream = await content.ReadAsStreamAsync(cancellationToken);
        using var reader = new StreamReader(stream, Encoding.UTF8, detectEncodingFromByteOrderMarks: true, leaveOpen: false);
        var buffer = new char[8192];
        var builder = new StringBuilder();
        while (true)
        {
            int read = await reader.ReadAsync(buffer.AsMemory(), cancellationToken);
            if (read == 0) break;
            if (builder.Length + read > MaxHtmlCharacters)
                throw new InvalidDataException("网页内容超过静态提取的安全大小限制。");
            builder.Append(buffer, 0, read);
        }
        return builder.ToString();
    }

    private static StaticHtmlExtractionResult Success(string value, int index, int matchCount) => new()
    {
        Success = true,
        Value = value,
        LastWorkingSelectorIndex = index,
        MatchCount = matchCount
    };

    private static StaticHtmlExtractionResult Failure(string error) => new() { Error = error };

    [GeneratedRegex(@"\s+")]
    private static partial Regex WhitespaceRegex();
}
