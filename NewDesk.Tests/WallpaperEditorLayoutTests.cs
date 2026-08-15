using System.IO;
using Xunit;

namespace NewDesk.Tests;

public sealed class WallpaperEditorLayoutTests
{
    [Fact]
    public void AdvancedToolbar_FollowsAddArrangeSaveWorkflow()
    {
        string xaml = ReadProjectFile("WallpaperEditorWindow.xaml");

        int add = xaml.IndexOf("Text=\"添加\"", StringComparison.Ordinal);
        int arrange = xaml.IndexOf("Text=\"自动排版\"", StringComparison.Ordinal);
        int save = xaml.IndexOf("x:Name=\"SaveButton\"", StringComparison.Ordinal);

        Assert.True(add >= 0 && arrange > add && save > arrange);
        Assert.Equal(1, Count(xaml, "Click=\"AddCustomTextButton_Click\"", before: "<!-- ==================== RIGHT COLUMN"));
        Assert.Contains("x:Name=\"AdvancedQuickInsertToolbar\" Height=\"0\"", xaml);
    }

    [Fact]
    public void PropertiesPanel_ShowsGuidanceUntilAnElementIsSelected()
    {
        string xaml = ReadProjectFile("WallpaperEditorWindow.xaml");
        string code = ReadProjectFile("WallpaperEditorWindow.xaml.cs");

        Assert.Contains("x:Name=\"EmptyPropertiesState\"", xaml);
        Assert.Contains("x:Name=\"PropertiesScrollViewer\" VerticalScrollBarVisibility=\"Auto\" Visibility=\"Collapsed\"", xaml);
        Assert.Contains("EmptyPropertiesState.Visibility = editMode ? Visibility.Visible : Visibility.Collapsed", code);
        Assert.Contains("DeleteElementButton.IsEnabled = false", code);
    }

    [Fact]
    public void WallpaperLibrary_CollapsesLowFrequencySettingsAndExplainsEmptySearch()
    {
        string xaml = ReadProjectFile("WallpaperEditorWindow.xaml");
        string code = ReadProjectFile("WallpaperEditorWindow.xaml.cs");

        Assert.Contains("<Expander Grid.Row=\"4\" Header=\"轮换与动态更新\"", xaml);
        Assert.Contains("x:Name=\"WallpaperSearchEmptyState\"", xaml);
        Assert.Contains("找到 {filtered.Count} 张，共 {_wallpapers.Count} 张", code);
    }

    [Fact]
    public void LayerList_UsesFullWidthTwoRowCardsWithoutHorizontalScrolling()
    {
        string xaml = ReadProjectFile("WallpaperEditorWindow.xaml");

        Assert.Contains("x:Name=\"LayersListBox\"", xaml, StringComparison.Ordinal);
        Assert.Contains("ScrollViewer.HorizontalScrollBarVisibility=\"Disabled\"", xaml, StringComparison.Ordinal);
        Assert.Contains("HorizontalContentAlignment=\"Stretch\"", xaml, StringComparison.Ordinal);
        Assert.Contains("<UniformGrid Grid.Row=\"1\" Columns=\"4\">", xaml, StringComparison.Ordinal);
        Assert.Contains("TextTrimming=\"CharacterEllipsis\"", xaml, StringComparison.Ordinal);
    }

    private static int Count(string value, string token, string? before = null)
    {
        if (before != null)
        {
            int end = value.IndexOf(before, StringComparison.Ordinal);
            if (end >= 0) value = value[..end];
        }

        int count = 0;
        int index = 0;
        while ((index = value.IndexOf(token, index, StringComparison.Ordinal)) >= 0)
        {
            count++;
            index += token.Length;
        }
        return count;
    }

    private static string ReadProjectFile(string name)
    {
        DirectoryInfo? directory = new(AppContext.BaseDirectory);
        while (directory != null && !File.Exists(Path.Combine(directory.FullName, "NewDesk.csproj")))
            directory = directory.Parent;
        Assert.NotNull(directory);
        return File.ReadAllText(Path.Combine(directory!.FullName, name));
    }
}
