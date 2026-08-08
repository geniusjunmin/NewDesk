using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using NewDesk.Models.Ai.Configuration;

namespace NewDesk.Services.Ai.Configuration;

public sealed class AiConfigurationCheckpointService
{
    private const int MaxCheckpoints = 5;
    private readonly string _checkpointDirectory;
    private readonly JsonSerializerOptions _jsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) }
    };

    public AiConfigurationCheckpointService(string? checkpointDirectory = null)
    {
        _checkpointDirectory = checkpointDirectory
            ?? Path.Combine(AppDataPath.BackupsFolder, "AiConfig");
    }

    public string CreateCheckpoint(AiConfigurationState state)
    {
        Directory.CreateDirectory(_checkpointDirectory);
        var checkpoint = new AiConfigurationCheckpoint
        {
            CreatedAtUtc = DateTime.UtcNow,
            State = AiConfigurationStateCloner.Clone(state)
        };
        string fileName = $"{checkpoint.CreatedAtUtc:yyyyMMdd_HHmmss_fff}_{Guid.NewGuid():N}.json";
        string path = Path.Combine(_checkpointDirectory, fileName);
        SafeFileWriter.WriteAllText(path, JsonSerializer.Serialize(checkpoint, _jsonOptions));
        TrimOldCheckpoints();
        return path;
    }

    public AiConfigurationCheckpoint? LoadLatest()
    {
        string? path = GetCheckpointFiles().FirstOrDefault();
        return path == null ? null : Load(path);
    }

    public AiConfigurationCheckpoint Load(string path)
    {
        string fullDirectory = Path.GetFullPath(_checkpointDirectory) + Path.DirectorySeparatorChar;
        string fullPath = Path.GetFullPath(path);
        if (!fullPath.StartsWith(fullDirectory, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("AI 配置检查点路径越界。");
        string json = File.ReadAllText(fullPath);
        return JsonSerializer.Deserialize<AiConfigurationCheckpoint>(json, _jsonOptions)
            ?? throw new InvalidDataException("AI 配置检查点无效。");
    }

    public IReadOnlyList<string> GetCheckpointFiles()
    {
        if (!Directory.Exists(_checkpointDirectory)) return [];
        return Directory.GetFiles(_checkpointDirectory, "*.json")
            .OrderByDescending(File.GetCreationTimeUtc)
            .ThenByDescending(Path.GetFileName, StringComparer.Ordinal)
            .ToList();
    }

    private void TrimOldCheckpoints()
    {
        foreach (string path in GetCheckpointFiles().Skip(MaxCheckpoints))
        {
            File.Delete(path);
        }
    }
}

internal static class AiConfigurationStateCloner
{
    private static readonly JsonSerializerOptions Options = new()
    {
        Converters = { new JsonStringEnumConverter() }
    };

    public static AiConfigurationState Clone(AiConfigurationState state)
    {
        string json = JsonSerializer.Serialize(state, Options);
        return JsonSerializer.Deserialize<AiConfigurationState>(json, Options)
            ?? throw new InvalidOperationException("无法克隆 AI 配置状态。");
    }
}
