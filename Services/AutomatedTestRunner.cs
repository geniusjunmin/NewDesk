using NewDesk.Models;
using NewDesk.Models.DynamicData;
using NewDesk.Services.DynamicData;

namespace NewDesk.Services;

public static class AutomatedTestRunner
{
    public static Task<int> RunAllTestsAsync()
    {
        int total = 0;
        int passed = 0;

        Run("Settings defaults", () =>
        {
            var settings = new AppSettings();
            if (settings.MainWindowHotkey == null || settings.CommandPaletteHotkey == null)
                throw new InvalidOperationException("Default hotkeys are missing.");
        });

        Run("Dynamic source recipe validation", () =>
        {
            var recipe = new DynamicExtractionRecipe
            {
                AcquisitionKind = DynamicDataAcquisitionKind.HttpApi,
                ExtractionKind = DynamicDataExtractionKind.Raw,
                RequestUrl = "https://example.com/data"
            };
            if (!DynamicExtractionRecipeValidator.Validate(recipe).IsValid)
                throw new InvalidOperationException("A valid HTTP recipe was rejected.");
        });

        Run("Wallpaper refresh recommendation", () =>
        {
            var source = new DynamicDataSource { RefreshIntervalMinutes = 5 };
            if (WallpaperDynamicRefreshPolicy.RecommendForSource(source) != 5)
                throw new InvalidOperationException("Refresh recommendation is incorrect.");
        });

        Console.WriteLine($"NewDesk self-test: {passed}/{total} passed.");
        return Task.FromResult(passed == total ? 0 : 1);

        void Run(string name, Action test)
        {
            total++;
            try
            {
                test();
                passed++;
                Console.WriteLine($"PASS: {name}");
            }
            catch (Exception ex)
            {
                Console.WriteLine($"FAIL: {name}: {ex.Message}");
            }
        }
    }
}
