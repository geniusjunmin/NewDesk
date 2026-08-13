using System.Globalization;
using System.IO;
using System.Text.Json;

namespace NewDesk.Services.Tutorials;

public static class TutorialLocalizationService
{
    private static readonly Dictionary<string, Dictionary<string, string>> Catalogs = new(StringComparer.OrdinalIgnoreCase);

    public static string Translate(string key) => Translate(key, LocalizationService.CurrentLanguage);

    public static string Translate(string key, string? cultureName)
    {
        foreach (string culture in FallbackCultures(cultureName))
        {
            Dictionary<string, string> catalog = Load(culture);
            if (catalog.TryGetValue(key, out string? value) && !string.IsNullOrWhiteSpace(value)) return value;
        }
        AppDataPath.LogInfo($"Tutorial translation missing: {key}");
        return LocalizationService.Translate("教程内容暂时不可用。");
    }

    public static IReadOnlyDictionary<string, string> LoadCatalog(string cultureName) => Load(cultureName);

    private static Dictionary<string, string> Load(string culture)
    {
        if (Catalogs.TryGetValue(culture, out Dictionary<string, string>? cached)) return cached;
        string path = Path.Combine(AppContext.BaseDirectory, "Resources", "Tutorials", "Localization", $"tutorials.{culture}.json");
        try
        {
            Dictionary<string, string> loaded = File.Exists(path)
                ? JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(path)) ?? []
                : [];
            Catalogs[culture] = loaded;
            return loaded;
        }
        catch (Exception ex)
        {
            AppDataPath.LogError($"TutorialLocalizationService.Load({culture})", ex);
            return Catalogs[culture] = [];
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
