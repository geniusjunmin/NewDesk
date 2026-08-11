using NewDesk.Models;
using NewDesk.Models.DynamicData;

namespace NewDesk.Services.DynamicData;

public static class DynamicDataRefreshPolicy
{
    public static int Normalize(DynamicDataSource source, int requestedMinutes, bool advancedMode = false)
    {
        if (requestedMinutes <= 0) return 0;

        int minimum = advancedMode ? 1 : 5;
        if (source.Recipe?.AcquisitionKind == DynamicDataAcquisitionKind.BrowserDom)
            minimum = Math.Max(minimum, 15);
        if (source.Recipe?.AcquisitionKind == DynamicDataAcquisitionKind.AiText ||
            source.Type == DynamicDataSourceType.AiText)
            minimum = Math.Max(minimum, 15);
        if (BuiltInDynamicDataPresetFactory.IsWeather(source))
            minimum = Math.Max(minimum, 30);

        return Math.Max(requestedMinutes, minimum);
    }
}
