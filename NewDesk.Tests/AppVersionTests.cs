using NewDesk.Services;
using Xunit;

namespace NewDesk.Tests;

public sealed class AppVersionTests
{
    [Fact]
    public void CurrentVersion_Is250()
    {
        Assert.Equal("2.5.0", AppVersionService.Current);
        Assert.Equal("NewDesk v2.5.0", AppVersionService.DisplayVersion);
    }
}
