using NewDesk.Models.Tutorials;

namespace NewDesk.Services.Tutorials;

public sealed record TutorialValidationResult(bool IsValid, IReadOnlyList<string> Errors);

public static class TutorialDefinitionValidator
{
    public static TutorialValidationResult Validate(
        IReadOnlyList<TutorialDefinition> tutorials,
        Func<string, bool> localizationKeyExists)
    {
        var errors = new List<string>();
        foreach (IGrouping<string, TutorialDefinition> duplicate in tutorials.GroupBy(item => item.Id).Where(group => group.Count() > 1))
            errors.Add($"Duplicate tutorial id: {duplicate.Key}");

        foreach (TutorialDefinition tutorial in tutorials)
        {
            if (string.IsNullOrWhiteSpace(tutorial.Id)) errors.Add("Tutorial id is required.");
            if (!localizationKeyExists(tutorial.TitleKey)) errors.Add($"Missing localization key: {tutorial.TitleKey}");
            if (!localizationKeyExists(tutorial.DescriptionKey)) errors.Add($"Missing localization key: {tutorial.DescriptionKey}");
            foreach (IGrouping<string, TutorialStepDefinition> duplicate in tutorial.Steps.GroupBy(step => step.Id).Where(group => group.Count() > 1))
                errors.Add($"Duplicate step id in {tutorial.Id}: {duplicate.Key}");
            var stepIds = tutorial.Steps.Select(step => step.Id).ToHashSet(StringComparer.Ordinal);
            foreach (TutorialStepDefinition step in tutorial.Steps)
            {
                if (!localizationKeyExists(step.TitleKey)) errors.Add($"Missing localization key: {step.TitleKey}");
                if (!localizationKeyExists(step.BodyKey)) errors.Add($"Missing localization key: {step.BodyKey}");
                if (step.CompletionMode == TutorialCompletionMode.SemanticEvent &&
                    (step.CompletionEvent == null || !TutorialEvents.All.Contains(step.CompletionEvent)))
                    errors.Add($"Unknown completion event in {tutorial.Id}/{step.Id}: {step.CompletionEvent}");
                if (step.BranchTargetStepId != null && !stepIds.Contains(step.BranchTargetStepId))
                    errors.Add($"Unknown branch target in {tutorial.Id}/{step.Id}: {step.BranchTargetStepId}");
            }
        }
        return new TutorialValidationResult(errors.Count == 0, errors);
    }
}
