using System.Windows.Media;

namespace NewDesk.Services;

public static class InstalledFontService
{
    public static IReadOnlyList<string> GetRecommendedFonts(int maximum = 15)
    {
        var installed = Fonts.SystemFontFamilies.Select(font => font.Source).ToHashSet(StringComparer.OrdinalIgnoreCase);
        string[] preferred =
        [
            "Microsoft YaHei", "Microsoft YaHei UI", "Segoe UI", "Arial", "Calibri",
            "Consolas", "Cascadia Code", "Cascadia Mono", "SimHei", "SimSun", "KaiTi"
        ];
        return preferred.Where(installed.Contains)
            .Concat(installed.OrderBy(name => name, StringComparer.OrdinalIgnoreCase))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Take(Math.Max(1, maximum))
            .ToList();
    }

    public static string ResolveFont(string requested)
    {
        var installed = Fonts.SystemFontFamilies.Select(font => font.Source).ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (!string.IsNullOrWhiteSpace(requested) && installed.Contains(requested)) return requested;
        if (installed.Contains("Microsoft YaHei")) return "Microsoft YaHei";
        if (installed.Contains("Segoe UI")) return "Segoe UI";
        return installed.FirstOrDefault() ?? "Arial";
    }
}
