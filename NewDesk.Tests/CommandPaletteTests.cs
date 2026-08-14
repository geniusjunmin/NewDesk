using System.IO;
using NewDesk.Views;
using Xunit;

namespace NewDesk.Tests;

public sealed class CommandPaletteTests
{
    [Fact]
    public void FindMatches_SearchesTitleDescriptionAndShortcut()
    {
        var commands = new[]
        {
            new PaletteCommandItem { Title = "Open wallpaper", Description = "Desktop library", ShortcutKey = "Alt+4" },
            new PaletteCommandItem { Title = "Lock vault", Description = "Passwords", ShortcutKey = "Ctrl+L" }
        };

        Assert.Single(CommandPaletteWindow.FindMatches(commands, "WALLPAPER"));
        Assert.Single(CommandPaletteWindow.FindMatches(commands, "passwords"));
        Assert.Single(CommandPaletteWindow.FindMatches(commands, "alt+4"));
        Assert.Equal(2, CommandPaletteWindow.FindMatches(commands, "  ").Count);
    }

    [Fact]
    public void PaletteSupportsKeyboardMousePlaceholderAndSingleInstanceToggle()
    {
        string root = FindRepositoryRoot();
        string xaml = File.ReadAllText(Path.Combine(root, "Views", "CommandPaletteWindow.xaml"));
        string code = File.ReadAllText(Path.Combine(root, "Views", "CommandPaletteWindow.xaml.cs"));
        string mainWindow = File.ReadAllText(Path.Combine(root, "MainWindow.xaml.cs"));

        Assert.Contains("PreviewKeyDown=\"Window_PreviewKeyDown\"", xaml, StringComparison.Ordinal);
        Assert.Contains("PreviewMouseLeftButtonUp=\"CommandsListBox_PreviewMouseLeftButtonUp\"", xaml, StringComparison.Ordinal);
        Assert.Contains("Text=\"{Binding Tag, ElementName=SearchTextBox}\"", xaml, StringComparison.Ordinal);
        Assert.Contains("Keyboard.Focus(SearchTextBox)", code, StringComparison.Ordinal);
        Assert.Contains("CommandsListBox.ScrollIntoView", code, StringComparison.Ordinal);
        Assert.Contains("_commandPaletteWindow is { IsVisible: true }", mainWindow, StringComparison.Ordinal);
    }

    private static string FindRepositoryRoot()
    {
        DirectoryInfo? directory = new(AppContext.BaseDirectory);
        while (directory != null && !File.Exists(Path.Combine(directory.FullName, "NewDesk.csproj")))
            directory = directory.Parent;
        return directory?.FullName ?? throw new DirectoryNotFoundException("NewDesk repository root was not found.");
    }
}
