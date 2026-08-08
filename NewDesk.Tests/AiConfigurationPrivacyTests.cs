using System.IO;
using System.Text.Json;
using NewDesk.Models;
using NewDesk.Models.Ai;
using NewDesk.Services.Ai.Configuration;
using NewDesk.Services.Ai;
using NewDesk.Services;
using Xunit;

namespace NewDesk.Tests;

public sealed class AiConfigurationPrivacyTests : IDisposable
{
    private readonly string _testRoot = Path.Combine(Path.GetTempPath(), $"NewDeskAiConfigPrivacy_{Guid.NewGuid():N}");

    public AiConfigurationPrivacyTests() => AppEnvironment.SetTestEnvironment(_testRoot);

    public void Dispose()
    {
        AppEnvironment.ResetToNormalEnvironment();
        if (Directory.Exists(_testRoot)) Directory.Delete(_testRoot, recursive: true);
    }

    [Fact]
    public void Snapshot_DoesNotContainSecretId()
    {
        string json = BuildSensitiveSnapshotJson();
        Assert.DoesNotContain("provider-secret-id", json, StringComparison.Ordinal);
        Assert.DoesNotContain("dynamic-secret-id", json, StringComparison.Ordinal);
        Assert.DoesNotContain("SecretId", json, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Snapshot_DoesNotContainApiKey()
    {
        Assert.DoesNotContain("sk-private-value", BuildSensitiveSnapshotJson(), StringComparison.Ordinal);
    }

    [Fact]
    public void Snapshot_DoesNotContainMasterPassword()
    {
        string json = BuildSensitiveSnapshotJson();
        Assert.DoesNotContain("MasterPassword", json, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("allpaw", json, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Snapshot_DoesNotContainLocalFilePath()
    {
        string json = BuildSensitiveSnapshotJson();
        Assert.DoesNotContain(@"C:\Users\Alice", json, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("private.jpg", json, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void OneTimeGrant_DoesNotBypassClipboardPolicy()
    {
        var provider = new AiProviderConfig { BaseUrl = "http://localhost:11434/v1" };
        Assert.Throws<InvalidOperationException>(() => AiPrivacyGuard.ValidateRequest(
            provider,
            DataSensitivity.Personal,
            AiDataCategory.Clipboard,
            "clipboard",
            AiDataCategory.Clipboard));
    }

    [Fact]
    public void ImageAnalysisMetadata_DoesNotContainPathOrBytes()
    {
        var metadata = AiWallpaperDesignService.BuildImageMetadata(new WallpaperImageAnalysisResult
        {
            Width = 1920,
            Height = 1080,
            TopDominantColors = ["#112233"],
            SafeTextZones = [new WallpaperSafeTextZone { Name = "TopLeft", Brightness = 0.2, EdgeDensity = 0.1 }]
        });
        Assert.DoesNotContain(@"C:\", metadata, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("base64", metadata, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("filename", metadata, StringComparison.OrdinalIgnoreCase);
    }

    private static string BuildSensitiveSnapshotJson()
    {
        var provider = new AiProviderConfig
        {
            ProviderId = "provider-1",
            Name = "Local AI",
            BaseUrl = "http://localhost:11434/v1",
            SecretId = "provider-secret-id",
            SelectedModel = "model"
        };
        var dynamicSource = new DynamicDataSource
        {
            Id = "source-1",
            Name = "Prices",
            Url = @"C:\Users\Alice\private.json",
            Headers = { ["X-API-Key"] = "sk-private-value" },
            SecretHeaders = { ["Authorization"] = "dynamic-secret-id" }
        };
        var wallpaper = new WallpaperState
        {
            Name = "Private",
            BackgroundImagePath = @"C:\Users\Alice\Pictures\private.jpg"
        };

        var snapshot = AiConfigurationSnapshotBuilder.Build(new AppSettings(), [wallpaper], [dynamicSource], [provider]);
        return JsonSerializer.Serialize(snapshot);
    }
}
