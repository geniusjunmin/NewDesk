using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Threading;
using NewDesk.Controls;
using NewDesk.Dialogs;
using NewDesk.Models.Tutorials;

namespace NewDesk.Services.Tutorials;

public sealed class TutorialCoordinator
{
    private readonly TutorialProgressService _progress;
    private readonly TutorialTargetRegistry _registry;
    private readonly TutorialSessionContext _context = new();
    private TutorialDefinition? _tutorial;
    private int _stepIndex;
    private MainWindow? _mainWindow;
    private Popup? _popup;
    private TutorialCoachmark? _coachmark;
    private TutorialSpotlightAdorner? _spotlight;
    private AdornerLayer? _adornerLayer;
    private FrameworkElement? _layoutTarget;
    private DispatcherTimer? _targetTimer;
    private DateTime _targetSearchStarted;
    private bool _subscribed;

    public static TutorialCoordinator Current { get; } = new();
    public bool IsActive => _tutorial != null;
    public TutorialDefinition? ActiveTutorial => _tutorial;
    public TutorialStepDefinition? CurrentStep => _tutorial == null || _stepIndex >= _tutorial.Steps.Count ? null : _tutorial.Steps[_stepIndex];
    public int CurrentStepIndex => _stepIndex;
    public IReadOnlyCollection<string> SessionContextKeys => _context.Keys;
    public event EventHandler? StateChanged;

    public TutorialCoordinator(TutorialProgressService? progress = null, TutorialTargetRegistry? registry = null)
    {
        _progress = progress ?? new TutorialProgressService();
        _registry = registry ?? TutorialTargetRegistry.Current;
    }

    public void Start(TutorialDefinition tutorial, MainWindow mainWindow, bool restart = false)
    {
        StartCore(tutorial, mainWindow, restart);
        PresentStep();
    }

    internal void StartHeadless(TutorialDefinition tutorial, bool restart = false) =>
        StartCore(tutorial, null, restart);

    private void StartCore(TutorialDefinition tutorial, MainWindow? mainWindow, bool restart)
    {
        StopCore(clearSession: true);
        _tutorial = tutorial;
        _mainWindow = mainWindow;
        if (restart) _progress.Restart(tutorial.Id);
        _progress.Start(tutorial);
        string? checkpoint = restart ? null : _progress.ResolveResumeStep(tutorial);
        _stepIndex = checkpoint == null ? 0 : Math.Max(0, tutorial.Steps.ToList().FindIndex(step => step.Id == checkpoint));
        Subscribe();
    }

    public void Next()
    {
        if (CurrentStep?.CompletionMode != TutorialCompletionMode.ManualNext) return;
        Advance();
    }

    public void Back()
    {
        if (_tutorial == null || _stepIndex == 0) return;
        _stepIndex--;
        PresentStep();
    }

    public void Skip()
    {
        if (CurrentStep?.AllowSkip != true) return;
        Advance();
    }

    public void Stop(bool confirm = true)
    {
        if (_tutorial == null) return;
        if (confirm && _mainWindow != null)
        {
            var dialog = new ConfirmDialog(
                TutorialLocalizationService.Translate("tutorial.ui.exitTitle"),
                TutorialLocalizationService.Translate("tutorial.ui.exitBody"),
                isDanger: false,
                confirmText: TutorialLocalizationService.Translate("tutorial.ui.exit"),
                cancelText: TutorialLocalizationService.Translate("tutorial.ui.continue")) { Owner = ResolveActiveWindow() ?? _mainWindow };
            if (dialog.ShowDialog() != true) return;
        }
        StopCore(clearSession: true);
    }

    public void RefreshPresentation()
    {
        if (_tutorial != null) PresentStep(navigate: false);
    }

    public void RetryTarget() => BeginTargetSearch();

    private void Subscribe()
    {
        if (_subscribed) return;
        TutorialEventHub.Published += EventHub_Published;
        LocalizationService.LanguageChanged += LocalizationService_LanguageChanged;
        _subscribed = true;
    }

    private void Unsubscribe()
    {
        if (!_subscribed) return;
        TutorialEventHub.Published -= EventHub_Published;
        LocalizationService.LanguageChanged -= LocalizationService_LanguageChanged;
        _subscribed = false;
    }

    private void EventHub_Published(object? sender, TutorialSemanticEvent e)
    {
        if (_mainWindow != null && !_mainWindow.Dispatcher.CheckAccess())
        {
            _mainWindow.Dispatcher.BeginInvoke(() => EventHub_Published(sender, e));
            return;
        }
        if (_tutorial == null || CurrentStep == null) return;
        CaptureSafeContext(e);
        if (e.Name == TutorialEvents.ReviewSavedAndDesktop)
        {
            JumpTo("editor");
            return;
        }
        if (CurrentStep.CompletionMode != TutorialCompletionMode.SemanticEvent || CurrentStep.CompletionEvent != e.Name) return;
        if (!ExpectedValueMatches(CurrentStep, e)) return;
        Advance();
    }

    private bool ExpectedValueMatches(TutorialStepDefinition step, TutorialSemanticEvent e)
    {
        if (string.IsNullOrWhiteSpace(step.ExpectedValueKey)) return true;
        string[] pair = step.ExpectedValueKey.Split('=', 2);
        if (pair.Length != 2 || e.Metadata == null || !e.Metadata.TryGetValue(pair[0], out string? actual)) return false;
        string expected = pair[1].StartsWith("tutorial.", StringComparison.Ordinal)
            ? TutorialLocalizationService.Translate(pair[1])
            : pair[1];
        if (pair[0].Equals("Host", StringComparison.OrdinalIgnoreCase)) return actual.Contains(expected, StringComparison.OrdinalIgnoreCase);
        if (pair[0].Equals("Prefix", StringComparison.OrdinalIgnoreCase))
            return NormalizeColon(actual).Equals(NormalizeColon(expected), StringComparison.CurrentCultureIgnoreCase);
        return string.Equals(actual, expected, StringComparison.OrdinalIgnoreCase);
    }

    private static string NormalizeColon(string value) => value.Trim().TrimEnd(':', '：').Trim();

    private void CaptureSafeContext(TutorialSemanticEvent e)
    {
        if (e.Metadata == null) return;
        foreach (string key in new[] { "SourceId", "WallpaperName", "ElementId", "SelectedAcquisitionKind" })
            if (e.Metadata.TryGetValue(key, out string? value)) _context.Set(key, value);
    }

    private void Advance()
    {
        if (_tutorial == null || CurrentStep == null) return;
        if (CurrentStep.PersistentCheckpoint) _progress.Checkpoint(_tutorial, CurrentStep.Id);
        _stepIndex++;
        if (_stepIndex >= _tutorial.Steps.Count)
        {
            _progress.Complete(_tutorial);
            if (Application.Current?.Dispatcher != null)
                ToastManager.Show(TutorialLocalizationService.Translate("tutorial.ui.completedTitle"), TutorialLocalizationService.Translate("tutorial.ui.completedBody"), ToastType.Success);
            StopCore(clearSession: true);
            return;
        }
        PresentStep();
    }

    private void JumpTo(string stepId)
    {
        if (_tutorial == null) return;
        int index = _tutorial.Steps.ToList().FindIndex(step => step.Id == stepId);
        if (index < 0) return;
        _stepIndex = index;
        PresentStep();
    }

    private void PresentStep(bool navigate = true)
    {
        if (_tutorial == null || CurrentStep == null || _mainWindow == null) return;
        RemoveVisuals();
        if (navigate && !string.IsNullOrWhiteSpace(CurrentStep.Route)) _mainWindow.NavigateTo(CurrentStep.Route);
        EnsureCoachmark();
        _coachmark!.ShowStep(CurrentStep, _stepIndex, _tutorial.Steps.Count);
        BeginTargetSearch();
        StateChanged?.Invoke(this, EventArgs.Empty);
    }

    private void BeginTargetSearch()
    {
        _targetTimer?.Stop();
        if (CurrentStep == null) return;
        if (string.IsNullOrWhiteSpace(CurrentStep.TargetId))
        {
            ShowCentered(_mainWindow!);
            return;
        }
        _targetSearchStarted = DateTime.UtcNow;
        _targetTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(150) };
        _targetTimer.Tick += TargetTimer_Tick;
        _targetTimer.Start();
        TryPresentTarget();
    }

    private void TargetTimer_Tick(object? sender, EventArgs e)
    {
        if (TryPresentTarget()) return;
        if (DateTime.UtcNow - _targetSearchStarted < TimeSpan.FromSeconds(10)) return;
        _targetTimer?.Stop();
        _coachmark?.ShowTargetError();
        AppDataPath.LogInfo($"Tutorial target missing: {_tutorial?.Id}/{CurrentStep?.Id}/{CurrentStep?.TargetId}");
        ShowCentered(ResolveActiveWindow() ?? _mainWindow!);
    }

    private bool TryPresentTarget()
    {
        TutorialStepDefinition? step = CurrentStep;
        if (step?.TargetId == null) return false;
        string? contextId = step.ContextVariable == null ? null : _context.Get(step.ContextVariable);
        if (step.ContextVariable != null && contextId == null) return false;
        TutorialTargetMatch? match = _registry.FindTarget(step.TargetId, contextId);
        if (match == null) return false;
        _targetTimer?.Stop();
        match.Element.BringIntoView();
        match.Element.Dispatcher.BeginInvoke(() => ShowAtTarget(match.Element, match.Window), DispatcherPriority.Loaded);
        if (step.CompletionMode == TutorialCompletionMode.TargetAppeared)
            match.Element.Dispatcher.BeginInvoke(Advance, DispatcherPriority.Background);
        return true;
    }

    private void EnsureCoachmark()
    {
        _coachmark ??= new TutorialCoachmark();
        _coachmark.NextRequested -= Coachmark_Next;
        _coachmark.BackRequested -= Coachmark_Back;
        _coachmark.SkipRequested -= Coachmark_Skip;
        _coachmark.ExitRequested -= Coachmark_Exit;
        _coachmark.RetryRequested -= Coachmark_Retry;
        _coachmark.NextRequested += Coachmark_Next;
        _coachmark.BackRequested += Coachmark_Back;
        _coachmark.SkipRequested += Coachmark_Skip;
        _coachmark.ExitRequested += Coachmark_Exit;
        _coachmark.RetryRequested += Coachmark_Retry;
    }

    private void ShowAtTarget(FrameworkElement target, Window? window)
    {
        if (_tutorial == null || CurrentStep == null) return;
        RemoveVisuals(keepPopup: false);
        AddSpotlight(window, target);
        _popup = new Popup
        {
            Child = _coachmark,
            PlacementTarget = target,
            Placement = ResolvePlacement(CurrentStep.Placement),
            AllowsTransparency = true,
            StaysOpen = true,
            IsOpen = true
        };
        _layoutTarget = target;
        target.LayoutUpdated += Target_LayoutUpdated;
    }

    private void ShowCentered(Window window)
    {
        RemoveVisuals(keepPopup: false);
        _popup = new Popup
        {
            Child = _coachmark,
            PlacementTarget = window,
            Placement = PlacementMode.Center,
            AllowsTransparency = true,
            StaysOpen = true,
            IsOpen = true
        };
    }

    private void AddSpotlight(Window? window, FrameworkElement target)
    {
        if (window?.Content is not UIElement root) return;
        _adornerLayer = AdornerLayer.GetAdornerLayer(root);
        if (_adornerLayer == null) return;
        _spotlight = new TutorialSpotlightAdorner(root, target);
        _adornerLayer.Add(_spotlight);
    }

    private void Target_LayoutUpdated(object? sender, EventArgs e) => _spotlight?.UpdateGeometry();
    private void LocalizationService_LanguageChanged(object? sender, EventArgs e) => RefreshPresentation();
    private void Coachmark_Next(object? sender, EventArgs e) => Next();
    private void Coachmark_Back(object? sender, EventArgs e) => Back();
    private void Coachmark_Skip(object? sender, EventArgs e) => Skip();
    private void Coachmark_Exit(object? sender, EventArgs e) => Stop();
    private void Coachmark_Retry(object? sender, EventArgs e) => RetryTarget();

    private void RemoveVisuals(bool keepPopup = false)
    {
        if (_layoutTarget != null) _layoutTarget.LayoutUpdated -= Target_LayoutUpdated;
        _layoutTarget = null;
        if (_spotlight != null && _adornerLayer != null) _adornerLayer.Remove(_spotlight);
        _spotlight = null;
        _adornerLayer = null;
        if (!keepPopup && _popup != null)
        {
            _popup.IsOpen = false;
            _popup.Child = null;
            _popup = null;
        }
    }

    private void StopCore(bool clearSession)
    {
        _targetTimer?.Stop();
        _targetTimer = null;
        RemoveVisuals();
        Unsubscribe();
        _tutorial = null;
        _stepIndex = 0;
        if (clearSession) _context.Clear();
        StateChanged?.Invoke(this, EventArgs.Empty);
    }

    private Window? ResolveActiveWindow() => Application.Current?.Windows.Cast<Window>().LastOrDefault(window => window.IsActive);
    private static PlacementMode ResolvePlacement(TutorialCoachmarkPlacement placement) => placement switch
    {
        TutorialCoachmarkPlacement.Top => PlacementMode.Top,
        TutorialCoachmarkPlacement.Left => PlacementMode.Left,
        TutorialCoachmarkPlacement.Right => PlacementMode.Right,
        TutorialCoachmarkPlacement.Center => PlacementMode.Center,
        _ => PlacementMode.Bottom
    };
}
