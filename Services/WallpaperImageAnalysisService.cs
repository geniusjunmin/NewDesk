using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using NewDesk.Models;

namespace NewDesk.Services;

public sealed class WallpaperImageAnalysisService
{
    public int NetworkRequestCount => 0;

    public Task<WallpaperImageAnalysisResult> AnalyzeAsync(
        string imagePath,
        CancellationToken cancellationToken = default)
    {
        return Task.Run(() => Analyze(imagePath, cancellationToken), cancellationToken);
    }

    private static WallpaperImageAnalysisResult Analyze(string imagePath, CancellationToken cancellationToken)
    {
        if (!File.Exists(imagePath)) throw new FileNotFoundException("壁纸图片不存在。", imagePath);
        var frame = BitmapFrame.Create(
            new Uri(imagePath, UriKind.Absolute),
            BitmapCreateOptions.IgnoreImageCache | BitmapCreateOptions.PreservePixelFormat,
            BitmapCacheOption.OnLoad);
        int originalWidth = frame.PixelWidth;
        int originalHeight = frame.PixelHeight;
        double scale = Math.Min(96d / originalWidth, 54d / originalHeight);
        scale = Math.Min(1, scale);
        BitmapSource sampled = scale < 1
            ? new TransformedBitmap(frame, new ScaleTransform(scale, scale))
            : frame;
        sampled = new FormatConvertedBitmap(sampled, PixelFormats.Bgra32, null, 0);
        if (sampled.CanFreeze) sampled.Freeze();

        int width = sampled.PixelWidth;
        int height = sampled.PixelHeight;
        int stride = width * 4;
        byte[] pixels = new byte[stride * height];
        sampled.CopyPixels(pixels, stride, 0);
        var luminance = new double[width * height];
        var buckets = new Dictionary<(byte R, byte G, byte B), int>();
        double sum = 0;
        for (int y = 0; y < height; y++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            for (int x = 0; x < width; x++)
            {
                int pixelIndex = (y * stride) + (x * 4);
                byte blue = pixels[pixelIndex];
                byte green = pixels[pixelIndex + 1];
                byte red = pixels[pixelIndex + 2];
                double value = ((0.2126 * red) + (0.7152 * green) + (0.0722 * blue)) / 255d;
                luminance[(y * width) + x] = value;
                sum += value;
                var bucket = ((byte)(red / 32 * 32), (byte)(green / 32 * 32), (byte)(blue / 32 * 32));
                buckets[bucket] = buckets.GetValueOrDefault(bucket) + 1;
            }
        }

        double globalAverage = sum / luminance.Length;
        double globalVariance = luminance.Sum(value => Math.Pow(value - globalAverage, 2)) / luminance.Length;
        var cells = BuildGrid(luminance, width, height);
        return new WallpaperImageAnalysisResult
        {
            Width = originalWidth,
            Height = originalHeight,
            AspectRatio = originalHeight == 0 ? 0 : originalWidth / (double)originalHeight,
            GlobalLuminance = globalAverage,
            GlobalContrast = Math.Sqrt(globalVariance),
            TopDominantColors = buckets.OrderByDescending(pair => pair.Value).Take(5)
                .Select(pair => $"#{pair.Key.R:X2}{pair.Key.G:X2}{pair.Key.B:X2}").ToList(),
            GridAnalysis = cells,
            SafeTextZones = BuildSafeZones(cells)
        };
    }

    private static List<WallpaperImageGridCell> BuildGrid(double[] luminance, int width, int height)
    {
        var result = new List<WallpaperImageGridCell>(24);
        for (int row = 0; row < 4; row++)
        for (int column = 0; column < 6; column++)
        {
            int x0 = column * width / 6;
            int x1 = Math.Max(x0 + 1, (column + 1) * width / 6);
            int y0 = row * height / 4;
            int y1 = Math.Max(y0 + 1, (row + 1) * height / 4);
            var values = new List<double>((x1 - x0) * (y1 - y0));
            int edgeCount = 0;
            int edgeComparisons = 0;
            for (int y = y0; y < y1 && y < height; y++)
            for (int x = x0; x < x1 && x < width; x++)
            {
                double value = luminance[(y * width) + x];
                values.Add(value);
                double edge = 0;
                if (x + 1 < width) { edge += Math.Abs(value - luminance[(y * width) + x + 1]); edgeComparisons++; }
                if (y + 1 < height) { edge += Math.Abs(value - luminance[((y + 1) * width) + x]); edgeComparisons++; }
                if (edge > 0.25) edgeCount++;
            }
            double average = values.Count == 0 ? 0 : values.Average();
            double variance = values.Count == 0 ? 0 : values.Sum(value => Math.Pow(value - average, 2)) / values.Count;
            result.Add(new WallpaperImageGridCell
            {
                Column = column,
                Row = row,
                AverageLuminance = average,
                LuminanceVariance = variance,
                EdgeDensity = edgeComparisons == 0 ? 0 : Math.Clamp(edgeCount / (double)values.Count, 0, 1)
            });
        }
        return result;
    }

    private static List<WallpaperSafeTextZone> BuildSafeZones(List<WallpaperImageGridCell> cells)
    {
        var definitions = new[]
        {
            ("TopLeft", new[]{0,1}, new[]{0,1}), ("TopRight", new[]{4,5}, new[]{0,1}),
            ("CenterLeft", new[]{0,1}, new[]{1,2}), ("Center", new[]{2,3}, new[]{1,2}),
            ("CenterRight", new[]{4,5}, new[]{1,2}), ("BottomLeft", new[]{0,1}, new[]{2,3}),
            ("BottomRight", new[]{4,5}, new[]{2,3})
        };
        return definitions.Select(definition =>
        {
            var selected = cells.Where(cell => definition.Item2.Contains(cell.Column) && definition.Item3.Contains(cell.Row)).ToList();
            double brightness = selected.Average(cell => cell.AverageLuminance);
            double variance = selected.Average(cell => cell.LuminanceVariance);
            double edge = selected.Average(cell => cell.EdgeDensity);
            return new WallpaperSafeTextZone
            {
                Name = definition.Item1,
                Brightness = brightness,
                LuminanceVariance = variance,
                EdgeDensity = edge,
                SafetyScore = Math.Clamp((1 - edge) * 0.7 + (1 - Math.Min(1, variance * 8)) * 0.3, 0, 1),
                RecommendedTextColor = brightness >= 0.55 ? "#111111" : "#FFFFFF"
            };
        }).OrderByDescending(zone => zone.SafetyScore).Take(5).ToList();
    }
}
