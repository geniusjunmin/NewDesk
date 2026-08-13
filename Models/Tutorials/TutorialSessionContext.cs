namespace NewDesk.Models.Tutorials;

public sealed class TutorialSessionContext
{
    private readonly Dictionary<string, string> _values = new(StringComparer.Ordinal);
    public IReadOnlyCollection<string> Keys => _values.Keys;
    public string? Get(string key) => _values.TryGetValue(key, out string? value) ? value : null;
    public void Set(string key, string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) _values.Remove(key);
        else _values[key] = value;
    }
    public void Clear() => _values.Clear();
}
