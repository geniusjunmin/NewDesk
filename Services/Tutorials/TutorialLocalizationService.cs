using System.Globalization;
using System.Collections.Concurrent;
using System.Collections.ObjectModel;
using System.IO;
using System.Text.Json;

namespace NewDesk.Services.Tutorials;

public static class TutorialLocalizationService
{
    private static readonly ConcurrentDictionary<string, Lazy<IReadOnlyDictionary<string, string>>> Catalogs =
        new(StringComparer.OrdinalIgnoreCase);

    public static string Translate(string key) => Translate(key, LocalizationService.CurrentLanguage);

    public static string Translate(string key, string? cultureName)
    {
        foreach (string culture in FallbackCultures(cultureName))
        {
            IReadOnlyDictionary<string, string> catalog = Load(culture);
            if (catalog.TryGetValue(key, out string? value) && !string.IsNullOrWhiteSpace(value)) return value;
        }
        AppDataPath.LogInfo($"Tutorial translation missing: {key}");
        return LocalizationService.Translate("教程内容暂时不可用。");
    }

    public static IReadOnlyDictionary<string, string> LoadCatalog(string cultureName) => Load(cultureName);

    internal static void ClearCacheForTests() => Catalogs.Clear();

    private static IReadOnlyDictionary<string, string> Load(string culture)
    {
        return Catalogs.GetOrAdd(culture, static name =>
            new Lazy<IReadOnlyDictionary<string, string>>(
                () => LoadCatalogCore(name), LazyThreadSafetyMode.ExecutionAndPublication)).Value;
    }

    private static IReadOnlyDictionary<string, string> LoadCatalogCore(string culture)
    {
        string path = Path.Combine(AppContext.BaseDirectory, "Resources", "Tutorials", "Localization", $"tutorials.{culture}.json");
        try
        {
            Dictionary<string, string> loaded = File.Exists(path)
                ? JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(path)) ?? []
                : [];
            return new ReadOnlyDictionary<string, string>(loaded);
        }
        catch (Exception ex)
        {
            AppDataPath.LogError($"TutorialLocalizationService.Load({culture})", ex);
            return new ReadOnlyDictionary<string, string>(new Dictionary<string, string>());
        }
    }

    private static IEnumerable<string> FallbackCultures(string? cultureName)
    {
        string exact = string.IsNullOrWhiteSpace(cultureName) ? "en-US" : cultureName;
        yield return exact;
        string neutral = exact.Split('-', '_')[0];
        string? compatible = LocalizationService.SupportedLanguages
            .Select(language => language.CultureName)
            .FirstOrDefault(culture => culture.StartsWith(neutral + "-", StringComparison.OrdinalIgnoreCase));
        if (compatible != null && !string.Equals(compatible, exact, StringComparison.OrdinalIgnoreCase)) yield return compatible;
        if (!exact.Equals("en-US", StringComparison.OrdinalIgnoreCase)) yield return "en-US";
        if (!exact.Equals("zh-CN", StringComparison.OrdinalIgnoreCase)) yield return "zh-CN";
    }
}
