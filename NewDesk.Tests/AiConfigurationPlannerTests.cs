using NewDesk.Models.Ai;
using NewDesk.Models.Ai.Configuration;
using NewDesk.Services.Ai;
using NewDesk.Services.Ai.Configuration;
using Xunit;

namespace NewDesk.Tests;

public sealed class AiConfigurationPlannerTests
{
    [Fact]
    public async Task Planner_InvalidJson_DoesNotApply()
    {
        var client = new FakeClient("not json", "still not json");
        var planner = new AiConfigurationPlanner(client);

        var result = await planner.PlanAsync(Request());

        Assert.False(result.IsSuccess);
        Assert.Null(result.Plan);
        Assert.Equal(2, client.Requests.Count);
        Assert.Contains("没有修改任何设置", result.Error);
    }

    [Fact]
    public void Planner_UnknownProperty_Rejected()
    {
        string json = ValidJson().Replace("\"warnings\":[]", "\"warnings\":[],\"unknown\":true");
        Assert.False(AiStructuredPlanParser.Parse(json).IsSuccess);
    }

    [Fact]
    public void Planner_InvalidEnum_Rejected()
    {
        string json = ValidJson().Replace("\"settings\":{}", "\"settings\":{\"theme\":\"MidnightPurple\"}");
        Assert.False(AiStructuredPlanParser.Parse(json).IsSuccess);
    }

    [Fact]
    public void Planner_SecretField_Rejected()
    {
        string json = ValidJson().Replace("\"settings\":{}", "\"settings\":{\"apiKey\":\"sk-secret\"}");
        Assert.False(AiStructuredPlanParser.Parse(json).IsSuccess);
    }

    [Fact]
    public void ForbiddenPasswordChange_Rejected()
    {
        string json = ValidJson().Replace("\"settings\":{}", "\"settings\":{\"masterPassword\":\"generated\"}");
        Assert.False(AiStructuredPlanParser.Parse(json).IsSuccess);
    }

    [Fact]
    public async Task Planner_RepairsInvalidJsonOnce()
    {
        var client = new FakeClient("```json\ninvalid\n```", ValidJson());
        var planner = new AiConfigurationPlanner(client);

        var result = await planner.PlanAsync(Request());

        Assert.True(result.IsSuccess);
        Assert.Equal(2, result.ModelRequestCount);
        Assert.Equal(0.2, client.Requests[0].Temperature);
        Assert.False(client.Requests[0].EnableTools);
        Assert.True(client.Requests[0].OneTimeAllowedCategories.HasFlag(AiDataCategory.AppSettings));
    }

    [Fact]
    public void Parser_AllowsOuterFenceAndSmallTextWrapper()
    {
        var result = AiStructuredPlanParser.Parse($"Here is the plan:\n```json\n{ValidJson()}\n```\nDone");
        Assert.True(result.IsSuccess);
    }

    private static AiConfigurationRequest Request() => new()
    {
        UserIntent = "Use dark mode",
        Mode = AiSetupMode.SuggestOnly,
        Snapshot = new AiConfigurationSnapshot()
    };

    private static string ValidJson() =>
        "{\"version\":1,\"title\":\"Safe\",\"summary\":\"\",\"needsClarification\":false," +
        "\"questions\":[],\"settings\":{},\"wallpaper\":null,\"dynamicDataDrafts\":[],\"reasons\":[],\"warnings\":[]}";

    private sealed class FakeClient(params string[] responses) : IAiConfigurationModelClient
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
