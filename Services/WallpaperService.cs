using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Microsoft.Win32;
using NewDesk.Models;

namespace NewDesk.Services;

public static class WallpaperService
{
    private const int CachedWallpaperFilesToKeep = 32;
    private const int CurrentBuiltInWallpaperCatalogVersion = 1;

    [DllImport("user32.dll", CharSet = CharSet.Auto, SetLastError = true)]
    private static extern int SystemParametersInfo(int uAction, int uParam, string lpvParam, int fuWinIni);

    private const int SPI_SETDESKWALLPAPER = 20;
    private const int SPIF_UPDATEINIFILE = 0x01;
    private const int SPIF_SENDWININICHANGE = 0x02;

    private static readonly HttpClient HttpClient = new();
    private static DispatcherTimer? _refreshTimer;
    private static DispatcherTimer? _rotationTimer;
    private static WallpaperState? _currentState;
    private static List<WallpaperState> _rotationList = new();
    private static int _currentRotationIndex = -1;
    private static WallpaperRotationMode _rotationMode;
    private static bool _isDisplayListenerInitialized = false;
    private static bool _desktopWallpaperComUnavailable;

    public static List<WallpaperState> LoadWallpapers()
    {
        try
        {
            string path = AppDataPath.WallpapersFile;
            if (File.Exists(path))
            {
                string json = File.ReadAllText(path);
                List<WallpaperState> saved = JsonSerializer.Deserialize<List<WallpaperState>>(json) ?? [];
                return SeedBuiltInWallpapersIfNeeded(saved);
            }
            return SeedBuiltInWallpapersIfNeeded([]);
        }
        catch (Exception ex)
        {
            AppDataPath.LogError("WallpaperService.LoadWallpapers", ex);
        }
        return GetDefaultPresets();
    }

    public static OperationResult SaveWallpapers(List<WallpaperState> wallpapers)
    {
        try
        {
            string json = JsonSerializer.Serialize(wallpapers, new JsonSerializerOptions { WriteIndented = true });
            SafeFileWriter.WriteAllText(AppDataPath.WallpapersFile, json);
            return OperationResult.Success("壁纸配置保存成功。");
        }
        catch (Exception ex)
        {
            AppDataPath.LogError("WallpaperService.SaveWallpapers", ex);
            return OperationResult.Fail($"壁纸配置保存失败: {ex.Message}", ex);
        }
    }

    public static OperationResult<string> SaveWallpaperAsset(string sourceFilePath)
    {
        if (!File.Exists(sourceFilePath)) return OperationResult<string>.Fail("源图片文件不存在。");

        try
        {
            string assetsDir = Path.Combine(AppDataPath.DataFolder, "Wallpapers", "Assets");
            Directory.CreateDirectory(assetsDir);

            string ext = Path.GetExtension(sourceFilePath);
            string assetId = $"{Guid.NewGuid():N}{ext}";
            string destPath = Path.Combine(assetsDir, assetId);

            byte[] data = File.ReadAllBytes(sourceFilePath);
            SafeFileWriter.WriteAllBytes(destPath, data);
            return OperationResult<string>.Success(assetId);
        }
        catch (Exception ex)
        {
            AppDataPath.LogError("WallpaperService.SaveWallpaperAsset", ex);
            return OperationResult<string>.Fail($"壁纸资源保存失败: {ex.Message}", ex);
        }
    }

    public static OperationResult DeleteWallpaperAsset(string assetId)
    {
        try
        {
            string path = GetAssetPath(assetId);
            string assetsDirectory = Path.GetFullPath(Path.Combine(AppDataPath.DataFolder, "Wallpapers", "Assets"))
                .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
            string fullPath = Path.GetFullPath(path);
            if (!fullPath.StartsWith(assetsDirectory, StringComparison.OrdinalIgnoreCase))
                return OperationResult.Fail("壁纸资源路径越界，拒绝删除。");
            if (File.Exists(fullPath)) File.Delete(fullPath);
            return OperationResult.Success("壁纸资源已删除。");
        }
        catch (Exception ex)
        {
            AppDataPath.LogError("WallpaperService.DeleteWallpaperAsset", ex);
            return OperationResult.Fail($"壁纸资源删除失败: {ex.Message}", ex);
        }
    }

    public static string GetAssetPath(string assetId)
    {
        if (string.IsNullOrEmpty(assetId)) return string.Empty;
        if (assetId.Contains("..") || assetId.Contains('/') || assetId.Contains('\\'))
        {
            throw new ArgumentException($"非法壁纸 Asset ID 路径: '{assetId}'。不允许包含路径穿越字符。");
        }
        if (Path.IsPathRooted(assetId)) return assetId;
        return Path.Combine(AppDataPath.DataFolder, "Wallpapers", "Assets", assetId);
    }

    public static string ResolveAssetPath(string? path, string? assetId)
    {
        if (!string.IsNullOrEmpty(assetId))
        {
            try
            {
                string assetPath = GetAssetPath(assetId);
                if (File.Exists(assetPath)) return assetPath;
            }
            catch
            {
                // Safety catch for invalid asset IDs
            }
        }

        if (!string.IsNullOrEmpty(path) && File.Exists(path))
        {
            return path;
        }

        return string.Empty;
    }

    public static void InitializeDisplaySettingsListener()
    {
        if (_isDisplayListenerInitialized) return;

        SystemEvents.DisplaySettingsChanged += async (s, e) =>
        {
            await Task.Delay(2000);
            await RefreshAsync();
        };

        _isDisplayListenerInitialized = true;
    }

    public static void StartAutoRefresh(WallpaperState state)
    {
        StopAutoRefresh();
        _currentState = state;

        if (state.RefreshIntervalMinutes > 0)
        {
            _refreshTimer = new DispatcherTimer();
            _refreshTimer.Interval = TimeSpan.FromMinutes(state.RefreshIntervalMinutes);
            _refreshTimer.Tick += async (s, e) => await RefreshAsync();
            _refreshTimer.Start();
        }
    }

    public static void StopAutoRefresh()
    {
        _refreshTimer?.Stop();
        _refreshTimer = null;
        _currentState = null;
    }

    public static void StartRotation(List<WallpaperState> wallpapers, int intervalMinutes, WallpaperRotationMode mode)
    {
        StopRotation();
        if (wallpapers == null || wallpapers.Count == 0) return;

        _rotationList = wallpapers.ToList();
        _rotationMode = mode;
        string? currentName = SettingsService.LoadSettings().CurrentWallpaperName;
        _currentRotationIndex = _rotationList.FindIndex(wallpaper =>
            string.Equals(wallpaper.Name, currentName, StringComparison.Ordinal));

        _rotationTimer = new DispatcherTimer();
        _rotationTimer.Interval = TimeSpan.FromMinutes(Math.Max(1, intervalMinutes));
        _rotationTimer.Tick += async (s, e) => await RotateNextAsync();
        _rotationTimer.Start();
    }

    public static void StopRotation()
    {
        _rotationTimer?.Stop();
        _rotationTimer = null;
        _rotationList.Clear();
    }

    internal static void RemoveWallpaperFromRuntime(WallpaperState wallpaper)
    {
        _rotationList = _rotationList
            .Where(item => !IsSameWallpaper(item, wallpaper))
            .ToList();

        string? currentName = SettingsService.LoadSettings().CurrentWallpaperName;
        _currentRotationIndex = _rotationList.FindIndex(item =>
            string.Equals(item.Name, currentName, StringComparison.Ordinal));

        if (_currentState != null && IsSameWallpaper(_currentState, wallpaper))
            StopAutoRefresh();
    }

    private static bool IsSameWallpaper(WallpaperState left, WallpaperState right)
    {
        if (!string.IsNullOrWhiteSpace(left.BuiltInId) &&
            !string.IsNullOrWhiteSpace(right.BuiltInId))
        {
            return string.Equals(left.BuiltInId, right.BuiltInId, StringComparison.OrdinalIgnoreCase);
        }

        return ReferenceEquals(left, right) ||
               string.Equals(left.Name, right.Name, StringComparison.Ordinal);
    }

    public static Task<OperationResult<WallpaperState>> RotateNextAsync() => RotateNextCoreAsync(
        state => GenerateAndSetWallpaperAsync(state),
        SettingsService.LoadSettings,
        settings => SettingsService.SaveSettings(settings));

    internal static async Task<OperationResult<WallpaperState>> RotateNextCoreAsync(
        Func<WallpaperState, Task<OperationResult>> wallpaperSetter,
        Func<AppSettings> settingsLoader,
        Action<AppSettings> settingsSaver)
    {
        try
        {
            if (_rotationList == null || _rotationList.Count == 0)
                return OperationResult<WallpaperState>.Fail("没有可切换的壁纸。");

            if (_rotationMode == WallpaperRotationMode.Random)
            {
                var random = new Random();
                _currentRotationIndex = random.Next(_rotationList.Count);
            }
            else
            {
                _currentRotationIndex++;
                if (_currentRotationIndex >= _rotationList.Count || _currentRotationIndex < 0)
                    _currentRotationIndex = 0;
            }

            if (_currentRotationIndex >= 0 && _currentRotationIndex < _rotationList.Count)
            {
                var nextState = _rotationList[_currentRotationIndex];
                OperationResult applyResult = await wallpaperSetter(nextState);
                if (!applyResult.IsSuccess)
                    return OperationResult<WallpaperState>.Fail(applyResult.Message, applyResult.Exception);
                AppSettings settings = settingsLoader();
                settings.CurrentWallpaperName = nextState.Name;
                settingsSaver(settings);
                StartAutoRefresh(nextState);
                return OperationResult<WallpaperState>.Success(nextState, $"已切换到壁纸“{nextState.Name}”。");
            }
            return OperationResult<WallpaperState>.Fail("无法确定下一张壁纸。");
        }
        catch (Exception ex)
        {
            AppDataPath.LogError("WallpaperService.RotateNextAsync", ex);
            return OperationResult<WallpaperState>.Fail($"切换壁纸失败：{ex.Message}", ex);
        }
    }

    public static async Task RefreshAsync()
    {
        if (_currentState == null) return;
        try
        {
            await GenerateAndSetWallpaperAsync(_currentState);
        }
        catch (Exception ex)
        {
            AppDataPath.LogError("WallpaperService.RefreshAsync", ex);
        }
    }

    public static async Task<OperationResult> GenerateAndSetWallpaperAsync(
        WallpaperState state,
        WallpaperRenderContext? renderContext = null)
    {
        AppDataPath.LogInfo($"Starting GenerateAndSetWallpaperAsync for {state.Name}");

        if (renderContext == null)
        {
            var sources = DynamicDataService.LoadSources();
            renderContext = await BuildRenderContextAsync(state, sources);
        }

        string bgPath = ResolveAssetPath(state.BackgroundImagePath, state.BackgroundAssetId);

        // 2. Render and Set Desktop Wallpaper using WallpaperPreviewRenderer
        if (Application.Current?.Dispatcher == null)
        {
            return OperationResult.Fail("WPF Dispatcher 不可用，无法应用桌面壁纸。");
        }

        return await Application.Current.Dispatcher.InvokeAsync(() =>
        {
            if (_desktopWallpaperComUnavailable)
            {
                return ApplyFallbackWallpaper(state, renderContext, bgPath);
            }

            object? desktopWallpaperObject = null;
            try
            {
                desktopWallpaperObject = new NativeMethods.DesktopWallpaperClass();
                var desktopWallpaper = (NativeMethods.IDesktopWallpaper)desktopWallpaperObject;
                desktopWallpaper.Enable(true);
                uint monitorCount = desktopWallpaper.GetMonitorDevicePathCount();

                if (monitorCount == 0) throw new Exception("No monitors detected.");

                bool anySuccess = false;
                string cacheDir = Path.Combine(AppDataPath.CacheFolder, "Wallpapers");
                Directory.CreateDirectory(cacheDir);
                for (uint i = 0; i < monitorCount; i++)
                {
                    string monitorId = desktopWallpaper.GetMonitorDevicePathAt(i);
                    if (string.IsNullOrEmpty(monitorId)) continue;

                    desktopWallpaper.GetMonitorRECT(monitorId, out NativeMethods.RECT rect);
                    int pixelWidth = Math.Abs(rect.Right - rect.Left);
                    int pixelHeight = Math.Abs(rect.Bottom - rect.Top);

                    if (pixelWidth <= 0 || pixelHeight <= 0) continue;

                    var drawingVisual = new DrawingVisual();
                    RenderOptions.SetBitmapScalingMode(drawingVisual, BitmapScalingMode.HighQuality);

                    using (var dc = drawingVisual.RenderOpen())
                    {
                        ImageSource? bgImage = null;
                        if (!string.IsNullOrEmpty(bgPath) && File.Exists(bgPath))
                        {
                            bgImage = BitmapFrame.Create(new Uri(bgPath), BitmapCreateOptions.IgnoreImageCache, BitmapCacheOption.OnLoad);
                        }

                        WallpaperPreviewRenderer.DrawWallpaperPreview(
                            dc,
                            state,
                            new Size(pixelWidth, pixelHeight),
                            bgImage,
                            renderContext);
                    }

                    var rtb = new RenderTargetBitmap(pixelWidth, pixelHeight, 96, 96, PixelFormats.Pbgra32);
                    rtb.Render(drawingVisual);
                    var encoder = new PngBitmapEncoder { Frames = { BitmapFrame.Create(rtb) } };
                    // Windows can keep displaying a cached bitmap when the same file path is
                    // overwritten. A new path makes every Apply operation observable immediately.
                    string wallpaperPath = CreateWallpaperCachePath(cacheDir, $"monitor_{i}");
                    using (var fs = new FileStream(wallpaperPath, FileMode.Create, FileAccess.Write)) encoder.Save(fs);

                    try
                    {
                        desktopWallpaper.SetWallpaper(monitorId, wallpaperPath);
                        anySuccess = true;
                    }
                    catch (Exception ex)
                    {
                        AppDataPath.LogError($"Failed to set wallpaper for monitor {i}", ex);
                    }
                }

                if (!anySuccess)
                {
                    AppDataPath.LogInfo("IDesktopWallpaper could not apply any monitor; using compatibility mode.");
                    return ApplyFallbackWallpaper(state, renderContext, bgPath);
                }
                CleanupWallpaperCache(cacheDir);
                try { desktopWallpaper.SetPosition(NativeMethods.DesktopWallpaperPosition.Fill); }
                catch (Exception ex) { AppDataPath.LogError("IDesktopWallpaper.SetPosition", ex); }
                return OperationResult.Success("壁纸已应用。");
            }
            catch (Exception ex)
            {
                AppDataPath.LogError($"Multi-monitor wallpaper rendering failed: {ex.Message}", ex);
                if (ex.HResult == unchecked((int)0x80040154))
                    _desktopWallpaperComUnavailable = true;
                var fallback = ApplyFallbackWallpaper(state, renderContext, bgPath);
                return fallback.IsSuccess
                    ? fallback
                    : OperationResult.Fail($"壁纸应用失败；兼容模式也未成功：{fallback.Message}", fallback.Exception ?? ex);
            }
            finally
            {
                if (desktopWallpaperObject != null && Marshal.IsComObject(desktopWallpaperObject))
                {
                    try { Marshal.FinalReleaseComObject(desktopWallpaperObject); }
                    catch { }
                }
            }
        });
    }

    internal static OperationResult ApplyFallbackWallpaper(
        WallpaperState state,
        WallpaperRenderContext renderContext,
        string? backgroundPath,
        IReadOnlyList<NativeMethods.MONITORINFOEX>? monitorOverride = null,
        Func<string, bool>? wallpaperSetter = null,
        string? outputPath = null)
    {
        try
        {
            AppDataPath.LogInfo("Starting wallpaper compatibility mode (virtual desktop span).");
            var monitors = monitorOverride?.ToList() ?? GetMonitors();
            if (monitors.Count == 0)
            {
                int left = (int)SystemParameters.VirtualScreenLeft;
                int top = (int)SystemParameters.VirtualScreenTop;
                int width = Math.Max(1, (int)SystemParameters.VirtualScreenWidth);
                int height = Math.Max(1, (int)SystemParameters.VirtualScreenHeight);
                monitors.Add(new NativeMethods.MONITORINFOEX
                {
                    rcMonitor = new NativeMethods.RECT { Left = left, Top = top, Right = left + width, Bottom = top + height }
                });
            }

            var bounds = GetVirtualDesktopBounds(monitors);
            if (bounds.Width <= 0 || bounds.Height <= 0)
                return OperationResult.Fail("兼容模式无法获得有效的显示器尺寸。");
            if (bounds.Width > 32767 || bounds.Height > 32767 || (long)bounds.Width * bounds.Height > 160_000_000)
                return OperationResult.Fail($"虚拟桌面尺寸过大，无法安全渲染：{bounds.Width}x{bounds.Height}。");

            AppDataPath.LogInfo($"Compatibility canvas: {bounds.Width}x{bounds.Height} at ({bounds.Left},{bounds.Top}).");
            ImageSource? background = null;
            if (!string.IsNullOrWhiteSpace(backgroundPath) && File.Exists(backgroundPath))
                background = BitmapFrame.Create(new Uri(backgroundPath), BitmapCreateOptions.IgnoreImageCache, BitmapCacheOption.OnLoad);

            var composite = new DrawingVisual();
            RenderOptions.SetBitmapScalingMode(composite, BitmapScalingMode.HighQuality);
            using (var compositeContext = composite.RenderOpen())
            {
                compositeContext.DrawRectangle(Brushes.Black, null, new Rect(0, 0, bounds.Width, bounds.Height));
                foreach (var monitor in monitors)
                {
                    int width = Math.Abs(monitor.rcMonitor.Right - monitor.rcMonitor.Left);
                    int height = Math.Abs(monitor.rcMonitor.Bottom - monitor.rcMonitor.Top);
                    if (width <= 0 || height <= 0) continue;

                    var monitorVisual = new DrawingVisual();
                    RenderOptions.SetBitmapScalingMode(monitorVisual, BitmapScalingMode.HighQuality);
                    using (var monitorContext = monitorVisual.RenderOpen())
                    {
                        WallpaperPreviewRenderer.DrawWallpaperPreview(
                            monitorContext,
                            state,
                            new Size(width, height),
                            background,
                            renderContext);
                    }
                    var monitorBitmap = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
                    monitorBitmap.Render(monitorVisual);
                    double x = monitor.rcMonitor.Left - bounds.Left;
                    double y = monitor.rcMonitor.Top - bounds.Top;
                    compositeContext.DrawImage(monitorBitmap, new Rect(x, y, width, height));
                }
            }

            var bitmap = new RenderTargetBitmap(bounds.Width, bounds.Height, 96, 96, PixelFormats.Pbgra32);
            bitmap.Render(composite);
            var encoder = new PngBitmapEncoder { Frames = { BitmapFrame.Create(bitmap) } };
            bool ownsOutputPath = string.IsNullOrWhiteSpace(outputPath);
            outputPath ??= CreateWallpaperCachePath(
                Path.Combine(AppDataPath.CacheFolder, "Wallpapers"),
                "span");
            Directory.CreateDirectory(Path.GetDirectoryName(outputPath)!);
            using (var stream = new FileStream(outputPath, FileMode.Create, FileAccess.Write, FileShare.Read))
                encoder.Save(stream);

            bool applied = wallpaperSetter?.Invoke(outputPath) ?? SetWallpaperUsingLegacyApi(outputPath, monitors.Count > 1);
            if (!applied)
                return OperationResult.Fail("Windows 传统壁纸接口返回失败。", new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error()));

            if (ownsOutputPath) CleanupWallpaperCache(Path.GetDirectoryName(outputPath)!);
            AppDataPath.LogInfo($"Compatibility mode applied wallpaper: {outputPath}");
            return OperationResult.Success("壁纸已通过 Windows 兼容模式应用。");
        }
        catch (Exception ex)
        {
            AppDataPath.LogError("WallpaperService.ApplyFallbackWallpaper", ex);
            return OperationResult.Fail($"兼容模式应用壁纸失败：{ex.Message}", ex);
        }
    }

    internal static string CreateWallpaperCachePath(string cacheDirectory, string target)
    {
        string safeTarget = Regex.Replace(target ?? string.Empty, @"[^A-Za-z0-9_-]", "_");
        if (string.IsNullOrWhiteSpace(safeTarget)) safeTarget = "desktop";
        string fileName = $"newdesk_wallpaper_{safeTarget}_{DateTime.UtcNow:yyyyMMddHHmmssfff}_{Guid.NewGuid():N}.png";
        return Path.Combine(cacheDirectory, fileName);
    }

    internal static void CleanupWallpaperCache(string cacheDirectory, int filesToKeep = CachedWallpaperFilesToKeep)
    {
        try
        {
            if (!Directory.Exists(cacheDirectory)) return;
            foreach (FileInfo file in new DirectoryInfo(cacheDirectory)
                         .EnumerateFiles("newdesk_wallpaper_*.png", SearchOption.TopDirectoryOnly)
                         .OrderByDescending(file => file.LastWriteTimeUtc)
                         .Skip(Math.Max(1, filesToKeep)))
            {
                try { file.Delete(); }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    internal static (int Left, int Top, int Width, int Height) GetVirtualDesktopBounds(
        IReadOnlyList<NativeMethods.MONITORINFOEX> monitors)
    {
        if (monitors.Count == 0) return (0, 0, 0, 0);
        int left = monitors.Min(monitor => monitor.rcMonitor.Left);
        int top = monitors.Min(monitor => monitor.rcMonitor.Top);
        int right = monitors.Max(monitor => monitor.rcMonitor.Right);
        int bottom = monitors.Max(monitor => monitor.rcMonitor.Bottom);
        return (left, top, right - left, bottom - top);
    }

    private static List<NativeMethods.MONITORINFOEX> GetMonitors()
    {
        var monitors = new List<NativeMethods.MONITORINFOEX>();
        bool enumerated = NativeMethods.EnumDisplayMonitors(
            IntPtr.Zero,
            IntPtr.Zero,
            (IntPtr monitorHandle, IntPtr _, ref NativeMethods.RECT _, IntPtr _) =>
            {
                var info = new NativeMethods.MONITORINFOEX();
                if (NativeMethods.GetMonitorInfo(monitorHandle, info)) monitors.Add(info);
                return true;
            },
            IntPtr.Zero);
        if (!enumerated)
            AppDataPath.LogError("EnumDisplayMonitors", new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error()));
        return monitors;
    }

    private static bool SetWallpaperUsingLegacyApi(string wallpaperPath, bool span)
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey("Control Panel\\Desktop", writable: true);
            key?.SetValue("WallpaperStyle", span ? "22" : "10");
            key?.SetValue("TileWallpaper", "0");
        }
        catch (Exception ex)
        {
            AppDataPath.LogError("Wallpaper compatibility registry style", ex);
        }
        return SystemParametersInfo(
            SPI_SETDESKWALLPAPER,
            0,
            wallpaperPath,
            SPIF_UPDATEINIFILE | SPIF_SENDWININICHANGE) != 0;
    }

    internal static OperationResult CreateApplyResult(bool anySuccess)
    {
        return anySuccess
            ? OperationResult.Success("壁纸已应用。")
            : OperationResult.Fail("壁纸应用失败: All COM attempts failed.");
    }

    internal static async Task<WallpaperRenderContext> BuildRenderContextAsync(
        WallpaperState state,
        List<DynamicDataSource> sources,
        Func<DynamicDataSource, Task<string>>? dataSourceFetcher = null,
        Func<TextElementState, Task<string>>? legacyApiFetcher = null)
    {
        dataSourceFetcher ??= source => DynamicDataService.FetchValueAsync(source);
        legacyApiFetcher ??= element => GetApiTextAsync(
            element.ApiUrl!, element.ApiRegex, element.ApiFormatting, element.ApiPrefix, element.ApiSuffix, element.ApiTransformScript);

        var sourceMap = sources.ToDictionary(source => source.Id, source => source, StringComparer.OrdinalIgnoreCase);
        var dataSourceTasks = new Dictionary<string, Task<string>>(StringComparer.OrdinalIgnoreCase);
        var legacyTasks = new Dictionary<string, Task<string>>(StringComparer.Ordinal);
        var legacyElementKeys = new Dictionary<Guid, string>();

        foreach (var element in state.TextElements.Where(element => element.IsVisible))
        {
            if (!string.IsNullOrEmpty(element.DataSourceId) && sourceMap.TryGetValue(element.DataSourceId, out var source))
            {
                if (!dataSourceTasks.ContainsKey(element.DataSourceId))
                {
                    dataSourceTasks[element.DataSourceId] = dataSourceFetcher(source);
                }
            }
            else if (element.DynamicType == "Api" && !string.IsNullOrEmpty(element.ApiUrl))
            {
                string key = string.Join("\u001f", element.ApiUrl, element.ApiRegex, element.ApiFormatting, element.ApiPrefix, element.ApiSuffix, element.ApiTransformScript);
                if (!legacyTasks.ContainsKey(key))
                {
                    legacyTasks[key] = legacyApiFetcher(element);
                }
                legacyElementKeys[element.Id] = key;
            }
        }

        await Task.WhenAll(dataSourceTasks.Values.Concat(legacyTasks.Values));
        return new WallpaperRenderContext
        {
            DataSourceValues = dataSourceTasks.ToDictionary(pair => pair.Key, pair => pair.Value.Result, StringComparer.OrdinalIgnoreCase),
            LegacyApiValues = legacyElementKeys.ToDictionary(pair => pair.Key, pair => legacyTasks[pair.Value].Result)
        };
    }

    private static async Task<string> GetApiTextAsync(
        string url,
        string? regex,
        string? formatting,
        string? prefix = null,
        string? suffix = null,
        string? transformScript = null)
    {
        try
        {
            string content = await HttpClient.GetStringAsync(url);
            if (string.IsNullOrEmpty(regex)) return content;

            var match = Regex.Match(content, regex);
            if (!match.Success) return "(Regex Fail)";

            string extractedValue = match.Groups.Count > 1 ? match.Groups[1].Value : match.Value;
            extractedValue = ApplyApiFormatting(extractedValue, formatting, transformScript);
            return (prefix ?? "") + extractedValue + (suffix ?? "");
        }
        catch { return "(API Fail)"; }
    }

    internal static string ApplyApiFormatting(string value, string? formatting, string? transformScript = null)
    {
        DynamicDataTransformMode mode = formatting?.Contains("B -> MB/GB", StringComparison.OrdinalIgnoreCase) == true
            ? DynamicDataTransformMode.ByteSize
            : formatting?.Contains("转换脚本", StringComparison.OrdinalIgnoreCase) == true ||
              formatting?.TrimStart().StartsWith('{') == true
                ? DynamicDataTransformMode.Script
                : DynamicDataTransformMode.None;
        string? script = string.IsNullOrWhiteSpace(transformScript) && mode == DynamicDataTransformMode.Script
            ? formatting
            : transformScript;
        var result = DynamicValueTransformService.Apply(value, mode, script);
        return result.IsSuccess ? result.Value : value;
    }

    public static List<WallpaperState> GetDefaultPresets()
    {
        return
        [
            CreateBuiltInPreset("anime-sky-city", "天空之城 · 原创动漫", "anime-sky-city.jpg"),
            CreateBuiltInPreset("person-alpine-dawn", "湖畔晨曦 · 原创人物", "person-alpine-dawn.jpg"),
            CreateBuiltInPreset("abstract-neon-flow", "霓虹流光 · 原创抽象", "abstract-neon-flow.jpg"),
            CreateBuiltInPreset("ink-mountain-dawn", "云山日出 · 原创水墨", "ink-mountain-dawn.jpg"),
            CreateBuiltInPreset("misty-forest", "雾林秘境 · CC0", "misty-forest.jpg"),
            CreateBuiltInPreset("tropical-sunset", "热带落日 · CC0", "tropical-sunset.jpg"),
            CreateBuiltInPreset("city-night-lights", "城市夜航 · CC0", "city-night-lights.jpg"),
            CreateBuiltInPreset("earth-from-space", "太空地平线 · 公共领域", "earth-from-space.jpg")
        ];
    }

    internal static List<WallpaperState> MergeBuiltInWallpapers(
        IEnumerable<WallpaperState> saved,
        IEnumerable<WallpaperState> builtIns)
    {
        List<WallpaperState> result = saved.ToList();
        HashSet<string> existingIds = result
            .Where(item => !string.IsNullOrWhiteSpace(item.BuiltInId))
            .Select(item => item.BuiltInId!)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        foreach (WallpaperState builtIn in builtIns)
        {
            if (!string.IsNullOrWhiteSpace(builtIn.BuiltInId) && existingIds.Add(builtIn.BuiltInId))
                result.Add(builtIn);
        }
        return result;
    }

    private static List<WallpaperState> SeedBuiltInWallpapersIfNeeded(List<WallpaperState> saved)
    {
        AppSettings settings = SettingsService.LoadSettings();
        if (settings.BuiltInWallpaperCatalogVersion >= CurrentBuiltInWallpaperCatalogVersion)
            return saved;

        List<WallpaperState> merged = MergeBuiltInWallpapers(saved, GetDefaultPresets());
        OperationResult saveResult = SaveWallpapers(merged);
        if (!saveResult.IsSuccess) return merged;

        settings.BuiltInWallpaperCatalogVersion = CurrentBuiltInWallpaperCatalogVersion;
        try { SettingsService.SaveSettings(settings); }
        catch (Exception ex) { AppDataPath.LogError("WallpaperService.SeedBuiltInWallpapersIfNeeded", ex); }
        return merged;
    }

    private static WallpaperState CreateBuiltInPreset(string id, string name, string fileName) => new()
    {
        BuiltInId = id,
        Name = name,
        BackgroundImagePath = Path.Combine(AppContext.BaseDirectory, "Resources", "Wallpapers", fileName),
        BackgroundMode = WallpaperBackgroundMode.Image,
        BackgroundImageFitMode = WallpaperImageFitMode.Cover,
        DesignWidth = 3840,
        DesignHeight = 2160
    };
}
