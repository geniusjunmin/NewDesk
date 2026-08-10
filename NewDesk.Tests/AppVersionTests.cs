using NewDesk.Services;
using Xunit;

namespace NewDesk.Tests;

public sealed class AppVersionTests
{
    [Fact]
    public void CurrentVersion_Is231()
    {
        Assert.Equal("2.3.1", AppVersionService.Current);
        Assert.Equal("NewDesk v2.3.1", AppVersionService.DisplayVersion);
    }
}
