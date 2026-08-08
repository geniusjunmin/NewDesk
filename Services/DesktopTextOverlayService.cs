using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using NewDesk.Models;

namespace NewDesk.Services;

public static class DesktopTextOverlayService
{
    private static readonly List<DesktopTextOverlayWindow> Windows = new();
    private static DynamicDataRefreshCoordinator? _coordinator;
    private static WallpaperState? _currentState;
    private static WallpaperRenderContext _currentContext = new();
    private static int _generation;
    private static bool _sourceChangeSubscribed;
    private static bool _updatesPaused;

    public static async Task<bool> StartAsync(WallpaperState state, WallpaperRenderContext? initialContext = null)
    {
        if (Application.Current?.Dispatcher == null) return false;
        return await Application.Current.Dispatcher.InvokeAsync(() => StartOnDispatcher(state, initialContext, forceRestart: false));
    }

    private static bool StartOnDispatcher(WallpaperState state, WallpaperRenderContext? initialContext, bool forceRestart)
    {
        _updatesPaused = false;
        if (!forceRestart && ReferenceEquals(_currentState, state) && Windows.Count > 0)
        {
            if (initialContext != null)
            {
                _currentContext = initialContext;
                foreach (var window in Windows) window.UpdateContext(initialContext);
            }
            return true;
        }
        StopOnDispatcher(clearState: false);
        _currentState = state;
        _currentContext = initialContext ?? WallpaperTextRenderer.CreateCachedRenderContext(DynamicDataService.LoadSources());
        int generation = ++_generation;

        try
        {
            foreach (var monitor in DesktopOverlayNative.GetMonitors().Where(item => item.Width > 0 && item.Height > 0))
            {
                var window = new DesktopTextOverlayWindow(state, monitor, _currentContext);
                window.Show();
                Windows.Add(window);
            }
            if (Windows.Count == 0) return false;

            StartCoordinator(state, generation);

            if (!_sourceChangeSubscribed)
            {
                DynamicDataService.SourcesChanged += DynamicDataService_SourcesChanged;
                _sourceChangeSubscribed = true;
            }
            return true;
        }
        catch (Exception ex)
        {
            AppDataPath.LogError("DesktopTextOverlayService.Start", ex);
            StopOnDispatcher(clearState: false);
            return false;
        }
    }

    private static void PublishContext(int generation, WallpaperRenderContext context)
    {
        _ = Application.Current?.Dispatcher.InvokeAsync(() =>
        {
            if (generation != _generation) return;
            _currentContext = context;
            foreach (var window in Windows) window.UpdateContext(context);
        });
    }

    private static void DynamicDataService_SourcesChanged(object? sender, EventArgs e)
    {
        if (_currentState == null || _updatesPaused || Application.Current?.Dispatcher == null) return;
        _ = Application.Current.Dispatcher.InvokeAsync(() =>
        {
            if (_currentState != null) StartOnDispatcher(
                _currentState,
                WallpaperTextRenderer.CreateCachedRenderContext(DynamicDataService.LoadSources()),
                forceRestart: true);
        });
    }

    public static void PauseUpdates()
    {
        if (Application.Current?.Dispatcher == null) return;
        Application.Current.Dispatcher.Invoke(() =>
        {
            _updatesPaused = true;
            _generation++;
            _coordinator?.Dispose();
            _coordinator = null;
        });
    }

    public static void ResumeUpdates()
    {
        if (Application.Current?.Dispatcher == null) return;
        Application.Current.Dispatcher.Invoke(() =>
        {
            if (!_updatesPaused || _currentState == null || Windows.Count == 0) return;
            _updatesPaused = false;
            int generation = ++_generation;
            StartCoordinator(_currentState, generation);
        });
    }

    private static void StartCoordinator(WallpaperState state, int generation)
    {
        _coordinator?.Dispose();
        _coordinator = new DynamicDataRefreshCoordinator(state, DynamicDataService.LoadSources(), _currentContext);
        _coordinator.ContextChanged += context => PublishContext(generation, context);
        _coordinator.Start();
    }

    public static void Stop()
    {
        if (Application.Current?.Dispatcher == null) return;
        if (Application.Current.Dispatcher.CheckAccess()) StopOnDispatcher(clearState: true);
        else Application.Current.Dispatcher.Invoke(() => StopOnDispatcher(clearState: true));
    }

    private static void StopOnDispatcher(bool clearState)
    {
        _generation++;
        _coordinator?.Dispose();
        _coordinator = null;
        foreach (var window in Windows.ToList())
        {
            try { window.Close(); }
            catch { }
        }
        Windows.Clear();
        if (clearState)
        {
            _currentState = null;
            _updatesPaused = false;
        }
    }
}
