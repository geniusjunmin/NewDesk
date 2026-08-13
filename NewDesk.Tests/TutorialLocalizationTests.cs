using System.Text.Json;
using System.Text.RegularExpressions;
using System.IO;
using NewDesk.Services.Tutorials;
using Xunit;

namespace NewDesk.Tests;

public sealed class TutorialLocalizationTests
{
    private static readonly string[] Cultures = ["zh-CN", "zh-TW", "en-US", "ja-JP", "ko-KR", "fr-FR", "de-DE", "es-ES"];

    [Fact]
    public void EightTutorialCatalogsHaveIdenticalNonBlankKeysAndPlaceholders()
    {
        Dictionary<string, string> baseline = Load("zh-CN");
        foreach (string culture in Cultures)
        {
            Dictionary<string, string> catalog = Load(culture);
            Assert.Equal(baseline.Keys.Order(), catalog.Keys.Order());
            Assert.All(catalog, pair => Assert.False(string.IsNullOrWhiteSpace(pair.Value), $"Blank tutorial translation: {culture}/{pair.Key}"));
            foreach ((string key, string source) in baseline)
                Assert.Equal(Placeholders(source), Placeholders(catalog[key]));
        }
    }

    [Fact]
    public async Task CatalogCacheSupportsConcurrentFirstAccess()
    {
        string[] keys = Load("en-US").Keys.ToArray();
        TutorialLocalizationService.ClearCacheForTests();
        Task[] readers = Enumerable.Range(0, 128).Select(index => Task.Run(() =>
        {
            string culture = Cultures[index % Cultures.Length];
            for (int iteration = 0; iteration < 100; iteration++)
            {
                IReadOnlyDictionary<string, string> catalog = TutorialLocalizationService.LoadCatalog(culture);
                Assert.Equal(keys.Length, catalog.Count);
                Assert.All(keys, key => Assert.True(catalog.ContainsKey(key), $"Missing {culture}/{key}"));
            }
        })).ToArray();

        await Task.WhenAll(readers);
    }

    private static Dictionary<string, string> Load(string culture)
    {
        string path = Path.Combine(AppContext.BaseDirectory, "Resources", "Tutorials", "Localization", $"tutorials.{culture}.json");
        return JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(path))!;
    }

    private static string[] Placeholders(string value) =>
        Regex.Matches(value, @"\{\d+\}").Select(match => match.Value).Distinct().Order().ToArray();
}
