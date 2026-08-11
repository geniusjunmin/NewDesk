using System;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using NewDesk.Models.DynamicData;
using NewDesk.Models.Security;

namespace NewDesk.Services.WebCapture;

public sealed class PublicApiVerificationResult
{
    public bool Success { get; init; }
    public bool NeedsAuthentication { get; init; }
    public bool ValueChanged { get; init; }
    public string Value { get; init; } = string.Empty;
    public string Error { get; init; } = string.Empty;
}

public sealed class PublicApiVerificationService
{
    public const int MaxJsonCharacters = 1024 * 1024;
    private static readonly HttpClient SharedPublicClient = new() { Timeout = TimeSpan.FromSeconds(10) };
    private readonly HttpClient _httpClient;

    public PublicApiVerificationService(HttpClient? httpClient = null)
    {
        _httpClient = httpClient ?? SharedPublicClient;
    }

    public async Task<PublicApiVerificationResult> VerifyAsync(
        DynamicExtractionRecipe recipe,
        string selectedValue,
        CancellationToken cancellationToken = default)
    {
        if (recipe.AcquisitionKind != DynamicDataAcquisitionKind.HttpApi ||
            recipe.ExtractionKind != DynamicDataExtractionKind.JsonPath ||
            string.IsNullOrWhiteSpace(recipe.JsonPath))
            return Failure("公开 API 验证方案不完整。");
        if (WebCaptureUrlSecurity.ContainsSensitiveQuery(recipe.RequestUrl))
            return Failure("请求地址包含疑似令牌或密钥参数，不能保存为公开 API。");

        try
        {
            EndpointSecurityPolicy.ValidateEndpoint(recipe.RequestUrl, transmitsSecrets: false);
            using var request = new HttpRequestMessage(HttpMethod.Get, recipe.RequestUrl);
            request.Headers.UserAgent.ParseAdd($"NewDesk/{AppVersionService.Version}");
            using HttpResponseMessage response = await _httpClient.SendAsync(
                request,
                HttpCompletionOption.ResponseHeadersRead,
                cancellationToken);
            if (response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
                return new PublicApiVerificationResult
                {
                    NeedsAuthentication = true,
                    Error = "该接口需要登录或授权，不能保存为公开 API。"
                };
            if (!response.IsSuccessStatusCode)
                return Failure($"公开验证请求失败：HTTP {(int)response.StatusCode}。");
            if (response.Content.Headers.ContentLength > MaxJsonCharacters * 4L)
                return Failure("公开 API 响应超过安全大小限制。");

            string json = await ReadBoundedAsync(response.Content, cancellationToken);
            if (!JsonPathExtractor.TryExtract(json, recipe.JsonPath, out string value))
                return Failure("公开验证响应中未找到原 JSONPath。");

            bool changed = !SelectedValueNormalizer.AreEquivalent(selectedValue, value);
            return new PublicApiVerificationResult
            {
                Success = true,
                Value = value,
                ValueChanged = changed
            };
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

    private static async Task<string> ReadBoundedAsync(HttpContent content, CancellationToken cancellationToken)
    {
        await using Stream stream = await content.ReadAsStreamAsync(cancellationToken);
        using var reader = new StreamReader(stream, Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
        var builder = new StringBuilder();
        var buffer = new char[8192];
        while (true)
        {
            int read = await reader.ReadAsync(buffer.AsMemory(), cancellationToken);
            if (read == 0) break;
            if (builder.Length + read > MaxJsonCharacters)
                throw new InvalidDataException("公开 API 响应超过安全大小限制。");
            builder.Append(buffer, 0, read);
        }
        return builder.ToString();
    }

    private static PublicApiVerificationResult Failure(string error) => new() { Error = error };
}
