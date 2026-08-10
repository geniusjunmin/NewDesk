using System.Windows;
using NewDesk.Models.Ai.Configuration;

namespace NewDesk.Services;

public static class SanitizedDisplaySnapshotService
{
    public static SanitizedDisplaySnapshot Capture()
    {
        try
        {
            var displays = new List<(int Width, int Height, bool Primary)>();
            NativeMethods.EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero,
                (IntPtr monitor, IntPtr _, ref NativeMethods.RECT __, IntPtr ___) =>
                {
                    var info = new NativeMethods.MONITORINFOEX();
                    if (NativeMethods.GetMonitorInfo(monitor, info))
                    {
                        displays.Add((
                            Math.Max(1, Math.Abs(info.rcMonitor.Right - info.rcMonitor.Left)),
                            Math.Max(1, Math.Abs(info.rcMonitor.Bottom - info.rcMonitor.Top)),
                            (info.dwFlags & 1) != 0));
                    }
                    return true;
                }, IntPtr.Zero);
            if (displays.Count == 0) return Fallback();
            var primary = displays.FirstOrDefault(display => display.Primary);
            if (primary.Width <= 0) primary = displays[0];
            return new SanitizedDisplaySnapshot
            {
                MonitorCount = displays.Count,
                PrimaryWidth = primary.Width,
                PrimaryHeight = primary.Height,
                Orientation = GetOrientation(primary.Width, primary.Height),
                Displays = displays.Select(display => new SanitizedDisplaySize
                {
                    Width = display.Width,
                    Height = display.Height,
                    Orientation = GetOrientation(display.Width, display.Height)
                }).ToList()
            };
        }
        catch
        {
            return Fallback();
        }
    }

    private static SanitizedDisplaySnapshot Fallback()
    {
        int width = Math.Max(1, (int)Math.Round(SystemParameters.PrimaryScreenWidth));
        int height = Math.Max(1, (int)Math.Round(SystemParameters.PrimaryScreenHeight));
        return new SanitizedDisplaySnapshot
        {
            MonitorCount = 1,
            PrimaryWidth = width,
            PrimaryHeight = height,
            Orientation = GetOrientation(width, height),
            Displays = [new SanitizedDisplaySize { Width = width, Height = height, Orientation = GetOrientation(width, height) }]
        };
    }

    private static DisplayOrientation GetOrientation(int width, int height) => width == height
        ? DisplayOrientation.Square
        : width > height ? DisplayOrientation.Landscape : DisplayOrientation.Portrait;
}
