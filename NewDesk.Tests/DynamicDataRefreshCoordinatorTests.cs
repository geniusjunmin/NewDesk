using NewDesk.Models;
using NewDesk.Services;
using Xunit;

namespace NewDesk.Tests;

public class DynamicDataRefreshCoordinatorTests
{
    [Theory]
    [InlineData("https://example.test/data", DynamicDataUpdateMode.Auto, DynamicDataUpdateMode.HttpPolling)]
    [InlineData("wss://example.test/stream", DynamicDataUpdateMode.Auto, DynamicDataUpdateMode.WebSocket)]
    [InlineData("https://example.test/events", DynamicDataUpdateMode.ServerSentEvents, DynamicDataUpdateMode.ServerSentEvents)]
    public void ResolveUpdateMode_ChoosesExpectedTransport(
        string url,
        DynamicDataUpdateMode configured,
        DynamicDataUpdateMode expected)
    {
        var source = new DynamicDataSource { Url = url, UpdateMode = configured };
        Assert.Equal(expected, DynamicDataRefreshCoordinator.ResolveUpdateMode(source));
    }

    [Fact]
    public void PollingInterval_EnforcesLowCpuMinimum()
    {
        var source = new DynamicDataSource { RefreshIntervalSeconds = 0 };
        Assert.Equal(TimeSpan.FromSeconds(2), DynamicDataRefreshCoordinator.GetBaseInterval(source));
    }

    [Fact]
    public void FailureBackoff_IsExponentialAndCapped()
    {
        TimeSpan baseline = TimeSpan.FromSeconds(2);
        Assert.Equal(TimeSpan.FromSeconds(4), DynamicDataRefreshCoordinator.GetBackoffInterval(baseline, 1));
        Assert.Equal(TimeSpan.FromSeconds(16), DynamicDataRefreshCoordinator.GetBackoffInterval(baseline, 3));
        Assert.Equal(TimeSpan.FromMinutes(5), DynamicDataRefreshCoordinator.GetBackoffInterval(baseline, 20));
    }
}
