using System.IO;
using System.Threading;
using NewDesk.Models.Tutorials;
using NewDesk.Services.Tutorials;
using Xunit;

namespace NewDesk.Tests;

public sealed class TutorialCoordinatorTests
{
    [Fact]
    public async Task SessionContextSupportsConcurrentEventMetadataUpdates()
    {
        var context = new TutorialSessionContext();
        Task[] writers = Enumerable.Range(0, 64).Select(worker => Task.Run(() =>
        {
            for (int iteration = 0; iteration < 500; iteration++)
            {
                string key = $"key-{iteration % 16}";
                context.Set(key, $"{worker}-{iteration}");
                _ = context.Get(key);
                _ = context.Keys.Count;
                if (iteration % 11 == 0) context.Set(key, null);
            }
        })).ToArray();

        await Task.WhenAll(writers);
        Assert.All(context.Keys, key => Assert.StartsWith("key-", key));
    }

    [Fact]
    public void SemanticEventsAdvanceAndCompletionUnsubscribes()
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                string progressPath = Path.Combine(Path.GetTempPath(), "NewDeskTutorialTests", Guid.NewGuid().ToString("N"), "progress.json");
                var progress = new TutorialProgressService(progressPath);
                var coordinator = new TutorialCoordinator(progress, new TutorialTargetRegistry());
                TutorialDefinition tutorial = new()
                {
                    Id = "coordinator-test", Version = 1, TitleKey = "title", DescriptionKey = "description",
                    Steps =
                    [
                        new TutorialStepDefinition
                        {
                            Id = "event", TitleKey = "title", BodyKey = "body",
                            CompletionMode = TutorialCompletionMode.SemanticEvent,
                            CompletionEvent = TutorialEvents.DynamicAddDialogOpened,
                            PersistentCheckpoint = true
                        }
                    ]
                };
                coordinator.StartHeadless(tutorial, restart: true);
                Assert.True(coordinator.IsActive);
                TutorialEventHub.Publish(TutorialEvents.DynamicAddDialogOpened);
                Assert.False(coordinator.IsActive);
                Assert.Equal(TutorialProgressStatus.Completed, Assert.Single(progress.Load()).Status);

                // Publishing after completion must not resurrect or mutate the stopped session.
                TutorialEventHub.Publish(TutorialEvents.DynamicAddDialogOpened);
                Assert.False(coordinator.IsActive);
            }
            catch (Exception ex) { failure = ex; }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        Assert.Null(failure);
    }
}
