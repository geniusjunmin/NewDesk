using System.Collections.Concurrent;

namespace NewDesk.Models.Tutorials;

public sealed class TutorialSessionContext
{
    private readonly ConcurrentDictionary<string, string> _values = new(StringComparer.Ordinal);
    public IReadOnlyCollection<string> Keys => _values.Keys.ToArray();
    public string? Get(string key) => _values.TryGetValue(key, out string? value) ? value : null;
    public void Set(string key, string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) _values.TryRemove(key, out _);
        else _values[key] = value;
    }
    public void Clear() => _values.Clear();
}
