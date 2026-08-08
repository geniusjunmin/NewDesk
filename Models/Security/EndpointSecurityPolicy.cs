using System;
using NewDesk.Services.Security;

namespace NewDesk.Models.Security;

public static class EndpointSecurityPolicy
{
    public static void ValidateEndpoint(string url, bool transmitsSecrets)
    {
        if (string.IsNullOrWhiteSpace(url))
        {
            throw new InvalidOperationException("API Endpoint 地址不能为空。");
        }

        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri))
        {
            throw new InvalidOperationException($"API Endpoint 地址 '{url}' 格式不正确。");
        }

        string scheme = uri.Scheme.ToLowerInvariant();
        if (scheme != "http" && scheme != "https" && scheme != "ws" && scheme != "wss")
        {
            throw new InvalidOperationException($"不支持的 Endpoint Scheme '{scheme}'。仅支持 http、https、ws 与 wss 协议。");
        }

        bool isLocal = NetworkEndpointClassifier.IsLocalEndpoint(url);

        if (!isLocal && transmitsSecrets && (scheme == "http" || scheme == "ws"))
        {
            throw new InvalidOperationException($"为了保护您的 API Key 与机密 Header，远程 Endpoint ({uri.Host}) 必须使用 HTTPS 或 WSS。禁用不安全的明文传输。");
        }
    }
}
