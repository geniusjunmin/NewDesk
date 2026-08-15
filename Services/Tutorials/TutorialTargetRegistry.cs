using System.Windows;

namespace NewDesk.Services.Tutorials;

public sealed record TutorialTargetMatch(FrameworkElement Element, Window? Window, string Id, string? ContextId);

public sealed class TutorialTargetRegistry
{
    private readonly List<WeakReference<FrameworkElement>> _targets = [];
    private readonly object _gate = new();
    public static TutorialTargetRegistry Current { get; } = new();

    public void Track(FrameworkElement element)
    {
        element.Loaded -= Element_Loaded;
        element.Loaded += Element_Loaded;
        element.Unloaded -= Element_Unloaded;
        element.Unloaded += Element_Unloaded;
        if (element.IsLoaded) Register(element);
    }

    public TutorialTargetMatch? FindTarget(string targetId, string? contextId = null)
    {
        lock (_gate)
        {
            Cleanup();
            foreach (WeakReference<FrameworkElement> reference in _targets.AsEnumerable().Reverse())
            {
                if (!reference.TryGetTarget(out FrameworkElement? element)) continue;
                if (element.IsLoaded && !element.IsVisible) continue;
                string? id = TutorialTarget.GetId(element);
                string? context = TutorialTarget.GetContextId(element);
                if (!string.Equals(id, targetId, StringComparison.Ordinal)) continue;
                if (contextId != null && !string.Equals(context, contextId, StringComparison.Ordinal)) continue;
                return new TutorialTargetMatch(element, Window.GetWindow(element), id!, context);
            }
        }
        return null;
    }

    private void Element_Loaded(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement element) Register(element);
    }

    private void Element_Unloaded(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement element) return;
        lock (_gate)
            _targets.RemoveAll(reference => !reference.TryGetTarget(out FrameworkElement? current) || ReferenceEquals(current, element));
    }

    private void Register(FrameworkElement element)
    {
        if (string.IsNullOrWhiteSpace(TutorialTarget.GetId(element))) return;
        lock (_gate)
        {
            Cleanup();
            if (_targets.Any(reference => reference.TryGetTarget(out FrameworkElement? current) && ReferenceEquals(current, element))) return;
            _targets.Add(new WeakReference<FrameworkElement>(element));
        }
    }

    private void Cleanup() => _targets.RemoveAll(reference => !reference.TryGetTarget(out _));
}
