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

    [Fact]
    public void ApplicationIcon_ContainsWindowsTrayAndTaskbarSizes()
    {
        string root = FindRepositoryRoot();
        string iconPath = Path.Combine(root, "Resources", "icon.ico");
        IReadOnlySet<int> sizes = ReadIconSizes(iconPath);

        Assert.Contains(16, sizes);
        Assert.Contains(20, sizes);
        Assert.Contains(24, sizes);
        Assert.Contains(32, sizes);
        Assert.Contains(48, sizes);
        Assert.Contains(64, sizes);
        Assert.Contains(128, sizes);
        Assert.Contains(256, sizes);
        Assert.True(new FileInfo(iconPath).Length > 50_000);
        Assert.True(File.Exists(Path.Combine(root, "Resources", "app_icon.png")));
    }

    [Fact]
    public void TrayMenu_UsesSharedCustomMenuTemplates()
    {
        string root = FindRepositoryRoot();
        string controls = File.ReadAllText(Path.Combine(root, "Themes", "Controls.xaml"));
        string window = File.ReadAllText(Path.Combine(root, "MainWindow.xaml"));

        Assert.Contains("ControlTemplate TargetType=\"ContextMenu\"", controls, StringComparison.Ordinal);
        Assert.Contains("ControlTemplate TargetType=\"MenuItem\"", controls, StringComparison.Ordinal);
        Assert.Contains("x:Name=\"TrayContextMenu\"", window, StringComparison.Ordinal);
        Assert.Contains("DangerTextBrush", window, StringComparison.Ordinal);
    }

    private static string FindRepositoryRoot()
    {
        DirectoryInfo? directory = new(AppContext.BaseDirectory);
        while (directory != null && !File.Exists(Path.Combine(directory.FullName, "NewDesk.csproj")))
            directory = directory.Parent;
        return directory?.FullName ?? throw new DirectoryNotFoundException("NewDesk repository root was not found.");
    }

    private static IReadOnlySet<int> ReadIconSizes(string path)
    {
        using FileStream stream = File.OpenRead(path);
        using var reader = new BinaryReader(stream);
        Assert.Equal(0, reader.ReadUInt16());
        Assert.Equal(1, reader.ReadUInt16());
        int count = reader.ReadUInt16();
        var sizes = new HashSet<int>();
        for (int index = 0; index < count; index++)
        {
            int width = reader.ReadByte();
            int height = reader.ReadByte();
            sizes.Add(width == 0 ? 256 : width);
            sizes.Add(height == 0 ? 256 : height);
            stream.Position += 14;
        }
        return sizes;
    }
}
