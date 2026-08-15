using System.Text.Json;
using System.IO;
using NewDesk.Models.Tutorials;
using Xunit;

namespace NewDesk.Tests;

public sealed class TutorialTargetCoverageTests
{
    [Fact]
    public void EveryDefinitionTargetIsDeclaredInXamlOrRuntimeFactory()
    {
        string root = FindRoot();
        string definitions = File.ReadAllText(Path.Combine(root, "Resources", "Tutorials", "tutorial-definitions.json"));
        List<TutorialDefinition> tutorials = JsonSerializer.Deserialize<List<TutorialDefinition>>(definitions, new JsonSerializerOptions { PropertyNameCaseInsensitive = true })!;
        string searchable = string.Join('\n', Directory.GetFiles(root, "*.xaml", SearchOption.AllDirectories).Select(File.ReadAllText)) +
                            string.Join('\n', Directory.GetFiles(root, "*.cs", SearchOption.AllDirectories).Where(path => !path.Contains("NewDesk.Tests")).Select(File.ReadAllText));
        foreach (string target in tutorials.SelectMany(item => item.Steps).Select(step => step.TargetId).Where(target => target != null).Distinct()!)
            Assert.Contains(target!, searchable, StringComparison.Ordinal);
        Assert.DoesNotContain("wallpaper.magic.ai", definitions, StringComparison.OrdinalIgnoreCase);
    }

    private static string FindRoot()
    {
        DirectoryInfo? directory = new(AppContext.BaseDirectory);
        while (directory != null && !File.Exists(Path.Combine(directory.FullName, "NewDesk.csproj"))) directory = directory.Parent;
        return directory?.FullName ?? throw new DirectoryNotFoundException();
    }
}
