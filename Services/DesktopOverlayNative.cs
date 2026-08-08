using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace NewDesk.Services;

internal readonly record struct DesktopMonitorBounds(int Left, int Top, int Width, int Height);

internal static class DesktopOverlayNative
{
    private const int GwlStyle = -16;
    private const int GwlExStyle = -20;
    private const long WsChild = 0x40000000L;
    private const long WsPopup = 0x80000000L;
    private const long WsExTransparent = 0x00000020L;
    private const long WsExToolWindow = 0x00000080L;
    private const long WsExNoActivate = 0x08000000L;
    private const long WsExLayered = 0x00080000L;
    private const uint SwpNoActivate = 0x0010;
    private const uint SwpShowWindow = 0x0040;
    private const uint SmtoNormal = 0x0000;
    private static readonly IntPtr HwndBottom = new(1);

    public static IReadOnlyList<DesktopMonitorBounds> GetMonitors()
    {
        var result = new List<DesktopMonitorBounds>();
        NativeMethods.EnumDisplayMonitors(
            IntPtr.Zero,
            IntPtr.Zero,
            (IntPtr monitor, IntPtr _, ref NativeMethods.RECT _, IntPtr _) =>
            {
                var info = new NativeMethods.MONITORINFOEX();
                if (NativeMethods.GetMonitorInfo(monitor, info))
                {
                    result.Add(new DesktopMonitorBounds(
                        info.rcMonitor.Left,
                        info.rcMonitor.Top,
                        Math.Abs(info.rcMonitor.Right - info.rcMonitor.Left),
                        Math.Abs(info.rcMonitor.Bottom - info.rcMonitor.Top)));
                }
                return true;
            },
            IntPtr.Zero);
        return result;
    }

    public static bool ConfigureOverlayWindow(IntPtr hwnd, DesktopMonitorBounds bounds)
    {
        long exStyle = GetWindowLong(hwnd, GwlExStyle).ToInt64();
        SetWindowLong(hwnd, GwlExStyle, new IntPtr(exStyle | WsExTransparent | WsExToolWindow | WsExNoActivate | WsExLayered));

        IntPtr desktopHost = FindDesktopHost();
        int x = bounds.Left;
        int y = bounds.Top;
        IntPtr insertAfter = HwndBottom;
        if (desktopHost != IntPtr.Zero)
        {
            SetParent(hwnd, desktopHost);
            long style = GetWindowLong(hwnd, GwlStyle).ToInt64();
            SetWindowLong(hwnd, GwlStyle, new IntPtr((style & ~WsPopup) | WsChild));
            if (GetWindowRect(desktopHost, out var hostRect))
            {
                x -= hostRect.Left;
                y -= hostRect.Top;
            }
            insertAfter = IntPtr.Zero;
        }

        return SetWindowPos(
            hwnd,
            insertAfter,
            x,
            y,
            bounds.Width,
            bounds.Height,
            SwpNoActivate | SwpShowWindow);
    }

    private static IntPtr FindDesktopHost()
    {
        IntPtr progman = FindWindow("Progman", null);
        if (progman != IntPtr.Zero)
        {
            _ = SendMessageTimeout(progman, 0x052C, new IntPtr(0xD), new IntPtr(0x1), SmtoNormal, 1000, out _);
        }

        IntPtr workerBehindIcons = IntPtr.Zero;
        IntPtr iconsHost = IntPtr.Zero;
        EnumWindows((topLevel, _) =>
        {
            IntPtr shellView = FindWindowEx(topLevel, IntPtr.Zero, "SHELLDLL_DefView", null);
            if (shellView == IntPtr.Zero) return true;
            iconsHost = topLevel;
            workerBehindIcons = FindWindowEx(IntPtr.Zero, topLevel, "WorkerW", null);
            return false;
        }, IntPtr.Zero);

        return workerBehindIcons != IntPtr.Zero
            ? workerBehindIcons
            : iconsHost != IntPtr.Zero ? iconsHost : progman;
    }

    private static IntPtr GetWindowLong(IntPtr hwnd, int index) => IntPtr.Size == 8
        ? GetWindowLongPtr64(hwnd, index)
        : new IntPtr(GetWindowLong32(hwnd, index));

    private static IntPtr SetWindowLong(IntPtr hwnd, int index, IntPtr value) => IntPtr.Size == 8
        ? SetWindowLongPtr64(hwnd, index, value)
        : new IntPtr(SetWindowLong32(hwnd, index, value.ToInt32()));

    private delegate bool EnumWindowsProc(IntPtr hwnd, IntPtr parameter);

    [DllImport("user32.dll")]
    private static extern bool EnumWindows(EnumWindowsProc callback, IntPtr parameter);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr FindWindow(string? className, string? windowName);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr FindWindowEx(IntPtr parent, IntPtr childAfter, string? className, string? windowName);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern IntPtr SetParent(IntPtr child, IntPtr newParent);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool SetWindowPos(IntPtr hwnd, IntPtr insertAfter, int x, int y, int width, int height, uint flags);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool GetWindowRect(IntPtr hwnd, out NativeMethods.RECT rect);

    [DllImport("user32.dll", EntryPoint = "GetWindowLong")]
    private static extern int GetWindowLong32(IntPtr hwnd, int index);

    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtr")]
    private static extern IntPtr GetWindowLongPtr64(IntPtr hwnd, int index);

    [DllImport("user32.dll", EntryPoint = "SetWindowLong")]
    private static extern int SetWindowLong32(IntPtr hwnd, int index, int value);

    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtr")]
    private static extern IntPtr SetWindowLongPtr64(IntPtr hwnd, int index, IntPtr value);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern IntPtr SendMessageTimeout(
        IntPtr hwnd,
        uint message,
        IntPtr wParam,
        IntPtr lParam,
        uint flags,
        uint timeout,
        out IntPtr result);
}
