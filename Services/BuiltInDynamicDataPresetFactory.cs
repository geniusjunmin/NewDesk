using NewDesk.Models;
using NewDesk.Models.DynamicData;

namespace NewDesk.Services;

public static class BuiltInDynamicDataPresetFactory
{
    public static bool IsWeather(DynamicDataSource source) =>
        source.Name.Contains("天气", StringComparison.OrdinalIgnoreCase) ||
        source.Name.Contains("天气", StringComparison.OrdinalIgnoreCase) ||
        source.SourceDisplayName?.Contains("weather", StringComparison.OrdinalIgnoreCase) == true ||
        source.Recipe?.RequestUrl.Contains("open-meteo.com", StringComparison.OrdinalIgnoreCase) == true ||
        source.Recipe?.RequestUrl.Contains("wttr.in", StringComparison.OrdinalIgnoreCase) == true;

    public static DynamicDataSource CreateWeather(string city, string? id = null)
    {
        string normalizedCity = string.IsNullOrWhiteSpace(city) ? "London" : city.Trim();
        string encodedCity = Uri.EscapeDataString(normalizedCity);
        return new DynamicDataSource
        {
            Id = string.IsNullOrWhiteSpace(id) ? Guid.NewGuid().ToString("N") : id,
            Name = $"{normalizedCity} 天气",
            Type = DynamicDataSourceType.Http,
            Recipe = new DynamicExtractionRecipe
            {
                AcquisitionKind = DynamicDataAcquisitionKind.HttpApi,
                ExtractionKind = DynamicDataExtractionKind.JsonPath,
                RequestUrl = $"https://wttr.in/{encodedCity}?format=j1",
                JsonPath = "$.current_condition[0].temp_C"
            },
            Url = $"https://wttr.in/{encodedCity}?format=j1",
            Method = "GET",
            ExtractionType = "JsonPath",
            ExtractionRule = "$.current_condition[0].temp_C",
            FormatPrefix = $"{normalizedCity}：",
            FormatSuffix = "°C",
            RefreshIntervalMinutes = 30,
            CacheTtlMinutes = 30
        };
    }
}
