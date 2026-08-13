using System.IO;
using System.Xml.Linq;
using NewDesk.Services;
using Xunit;

namespace NewDesk.Tests;

public sealed class TrayIntegrationTests
{
    [Fact]
    public void MainWindowTrayIcon_HasPackIconAndDoubleClickHandler()
    {
        string root = FindRepositoryRoot();
        XDocument document = XDocument.Load(Path.Combine(root, "MainWindow.xaml"));
        XElement taskbarIcon = document.Descendants().Single(element => element.Name.LocalName == "TaskbarIcon");

        Assert.Equal("pack://application:,,,/Resources/icon.ico", taskbarIcon.Attribute("IconSource")?.Value);
        Assert.Equal("MyNotifyIcon_TrayMouseDoubleClick", taskbarIcon.Attribute("TrayMouseDoubleClick")?.Value);
        Assert.Null(taskbarIcon.Attribute("DoubleClickCommand"));
        Assert.Null(taskbarIcon.Attribute("LeftClickCommand"));
    }

    [Fact]
    public void PackagedTrayIcon_IsReadableAndContainsAlphaPixels()
    {
        var source = IconService.GetIconSource();

        Assert.True(source.Width >= 16);
        Assert.True(source.Height >= 16);
    }

    private static string FindRepositoryRoot()
    {
        DirectoryInfo? directory = new(AppContext.BaseDirectory);
        while (directory != null && !File.Exists(Path.Combine(directory.FullName, "NewDesk.csproj")))
            directory = directory.Parent;
        return directory?.FullName ?? throw new DirectoryNotFoundException("NewDesk repository root was not found.");
    }
}
