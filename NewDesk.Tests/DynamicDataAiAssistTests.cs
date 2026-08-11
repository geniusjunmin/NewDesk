using NewDesk.Models.Ai;
using NewDesk.Models.DynamicData;
using NewDesk.Services.Ai;
using NewDesk.Services.Ai.Configuration;
using Xunit;

namespace NewDesk.Tests;

public sealed class DynamicDataAiAssistTests
{
    [Fact]
    public async Task Assist_RedactsCandidateSnippets_AndAcceptsOnlyExistingCandidate()
    {
        var model = new CapturingModelClient("""
            {"candidateId":"static","reason":"stable","format":{"kind":"number","decimalPlaces":1,"prefix":"BTC: ","suffix":"","normalizeWhitespace":true}}
            """);
        var service = new DynamicDataAiAssistService(model);
        DynamicDataDiscoveryCandidate candidate = Candidate("static", "Authorization: Bearer abcdefghijklmnop 123.45");

        DynamicDataAiAssistResult result = await service.RecommendAsync(
            new WebElementSelection { SelectedText = "123.45", NearbyText = "price" },
            [candidate],
            "one decimal");

        Assert.True(result.IsSuccess, result.Error);
        Assert.Equal("BTC: 123.5", result.Presentation!.Preview);
        Assert.DoesNotContain("abcdefghijklmnop", model.Request!.UserPrompt, StringComparison.Ordinal);
        Assert.False(model.Request.EnableTools);
        Assert.Equal(CloudRequestMode.Interactive, model.Request.CloudRequestMode);
    }

    [Fact]
    public async Task Assist_RejectsInventedCandidateId()
    {
        var service = new DynamicDataAiAssistService(new CapturingModelClient("""
            {"candidateId":"invented","reason":"x","format":{"kind":"raw","decimalPlaces":2,"prefix":"","suffix":"","normalizeWhitespace":true}}
            """));

        DynamicDataAiAssistResult result = await service.RecommendAsync(
            new WebElementSelection(), [Candidate("allowed", "18°C")], string.Empty);

        Assert.False(result.IsSuccess);
        Assert.Contains("候选列表之外", result.Error);
    }

    private static DynamicDataDiscoveryCandidate Candidate(string id, string value) => new()
    {
        Id = id,
        DisplayValue = value,
        ValidationResult = new DynamicDataCandidateValidation { IsValid = true }
    };

    private sealed class CapturingModelClient(string response) : IDynamicDataAiModelClient
    {
        public AiTurnRequest? Request { get; private set; }
        public Task<string> CompleteAsync(AiTurnRequest request, CancellationToken cancellationToken)
        {
            Request = request;
            return Task.FromResult(response);
        }
    }
}
