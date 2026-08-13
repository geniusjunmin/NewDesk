using System.Threading;
using System.Windows;
using System.Windows.Controls;
using NewDesk.Services.Tutorials;
using Xunit;

namespace NewDesk.Tests;

public sealed class TutorialTargetRegistryTests
{
    [Fact]
    public void RegistryMatchesTargetAndContextWithoutOwningControl()
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                var registry = new TutorialTargetRegistry();
                var first = new Button();
                var wanted = new Button();
                TutorialTarget.SetId(first, "action");
                TutorialTarget.SetContextId(first, "first");
                TutorialTarget.SetId(wanted, "action");
                TutorialTarget.SetContextId(wanted, "wanted");
                registry.Track(first);
                registry.Track(wanted);
                first.RaiseEvent(new RoutedEventArgs(FrameworkElement.LoadedEvent));
                wanted.RaiseEvent(new RoutedEventArgs(FrameworkElement.LoadedEvent));

                TutorialTargetMatch? match = registry.FindTarget("action", "wanted");
                Assert.NotNull(match);
                Assert.Same(wanted, match!.Element);
                Assert.Null(registry.FindTarget("action", "missing"));
            }
            catch (Exception ex) { failure = ex; }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        Assert.Null(failure);
    }
}
