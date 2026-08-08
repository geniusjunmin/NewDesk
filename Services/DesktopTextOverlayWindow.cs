using System;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using NewDesk.Models;

namespace NewDesk.Services;

internal sealed class DesktopTextOverlayWindow : Window
{
    private const int WmNcHitTest = 0x0084;
    private const int WmMouseActivate = 0x0021;
    private const int HtTransparent = -1;
    private const int MaNoActivate = 3;
    private readonly DesktopMonitorBounds _bounds;
    private readonly WallpaperOverlaySurface _surface;
    internal bool NativeAttachmentSucceeded { get; private set; }

    public DesktopTextOverlayWindow(
        WallpaperState state,
        DesktopMonitorBounds bounds,
        WallpaperRenderContext context)
    {
        _bounds = bounds;
        _surface = new WallpaperOverlaySurface(state, context);
        Content = _surface;
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ShowInTaskbar = false;
        ShowActivated = false;
        Focusable = false;
        Topmost = false;
        Left = bounds.Left;
        Top = bounds.Top;
        Width = Math.Max(1, bounds.Width);
        Height = Math.Max(1, bounds.Height);
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        var helper = new WindowInteropHelper(this);
        if (HwndSource.FromHwnd(helper.Handle) is { } source)
            source.AddHook(WindowProc);
        NativeAttachmentSucceeded = DesktopOverlayNative.ConfigureOverlayWindow(helper.Handle, _bounds);
        if (!NativeAttachmentSucceeded)
            AppDataPath.LogError("Desktop overlay positioning", new InvalidOperationException("SetWindowPos failed."));
    }

    public void UpdateContext(WallpaperRenderContext context) => _surface.UpdateContext(context);

    private static IntPtr WindowProc(IntPtr hwnd, int message, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (message == WmNcHitTest)
        {
            handled = true;
            return new IntPtr(HtTransparent);
        }
        if (message == WmMouseActivate)
        {
            handled = true;
            return new IntPtr(MaNoActivate);
        }
        return IntPtr.Zero;
    }
}

internal sealed class WallpaperOverlaySurface : FrameworkElement
{
    private readonly WallpaperState _state;
    private WallpaperRenderContext _context;

    public WallpaperOverlaySurface(WallpaperState state, WallpaperRenderContext context)
    {
        _state = state;
        _context = context;
        IsHitTestVisible = false;
        Focusable = false;
        SnapsToDevicePixels = true;
    }

    public void UpdateContext(WallpaperRenderContext context)
    {
        _context = context;
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext drawingContext)
    {
        base.OnRender(drawingContext);
        WallpaperPreviewRenderer.DrawWallpaperPreview(
            drawingContext,
            _state.TextElements,
            RenderSize,
            _state.DesignWidth,
            _state.DesignHeight,
            renderContext: _context);
    }
}
