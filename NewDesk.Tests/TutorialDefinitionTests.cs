using NewDesk.Models.Tutorials;
using NewDesk.Services.Tutorials;
using Xunit;

namespace NewDesk.Tests;

public sealed class TutorialDefinitionTests
{
    [Fact]
    public void BundledDefinitions_AreValid()
    {
        var catalog = new TutorialCatalogService();
        TutorialDefinition tutorial = Assert.Single(catalog.Load());
        Assert.Equal("dynamic.web.bitcoin", tutorial.Id);
        Assert.Equal(18, tutorial.Steps.Count);
    }

    [Fact]
    public void ValidatorRejectsDuplicateStepsUnknownBranchesAndEvents()
    {
        TutorialDefinition tutorial = new()
        {
            Id = "bad",
            TitleKey = "title",
            DescriptionKey = "description",
            Steps =
            [
                new() { Id = "same", TitleKey = "step.title", BodyKey = "step.body", CompletionMode = TutorialCompletionMode.SemanticEvent, CompletionEvent = "unknown" },
                new() { Id = "same", TitleKey = "step.title", BodyKey = "step.body", BranchTargetStepId = "missing" }
            ]
        };

        TutorialValidationResult result = TutorialDefinitionValidator.Validate([tutorial], _ => true);
        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, error => error.Contains("Duplicate step"));
        Assert.Contains(result.Errors, error => error.Contains("Unknown completion event"));
        Assert.Contains(result.Errors, error => error.Contains("Unknown branch target"));
    }
}
