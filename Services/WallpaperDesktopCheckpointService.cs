using System.Runtime.InteropServices;
using NewDesk.Models;

namespace NewDesk.Services;

public sealed record WallpaperDesktopMonitorSnapshot(string MonitorId, string WallpaperPath);

public sealed class WallpaperDesktopCheckpoint
{
    public List<WallpaperDesktopMonitorSnapshot> Monitors { get; init; } = [];
    public NativeMethods.DesktopWallpaperPosition Position { get; init; }
}

public sealed class WallpaperDesktopCheckpointService
{
    public OperationResult<WallpaperDesktopCheckpoint> Capture()
    {
        object? instance = null;
        try
        {
            instance = new NativeMethods.DesktopWallpaperClass();
            var desktop = (NativeMethods.IDesktopWallpaper)instance;
            var monitors = new List<WallpaperDesktopMonitorSnapshot>();
            uint count = desktop.GetMonitorDevicePathCount();
            for (uint index = 0; index < count; index++)
            {
                string monitorId = desktop.GetMonitorDevicePathAt(index);
                if (string.IsNullOrWhiteSpace(monitorId)) continue;
                string path = desktop.GetWallpaper(monitorId);
                monitors.Add(new WallpaperDesktopMonitorSnapshot(monitorId, path));
            }
            if (monitors.Count == 0) return OperationResult<WallpaperDesktopCheckpoint>.Fail("没有可创建检查点的显示器。 ");
            return OperationResult<WallpaperDesktopCheckpoint>.Success(new WallpaperDesktopCheckpoint
            {
                Monitors = monitors,
                Position = desktop.GetPosition()
            });
        }
        catch (Exception ex)
        {
            AppDataPath.LogError("WallpaperDesktopCheckpointService.Capture", ex);
            return OperationResult<WallpaperDesktopCheckpoint>.Fail("无法读取当前桌面壁纸。", ex);
        }
        finally
        {
            if (instance != null && Marshal.IsComObject(instance)) Marshal.FinalReleaseComObject(instance);
        }
    }

    public OperationResult Restore(WallpaperDesktopCheckpoint checkpoint)
    {
        ArgumentNullException.ThrowIfNull(checkpoint);
        object? instance = null;
        try
        {
            instance = new NativeMethods.DesktopWallpaperClass();
            var desktop = (NativeMethods.IDesktopWallpaper)instance;
            desktop.Enable(true);
            foreach (WallpaperDesktopMonitorSnapshot monitor in checkpoint.Monitors)
            {
                if (!string.IsNullOrWhiteSpace(monitor.WallpaperPath))
                    desktop.SetWallpaper(monitor.MonitorId, monitor.WallpaperPath);
            }
            desktop.SetPosition(checkpoint.Position);
            return OperationResult.Success("已恢复应用前的桌面壁纸。");
        }
        catch (Exception ex)
        {
            AppDataPath.LogError("WallpaperDesktopCheckpointService.Restore", ex);
            return OperationResult.Fail($"恢复桌面壁纸失败：{ex.Message}", ex);
        }
        finally
        {
            if (instance != null && Marshal.IsComObject(instance)) Marshal.FinalReleaseComObject(instance);
        }
    }
}
