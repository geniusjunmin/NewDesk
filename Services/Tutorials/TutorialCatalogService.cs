using System.Text.Json;
using System.Text.Json.Serialization;
using System.IO;
using NewDesk.Models.Tutorials;

namespace NewDesk.Services.Tutorials;

public sealed class TutorialCatalogService
{
    private readonly string _definitionsPath;
    private readonly object _cacheGate = new();
    private IReadOnlyList<TutorialDefinition>? _cache;

    public TutorialCatalogService(string? definitionsPath = null) =>
        _definitionsPath = definitionsPath ?? Path.Combine(AppContext.BaseDirectory, "Resources", "Tutorials", "tutorial-definitions.json");

    public IReadOnlyList<TutorialDefinition> Load()
    {
        if (_cache != null) return _cache;
        lock (_cacheGate)
        {
            if (_cache != null) return _cache;
            try
            {
                var options = new JsonSerializerOptions
                {
                    PropertyNameCaseInsensitive = true,
                    Converters = { new JsonStringEnumConverter() }
                };
                List<TutorialDefinition> tutorials = JsonSerializer.Deserialize<List<TutorialDefinition>>(File.ReadAllText(_definitionsPath), options) ?? [];
                IReadOnlyDictionary<string, string> english = TutorialLocalizationService.LoadCatalog("en-US");
                TutorialValidationResult validation = TutorialDefinitionValidator.Validate(tutorials, english.ContainsKey);
                if (!validation.IsValid)
                {
                    foreach (string error in validation.Errors) AppDataPath.LogInfo("Tutorial Definition Error: " + error);
                    _cache = tutorials.Where(tutorial => !validation.Errors.Any(error => error.Contains(tutorial.Id, StringComparison.Ordinal))).ToList();
                }
                else _cache = tutorials;
                return _cache;
            }
            catch (Exception ex)
            {
                AppDataPath.LogError("TutorialCatalogService.Load", ex);
                return _cache = [];
            }
        }
    }

    public TutorialDefinition? Find(string id) => Load().FirstOrDefault(item => item.Id == id);

    public IReadOnlyList<TutorialDefinition> Search(string? query, string? category = null)
    {
        IEnumerable<TutorialDefinition> tutorials = Load();
        if (!string.IsNullOrWhiteSpace(category)) tutorials = tutorials.Where(item => item.Category.Equals(category, StringComparison.OrdinalIgnoreCase));
        if (!string.IsNullOrWhiteSpace(query))
        {
            tutorials = tutorials.Where(item =>
                TutorialLocalizationService.Translate(item.TitleKey).Contains(query, StringComparison.CurrentCultureIgnoreCase) ||
                TutorialLocalizationService.Translate(item.DescriptionKey).Contains(query, StringComparison.CurrentCultureIgnoreCase));
        }
        return tutorials.ToList();
    }
}
