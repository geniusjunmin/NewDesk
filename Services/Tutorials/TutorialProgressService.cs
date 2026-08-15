using System.Text.Json;
using System.Text.Json.Serialization;
using System.IO;
using NewDesk.Models.Tutorials;

namespace NewDesk.Services.Tutorials;

public sealed class TutorialProgressService
{
    private readonly string _filePath;
    private readonly JsonSerializerOptions _jsonOptions = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() }
    };

    public TutorialProgressService(string? filePath = null) =>
        _filePath = filePath ?? AppDataPath.TutorialProgressFile;

    public IReadOnlyList<TutorialProgressState> Load()
    {
        try
        {
            if (!File.Exists(_filePath)) return [];
            return JsonSerializer.Deserialize<List<TutorialProgressState>>(File.ReadAllText(_filePath), _jsonOptions) ?? [];
        }
        catch (Exception ex)
        {
            AppDataPath.LogError("TutorialProgressService.Load", ex);
            return [];
        }
    }

    public TutorialProgressState Start(TutorialDefinition tutorial)
    {
        List<TutorialProgressState> states = Load().ToList();
        TutorialProgressState? state = states.FirstOrDefault(item => item.TutorialId == tutorial.Id);
        if (state == null || state.TutorialVersion != tutorial.Version)
        {
            if (state != null) states.Remove(state);
            state = new TutorialProgressState { TutorialId = tutorial.Id, TutorialVersion = tutorial.Version };
            states.Add(state);
        }
        state.Status = TutorialProgressStatus.InProgress;
        state.CompletedTime = null;
        Save(states);
        return state;
    }

    public void Checkpoint(TutorialDefinition tutorial, string stepId)
    {
        List<TutorialProgressState> states = Load().ToList();
        TutorialProgressState state = states.FirstOrDefault(item => item.TutorialId == tutorial.Id)
            ?? new TutorialProgressState { TutorialId = tutorial.Id, TutorialVersion = tutorial.Version };
        if (!states.Contains(state)) states.Add(state);
        state.TutorialVersion = tutorial.Version;
        state.Status = TutorialProgressStatus.InProgress;
        state.LastCheckpointStepId = stepId;
        Save(states);
    }

    public void Complete(TutorialDefinition tutorial)
    {
        List<TutorialProgressState> states = Load().ToList();
        TutorialProgressState state = states.FirstOrDefault(item => item.TutorialId == tutorial.Id)
            ?? new TutorialProgressState { TutorialId = tutorial.Id, TutorialVersion = tutorial.Version };
        if (!states.Contains(state)) states.Add(state);
        state.Status = TutorialProgressStatus.Completed;
        state.CompletedTime = DateTime.UtcNow;
        Save(states);
    }

    public void Restart(string tutorialId)
    {
        List<TutorialProgressState> states = Load().Where(item => item.TutorialId != tutorialId).ToList();
        Save(states);
    }

    public string? ResolveResumeStep(TutorialDefinition tutorial)
    {
        TutorialProgressState? state = Load().FirstOrDefault(item => item.TutorialId == tutorial.Id && item.TutorialVersion == tutorial.Version);
        return state?.LastCheckpointStepId;
    }

    private void Save(IEnumerable<TutorialProgressState> states) =>
        SafeFileWriter.WriteAllText(_filePath, JsonSerializer.Serialize(states, _jsonOptions));
}
