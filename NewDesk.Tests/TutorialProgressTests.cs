using System.Text.Json;
using System.IO;
using NewDesk.Models.Tutorials;
using NewDesk.Services.Tutorials;
using Xunit;

namespace NewDesk.Tests;

public sealed class TutorialProgressTests
{
    [Fact]
    public void ProgressPersistsOnlySafeCheckpointDataAndCompletes()
    {
        string folder = Path.Combine(Path.GetTempPath(), "NewDeskTutorialTests", Guid.NewGuid().ToString("N"));
        string path = Path.Combine(folder, "tutorial_progress.json");
        var service = new TutorialProgressService(path);
        TutorialDefinition tutorial = Definition(version: 1);

        service.Start(tutorial);
        service.Checkpoint(tutorial, "safe-start");
        Assert.Equal("safe-start", service.ResolveResumeStep(tutorial));
        service.Complete(tutorial);

        TutorialProgressState state = Assert.Single(service.Load());
        Assert.Equal(TutorialProgressStatus.Completed, state.Status);
        Assert.NotNull(state.CompletedTime);
        string json = File.ReadAllText(path);
        string[] forbidden = ["password", "username", "clipboard", "authorization", "cookie", "secret", "selectedText"];
        Assert.All(forbidden, word => Assert.DoesNotContain(word, json, StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void VersionChangeStartsFreshAndRestartDoesNotTouchUserData()
    {
        string path = Path.Combine(Path.GetTempPath(), "NewDeskTutorialTests", Guid.NewGuid().ToString("N"), "progress.json");
        var service = new TutorialProgressService(path);
        service.Start(Definition(1));
        service.Checkpoint(Definition(1), "old-checkpoint");

        TutorialProgressState state = service.Start(Definition(2));
        Assert.Equal(2, state.TutorialVersion);
        Assert.Null(state.LastCheckpointStepId);
        service.Restart("tutorial");
        Assert.Empty(service.Load());
    }

    private static TutorialDefinition Definition(int version) => new()
    {
        Id = "tutorial", Version = version, TitleKey = "title", DescriptionKey = "description",
        Steps = [new TutorialStepDefinition { Id = "safe-start", TitleKey = "title", BodyKey = "body", PersistentCheckpoint = true }]
    };
}
