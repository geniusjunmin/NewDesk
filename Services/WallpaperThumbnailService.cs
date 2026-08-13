using System.Collections.Concurrent;
using System.IO;
using System.Windows.Media.Imaging;

namespace NewDesk.Services;

public static class WallpaperThumbnailService
{
    private const int MaxCachedThumbnails = 96;
    private static readonly ConcurrentDictionary<ThumbnailKey, Lazy<Task<BitmapSource?>>> Cache = new();
    private static readonly ConcurrentQueue<ThumbnailKey> CacheOrder = new();
    private static readonly SemaphoreSlim DecoderGate = new(2, 2);

    public static Task<BitmapSource?> GetAsync(string? path, int decodeWidth, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path)) return Task.FromResult<BitmapSource?>(null);

        string fullPath;
        long lastWriteTicks;
        try
        {
            fullPath = Path.GetFullPath(path);
            lastWriteTicks = File.GetLastWriteTimeUtc(fullPath).Ticks;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return Task.FromResult<BitmapSource?>(null);
        }

        var key = new ThumbnailKey(fullPath, Math.Clamp(decodeWidth, 16, 1920), lastWriteTicks);
        Lazy<Task<BitmapSource?>> candidate = new(
            () => DecodeAsync(key),
            LazyThreadSafetyMode.ExecutionAndPublication);
        Lazy<Task<BitmapSource?>> cached = Cache.GetOrAdd(key, candidate);
        if (ReferenceEquals(candidate, cached))
        {
            CacheOrder.Enqueue(key);
            TrimCache();
        }
        return cancellationToken.CanBeCanceled ? cached.Value.WaitAsync(cancellationToken) : cached.Value;
    }

    internal static void ClearCache()
    {
        Cache.Clear();
        while (CacheOrder.TryDequeue(out _)) { }
    }

    internal static int CachedCount => Cache.Count;

    private static async Task<BitmapSource?> DecodeAsync(ThumbnailKey key)
    {
        await DecoderGate.WaitAsync().ConfigureAwait(false);
        try
        {
            return await Task.Run(() => Decode(key)).ConfigureAwait(false);
        }
        finally
        {
            DecoderGate.Release();
        }
    }

    private static BitmapSource? Decode(ThumbnailKey key)
    {
        try
        {
            using FileStream stream = new(key.Path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            var image = new BitmapImage();
            image.BeginInit();
            image.CacheOption = BitmapCacheOption.OnLoad;
            image.CreateOptions = BitmapCreateOptions.PreservePixelFormat;
            image.DecodePixelWidth = key.DecodeWidth;
            image.StreamSource = stream;
            image.EndInit();
            image.Freeze();
            return image;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException or InvalidOperationException)
        {
            return null;
        }
    }

    private static void TrimCache()
    {
        while (Cache.Count > MaxCachedThumbnails && CacheOrder.TryDequeue(out ThumbnailKey oldest))
            Cache.TryRemove(oldest, out _);
    }

    private readonly record struct ThumbnailKey(string Path, int DecodeWidth, long LastWriteTicks);
}
