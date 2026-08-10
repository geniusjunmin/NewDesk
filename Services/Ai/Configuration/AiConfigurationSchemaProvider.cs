using System.Text.Json;
using NewDesk.Models;
using NewDesk.Models.Ai.Configuration;

namespace NewDesk.Services.Ai.Configuration;

public sealed class AiConfigurationPromptContract
{
    public required string ExactSchema { get; init; }
    public required string AllowedProviderModels { get; init; }
    public required string ExistingDynamicDataIds { get; init; }
    public required string InstalledFontAllowlist { get; init; }
}

public static class AiConfigurationSchemaProvider
{
    private static readonly JsonSerializerOptions CompactJson = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    public static AiConfigurationPromptContract Create(
        AiConfigurationSnapshot snapshot,
        IReadOnlyList<string>? installedFonts = null)
    {
        var providerModels = snapshot.Providers
            .Where(provider => provider.IsEnabled)
            .Select(provider => new
            {
                providerId = provider.ProviderId,
                modelIds = string.IsNullOrWhiteSpace(provider.SelectedModel)
                    ? Array.Empty<string>()
                    : new[] { provider.SelectedModel }
            })
            .ToArray();
        string[] dynamicDataIds = snapshot.DynamicDataSources
            .Select(source => source.Id)
            .Where(id => !string.IsNullOrWhiteSpace(id))
            .Distinct(StringComparer.Ordinal)
            .ToArray();
        string[] fonts = (installedFonts ?? InstalledFontService.GetRecommendedFonts(20))
            .Where(font => !string.IsNullOrWhiteSpace(font))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Take(20)
            .ToArray();

        return new AiConfigurationPromptContract
        {
            ExactSchema = BuildExactSchema(),
            AllowedProviderModels = JsonSerializer.Serialize(providerModels, CompactJson),
            ExistingDynamicDataIds = JsonSerializer.Serialize(dynamicDataIds, CompactJson),
            InstalledFontAllowlist = JsonSerializer.Serialize(fonts, CompactJson)
        };
    }

    public static string BuildExactSchema()
    {
        object nullableString = Nullable(StringSchema());
        object nullableBoolean = Nullable(BooleanSchema());
        object nullableInteger = Nullable(IntegerSchema());
        object nullableHotkey = Nullable(ObjectSchema(new Dictionary<string, object>
        {
            ["modifiers"] = IntegerSchema(),
            ["key"] = EnumSchema(Enum.GetNames<System.Windows.Input.Key>().Select(ToCamelCase))
        }, ["modifiers", "key"]));

        object settings = ObjectSchema(new Dictionary<string, object>
        {
            ["theme"] = Nullable(EnumSchema(Enum.GetNames<ThemeMode>().Select(ToCamelCase))),
            ["startupBehavior"] = Nullable(EnumSchema(Enum.GetNames<StartupBehavior>().Select(ToCamelCase))),
            ["closeBehavior"] = Nullable(EnumSchema(Enum.GetNames<CloseBehavior>().Select(ToCamelCase))),
            ["autoLockMinutes"] = nullableInteger,
            ["lockOnWindowsLock"] = nullableBoolean,
            ["enablePasswords"] = nullableBoolean,
            ["enableReminders"] = nullableBoolean,
            ["enableWallpaper"] = nullableBoolean,
            ["enableDynamicInfo"] = nullableBoolean,
            ["enableNotifications"] = nullableBoolean,
            ["autoClearClipboard"] = nullableBoolean,
            ["autoClearClipboardSeconds"] = nullableInteger,
            ["enableAiAssistant"] = nullableBoolean,
            ["isWallpaperRotationEnabled"] = nullableBoolean,
            ["wallpaperRotationIntervalMinutes"] = nullableInteger,
            ["wallpaperRotationMode"] = Nullable(EnumSchema(Enum.GetNames<WallpaperRotationMode>().Select(ToCamelCase))),
            ["windowsAutoStart"] = nullableBoolean,
            ["mainWindowHotkey"] = nullableHotkey,
            ["aiQuickHotkey"] = nullableHotkey,
            ["commandPaletteHotkey"] = nullableHotkey,
            ["clipboardAiHotkey"] = nullableHotkey,
            ["aiNetworkMode"] = Nullable(EnumSchema(Enum.GetNames<AiNetworkMode>().Select(ToCamelCase))),
            ["allowAiClipboard"] = nullableBoolean,
            ["allowAiReminderContext"] = nullableBoolean,
            ["allowAiWallpaperContext"] = nullableBoolean,
            ["allowAiDynamicDataContext"] = nullableBoolean,
            ["allowAiSystemInfo"] = nullableBoolean,
            ["allowAiPasswordMetadata"] = nullableBoolean,
            ["allowAiLogAnalysis"] = nullableBoolean,
            ["allowBackgroundCloudRequests"] = nullableBoolean
        });

        object wallpaperBackground = ObjectSchema(new Dictionary<string, object>
        {
            ["mode"] = EnumSchema(Enum.GetNames<WallpaperPlanBackgroundMode>().Select(ToCamelCase)),
            ["color1"] = StringSchema(),
            ["color2"] = StringSchema(),
            ["gradientAngle"] = NumberSchema()
        }, ["mode", "color1", "color2", "gradientAngle"]);

        object wallpaperElement = ObjectSchema(new Dictionary<string, object>
        {
            ["elementType"] = EnumSchema(["text", "gregorianDate", "lunarDate", "dayOfWeek", "dataSource"]),
            ["text"] = StringSchema(),
            ["dataSourceRef"] = nullableString,
            ["anchor"] = EnumSchema(Enum.GetNames<WallpaperAnchor>().Select(ToCamelCase)),
            ["offsetXPercent"] = NumberSchema(),
            ["offsetYPercent"] = NumberSchema(),
            ["fontSize"] = NumberSchema(),
            ["fontFamily"] = StringSchema(),
            ["color"] = StringSchema(),
            ["bold"] = BooleanSchema(),
            ["italic"] = BooleanSchema(),
            ["underline"] = BooleanSchema(),
            ["shadow"] = BooleanSchema(),
            ["stroke"] = BooleanSchema(),
            ["background"] = BooleanSchema(),
            ["zIndex"] = IntegerSchema()
        }, ["elementType", "text", "dataSourceRef", "anchor", "offsetXPercent", "offsetYPercent",
            "fontSize", "fontFamily", "color", "bold", "italic", "underline", "shadow", "stroke", "background", "zIndex"]);

        object wallpaper = Nullable(ObjectSchema(new Dictionary<string, object>
        {
            ["name"] = StringSchema(),
            ["designWidth"] = NumberSchema(),
            ["designHeight"] = NumberSchema(),
            ["background"] = wallpaperBackground,
            ["elements"] = ArraySchema(wallpaperElement),
            ["refreshIntervalMinutes"] = IntegerSchema(),
            ["reasoningSummary"] = StringSchema()
        }, ["name", "designWidth", "designHeight", "background", "elements", "refreshIntervalMinutes", "reasoningSummary"]));

        object dynamicDraft = ObjectSchema(new Dictionary<string, object>
        {
            ["draftRef"] = StringSchema(),
            ["kind"] = EnumSchema(Enum.GetNames<DynamicDataDraftKind>().Select(ToCamelCase)),
            ["name"] = StringSchema(),
            ["existingDataSourceId"] = nullableString,
            ["preset"] = nullableString,
            ["city"] = nullableString,
            ["providerId"] = nullableString,
            ["modelId"] = nullableString,
            ["aiPrompt"] = nullableString,
            ["refreshIntervalMinutes"] = IntegerSchema(),
            ["cacheTtlMinutes"] = IntegerSchema()
        }, ["draftRef", "kind", "name", "existingDataSourceId", "preset", "city", "providerId", "modelId",
            "aiPrompt", "refreshIntervalMinutes", "cacheTtlMinutes"]);

        object reason = ObjectSchema(new Dictionary<string, object>
        {
            ["propertyName"] = StringSchema(),
            ["reason"] = StringSchema()
        }, ["propertyName", "reason"]);

        object root = ObjectSchema(new Dictionary<string, object>
        {
            ["version"] = new Dictionary<string, object> { ["type"] = "integer", ["const"] = 1 },
            ["title"] = StringSchema(),
            ["summary"] = StringSchema(),
            ["needsClarification"] = BooleanSchema(),
            ["questions"] = ArraySchema(StringSchema()),
            ["settings"] = settings,
            ["wallpaper"] = wallpaper,
            ["dynamicDataDrafts"] = ArraySchema(dynamicDraft),
            ["reasons"] = ArraySchema(reason),
            ["warnings"] = ArraySchema(StringSchema())
        }, ["version", "title", "summary", "needsClarification", "questions", "settings", "wallpaper",
            "dynamicDataDrafts", "reasons", "warnings"]);

        return JsonSerializer.Serialize(root, CompactJson);
    }

    private static Dictionary<string, object> ObjectSchema(
        Dictionary<string, object> properties,
        IReadOnlyList<string>? required = null)
    {
        var schema = new Dictionary<string, object>
        {
            ["type"] = "object",
            ["additionalProperties"] = false,
            ["properties"] = properties
        };
        if (required is { Count: > 0 }) schema["required"] = required;
        return schema;
    }

    private static Dictionary<string, object> StringSchema() => new() { ["type"] = "string" };
    private static Dictionary<string, object> BooleanSchema() => new() { ["type"] = "boolean" };
    private static Dictionary<string, object> IntegerSchema() => new() { ["type"] = "integer" };
    private static Dictionary<string, object> NumberSchema() => new() { ["type"] = "number" };
    private static Dictionary<string, object> EnumSchema(IEnumerable<string> values) => new()
    {
        ["type"] = "string",
        ["enum"] = values.ToArray()
    };
    private static Dictionary<string, object> ArraySchema(object itemSchema) => new()
    {
        ["type"] = "array",
        ["items"] = itemSchema
    };
    private static Dictionary<string, object> Nullable(object schema) => new()
    {
        ["anyOf"] = new object[] { schema, new Dictionary<string, object> { ["type"] = "null" } }
    };

    private static string ToCamelCase(string value) =>
        string.IsNullOrEmpty(value) ? value : char.ToLowerInvariant(value[0]) + value[1..];
}
