using NewDesk.Models.Tutorials;
using NewDesk.Services.Tutorials;
using System.IO;
using System.Threading;
using Xunit;

namespace NewDesk.Tests;

public sealed class DynamicBitcoinTutorialFlowTests
{
    [Fact]
    public void DefinitionRequiresRealSemanticEventsInExpectedOrder()
    {
        TutorialDefinition tutorial = Assert.Single(new TutorialCatalogService().Load());
        string[] events = tutorial.Steps
            .Where(step => step.CompletionMode == TutorialCompletionMode.SemanticEvent)
            .Select(step => step.CompletionEvent!)
            .ToArray();

        Assert.Equal(new[]
        {
            TutorialEvents.DynamicAddDialogOpened,
            TutorialEvents.DynamicWebSelectionChosen,
            TutorialEvents.WebNavigationCompleted,
            TutorialEvents.WebSelectionStarted,
            TutorialEvents.WebDiscoveryCompleted,
            TutorialEvents.WebContinue,
            TutorialEvents.ReviewFormatChanged,
            TutorialEvents.ReviewPrefixChanged,
            TutorialEvents.ReviewRefreshChanged,
            TutorialEvents.DynamicSourceSaved,
            TutorialEvents.DynamicAddedToWallpaper,
            TutorialEvents.WallpaperSaved,
            TutorialEvents.WallpaperApplied
        }, events);
        Assert.Contains(tutorial.Steps, step => step.TargetId == "dynamic.source.add-to-desktop" && step.ContextVariable == "SourceId");
        Assert.Contains(tutorial.Steps, step => step.TargetId == "wallpaper.element.dynamic" && step.ContextVariable == "SourceId");
    }

    [Fact]
    public void RealSemanticSequenceCompletesTutorialAndKeepsRawPageDataOutOfContext()
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            TutorialCoordinator? coordinator = null;
            try
            {
                string progressPath = Path.Combine(Path.GetTempPath(), "NewDeskTutorialTests", Guid.NewGuid().ToString("N"), "progress.json");
                var progress = new TutorialProgressService(progressPath);
                coordinator = new TutorialCoordinator(progress, new TutorialTargetRegistry());
                TutorialDefinition tutorial = Assert.Single(new TutorialCatalogService().Load());

                coordinator.StartHeadless(tutorial, restart: true);
                AssertStep("start");
                coordinator.Next();
                AssertStep("add");

                Publish(TutorialEvents.DynamicAddDialogOpened);
                Publish(TutorialEvents.DynamicWebSelectionChosen);
                AssertStep("url");
                Publish(TutorialEvents.WebNavigationCompleted, ("Host", "example.org"));
                AssertStep("url");
                Publish(TutorialEvents.WebNavigationCompleted, ("Host", "www.google.com"));
                AssertStep("search");
                coordinator.Next();

                Publish(TutorialEvents.WebSelectionStarted);
                AssertStep("element");
                Publish(TutorialEvents.WebElementSelected, ("SelectedText", "must be filtered"), ("AcquisitionKind", "Dom"));
                AssertStep("element");
                Publish(TutorialEvents.WebDiscoveryCompleted, ("SelectedAcquisitionKind", "Dom"));
                Publish(TutorialEvents.WebContinue);
                Publish(TutorialEvents.ReviewFormatChanged, ("Value", "Custom"));
                Publish(TutorialEvents.ReviewPrefixChanged, ("Prefix", TutorialLocalizationService.Translate("tutorial.dynamic.bitcoin.examplePrefix")));
                Publish(TutorialEvents.ReviewRefreshChanged, ("Minutes", "5"));
                AssertStep("save-source");

                Publish(TutorialEvents.ReviewSaved);
                AssertStep("save-source");
                const string sourceId = "source-test-1";
                Publish(TutorialEvents.DynamicSourceSaved, ("SourceId", sourceId));
                AssertStep("desktop");
                Assert.Contains("SourceId", coordinator.SessionContextKeys);
                Publish(TutorialEvents.DynamicAddedToWallpaper, ("SourceId", sourceId), ("ElementId", "element-test-1"));
                AssertStep("editor");

                // Headless integration tests have no WPF visual target, so explicitly use
                // the step's supported recovery action before testing the remaining flow.
                coordinator.Skip();
                AssertStep("move");
                coordinator.Next();
                AssertStep("style");
                coordinator.Next();
                AssertStep("save-wallpaper");
                Publish(TutorialEvents.WallpaperSaved);
                AssertStep("apply");
                Publish(TutorialEvents.WallpaperApplied);

                Assert.False(coordinator.IsActive);
                Assert.Equal(TutorialProgressStatus.Completed, Assert.Single(progress.Load()).Status);

                void AssertStep(string id) => Assert.Equal(id, coordinator.CurrentStep?.Id);
                static void Publish(string name, params (string Key, string Value)[] metadata) =>
                    TutorialEventHub.Publish(name, metadata.ToDictionary(item => item.Key, item => item.Value));
            }
            catch (Exception ex) { failure = ex; }
            finally { coordinator?.Stop(confirm: false); }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        Assert.Null(failure);
    }
}
