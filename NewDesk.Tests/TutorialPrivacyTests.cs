using NewDesk.Services.Tutorials;
using Xunit;

namespace NewDesk.Tests;

public sealed class TutorialPrivacyTests
{
    [Fact]
    public void SemanticEventsDiscardSensitiveMetadata()
    {
        TutorialSemanticEvent? received = null;
        void Handler(object? sender, TutorialSemanticEvent e) => received = e;
        TutorialEventHub.Published += Handler;
        try
        {
            TutorialEventHub.Publish(TutorialEvents.DynamicSourceSaved, new Dictionary<string, string>
            {
                ["SourceId"] = "abc", ["Password"] = "never", ["AuthorizationHeader"] = "never"
            });
        }
        finally { TutorialEventHub.Published -= Handler; }

        Assert.NotNull(received);
        Assert.Equal("abc", received!.Metadata!["SourceId"]);
        Assert.DoesNotContain(received.Metadata.Keys, key => key.Contains("password", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(received.Metadata.Keys, key => key.Contains("authorization", StringComparison.OrdinalIgnoreCase));
    }
}
