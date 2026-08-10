using NewDesk.Models.Ai;
using NewDesk.Models.Ai.Configuration;
using NewDesk.Services.Ai;
using NewDesk.Services.Ai.Configuration;
using Xunit;

namespace NewDesk.Tests;

public sealed class AiConfigurationSchemaTests
{
    [Fact]
    public void Planner_FirstPrompt_ContainsNestedSchema()
    {
        var request = Request();

        string prompt = AiConfigurationPromptBuilder.BuildUserPrompt(request);

        Assert.Contains("Exact JSON Schema", prompt);
        Assert.Contains("\"settings\"", prompt);
        Assert.Contains("\"background\"", prompt);
        Assert.Contains("\"elements\"", prompt);
        Assert.Contains("\"dynamicDataDrafts\"", prompt);
        Assert.Contains("\"dataSourceRef\"", prompt);
        Assert.Contains("\"draftRef\"", prompt);
        Assert.Contains("\"linearGradient\"", prompt);
        Assert.Contains("\"bottomRight\"", prompt);
        Assert.Contains("provider-1", prompt);
        Assert.Contains("model-1", prompt);
        Assert.Contains("existing-weather", prompt);
        Assert.Contains("Installed font allowlist", prompt);
    }

    [Fact]
    public async Task Planner_RepairPrompt_PreservesOriginalIntentAndSchema()
    {
        var client = new CapturingClient("not json", ValidJson());
        var planner = new AiConfigurationPlanner(client);

        var result = await planner.PlanAsync(Request());

        Assert.True(result.IsSuccess);
        Assert.Equal(2, client.Requests.Count);
        string repair = client.Requests[1].UserPrompt;
        Assert.Contains("Use a quiet dark desktop", repair);
        Assert.Contains("Exact JSON Schema", repair);
        Assert.Contains("\"dataSourceRef\"", repair);
        Assert.Contains("provider-1", repair);
        Assert.Contains("model-1", repair);
        Assert.Contains("existing-weather", repair);
        Assert.Contains("not json", repair);
    }

    [Fact]
    public void DarkThemeOnly_DoesNotIncludeWallpaperMetadata()
    {
        AiConfigurationRequest request = Request();
        request.UserIntent = "Use dark theme only";
        request.IncludeWallpaper = false;
        request.IncludeDynamicData = false;
        request.Snapshot.Wallpapers = [new AiWallpaperMetadata { Name = "Private Wallpaper Name" }];
        request.Snapshot.WallpaperCount = 1;
        request.Snapshot.CurrentWallpaperName = "Private Wallpaper Name";
        request.Snapshot.DynamicDataSources = [new AiDynamicDataMetadata { Id = "private-source", Name = "Private Feed" }];
        request.Snapshot = AiConfigurationSnapshotFilter.ForRequest(request.Snapshot, false, false);

        string prompt = AiConfigurationPromptBuilder.BuildUserPrompt(request);

        Assert.DoesNotContain("Private Wallpaper Name", prompt);
        Assert.DoesNotContain("private-source", prompt);
        Assert.DoesNotContain("Private Feed", prompt);
        Assert.Contains("\"wallpaperCount\":0", prompt);
        Assert.Contains("\"dynamicDataSources\":[]", prompt);
    }

    private static AiConfigurationRequest Request() => new()
    {
        UserIntent = "Use a quiet dark desktop",
        Mode = AiSetupMode.SmartApply,
        IncludeWallpaper = true,
        IncludeDynamicData = true,
        Snapshot = new AiConfigurationSnapshot
        {
            Providers =
            [
                new AiProviderMetadata
                {
                    ProviderId = "provider-1",
                    SelectedModel = "model-1",
                    IsEnabled = true,
                    Kind = AiProviderKind.OpenAICompatible
                }
            ],
            DynamicDataSources = [new AiDynamicDataMetadata { Id = "existing-weather" }]
        }
    };

    private static string ValidJson() =>
        "{\"version\":1,\"title\":\"Safe\",\"summary\":\"\",\"needsClarification\":false," +
        "\"questions\":[],\"settings\":{},\"wallpaper\":null,\"dynamicDataDrafts\":[],\"reasons\":[],\"warnings\":[]}";

    private sealed class CapturingClient(params string[] responses) : IAiConfigurationModelClient
    {
        private readonly Queue<string> _responses = new(responses);
        public List<AiTurnRequest> Requests { get; } = new();

        public Task<string> CompleteAsync(AiTurnRequest request, CancellationToken cancellationToken)
        {
            Requests.Add(new AiTurnRequest { UserPrompt = request.UserPrompt });
            return Task.FromResult(_responses.Dequeue());
        }
    }
}
