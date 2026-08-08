using NewDesk.Models;

namespace NewDesk.Services;

public static class BuiltInDynamicDataPresetFactory
{
    public static DynamicDataSource CreateWeather(string city, string? id = null)
    {
        string normalizedCity = string.IsNullOrWhiteSpace(city) ? "London" : city.Trim();
        string encodedCity = Uri.EscapeDataString(normalizedCity);
        return new DynamicDataSource
        {
            Id = string.IsNullOrWhiteSpace(id) ? Guid.NewGuid().ToString("N") : id,
            Name = $"{normalizedCity} 天气",
            Type = DynamicDataSourceType.Http,
            Url = $"https://wttr.in/{encodedCity}?format=j1",
            Method = "GET",
            UpdateMode = DynamicDataUpdateMode.HttpPolling,
            RefreshIntervalSeconds = 300,
            ExtractionType = "JsonPath",
            ExtractionRule = "$.current_condition[0].temp_C",
            FormatPrefix = $"{normalizedCity}：",
            FormatSuffix = "°C",
            RefreshIntervalMinutes = 30,
            CacheTtlMinutes = 30
        };
    }
}
