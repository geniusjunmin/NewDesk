using NewDesk.Services;
using Xunit;

namespace NewDesk.Tests;

public sealed class AppVersionTests
{
    [Fact]
    public void CurrentVersion_Is240()
    {
        Assert.Equal("2.4.0", AppVersionService.Current);
        Assert.Equal("NewDesk v2.4.0", AppVersionService.DisplayVersion);
    }
}
