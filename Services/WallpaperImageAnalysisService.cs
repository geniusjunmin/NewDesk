using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using NewDesk.Models;

namespace NewDesk.Services;

public sealed class WallpaperImageAnalysisService
{
    public int NetworkRequestCount => 0;

    public Task<WallpaperImageAnalysisResult> AnalyzeAsync(
        string imagePath,
        CancellationToken cancellationToken = default) =>
        Task.Run(() => Analyze(imagePath, cancellationToken), cancellationToken);

    public Task<WallpaperImageAnalysisResult> AnalyzeForTargetAsync(
        string imagePath,
        double targetWidth,
        double targetHeight,
        CancellationToken cancellationToken = default) =>
        Task.Run(() => AnalyzeForTarget(imagePath, targetWidth, targetHeight, cancellationToken), cancellationToken);

    public WallpaperImageAnalysisResult AnalyzeForTarget(
        string imagePath,
        double targetWidth,
        double targetHeight,
        CancellationToken cancellationToken = default)
    {
        BitmapFrame frame = Load(imagePath);
        if (targetWidth <= 0 || targetHeight <= 0)
            return AnalyzeBitmap(frame, frame.PixelWidth, frame.PixelHeight, new Int32Rect(0, 0, frame.PixelWidth, frame.PixelHeight), cancellationToken);

        Rect destination = WallpaperBackgroundRenderer.GetUniformToFillRect(
            new Size(frame.PixelWidth, frame.PixelHeight),
            new Size(targetWidth, targetHeight));
        double scale = destination.Width / frame.PixelWidth;
        int cropX = Math.Clamp((int)Math.Round(-destination.X / scale), 0, Math.Max(0, frame.PixelWidth - 1));
        int cropY = Math.Clamp((int)Math.Round(-destination.Y / scale), 0, Math.Max(0, frame.PixelHeight - 1));
        int cropWidth = Math.Clamp((int)Math.Round(targetWidth / scale), 1, frame.PixelWidth - cropX);
        int cropHeight = Math.Clamp((int)Math.Round(targetHeight / scale), 1, frame.PixelHeight - cropY);
        var crop = new Int32Rect(cropX, cropY, cropWidth, cropHeight);
        BitmapSource visible = cropX == 0 && cropY == 0 && cropWidth == frame.PixelWidth && cropHeight == frame.PixelHeight
            ? frame
            : new CroppedBitmap(frame, crop);
        return AnalyzeBitmap(visible, (int)Math.Round(targetWidth), (int)Math.Round(targetHeight), crop, cancellationToken);
    }

    private static WallpaperImageAnalysisResult Analyze(string imagePath, CancellationToken cancellationToken)
    {
        BitmapFrame frame = Load(imagePath);
        return AnalyzeBitmap(
            frame,
            frame.PixelWidth,
            frame.PixelHeight,
            new Int32Rect(0, 0, frame.PixelWidth, frame.PixelHeight),
            cancellationToken);
    }

    private static BitmapFrame Load(string imagePath)
    {
        if (!File.Exists(imagePath)) throw new FileNotFoundException("壁纸图片不存在。", imagePath);
        return BitmapFrame.Create(
            new Uri(imagePath, UriKind.Absolute),
            BitmapCreateOptions.IgnoreImageCache | BitmapCreateOptions.PreservePixelFormat,
            BitmapCacheOption.OnLoad);
    }

    private static WallpaperImageAnalysisResult AnalyzeBitmap(
        BitmapSource visible,
        int targetWidth,
        int targetHeight,
        Int32Rect sourceCrop,
        CancellationToken cancellationToken)
    {
        double scale = Math.Min(96d / visible.PixelWidth, 54d / visible.PixelHeight);
        scale = Math.Min(1, scale);
        BitmapSource sampled = scale < 1
            ? new TransformedBitmap(visible, new ScaleTransform(scale, scale))
            : visible;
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
                double value = RelativeLuminance(red, green, blue);
                luminance[(y * width) + x] = value;
                sum += value;
                var bucket = ((byte)(red / 32 * 32), (byte)(green / 32 * 32), (byte)(blue / 32 * 32));
                buckets[bucket] = buckets.GetValueOrDefault(bucket) + 1;
            }
        }

        double globalAverage = sum / luminance.Length;
        double globalVariance = luminance.Sum(value => Math.Pow(value - globalAverage, 2)) / luminance.Length;
        List<WallpaperImageGridCell> cells = BuildGrid(luminance, width, height);
        return new WallpaperImageAnalysisResult
        {
            Width = Math.Max(1, targetWidth),
            Height = Math.Max(1, targetHeight),
            AspectRatio = targetHeight == 0 ? 0 : targetWidth / (double)targetHeight,
            SourceCropX = sourceCrop.X,
            SourceCropY = sourceCrop.Y,
            SourceCropWidth = sourceCrop.Width,
            SourceCropHeight = sourceCrop.Height,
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
            for (int y = y0; y < y1 && y < height; y++)
            for (int x = x0; x < x1 && x < width; x++)
            {
                double value = luminance[(y * width) + x];
                values.Add(value);
                double strongestEdge = 0;
                if (x + 1 < width) strongestEdge = Math.Max(strongestEdge, Math.Abs(value - luminance[(y * width) + x + 1]));
                if (y + 1 < height) strongestEdge = Math.Max(strongestEdge, Math.Abs(value - luminance[((y + 1) * width) + x]));
                if (strongestEdge > 0.18) edgeCount++;
            }
            double average = values.Count == 0 ? 0 : values.Average();
            double variance = values.Count == 0 ? 0 : values.Sum(value => Math.Pow(value - average, 2)) / values.Count;
            result.Add(new WallpaperImageGridCell
            {
                Column = column,
                Row = row,
                AverageLuminance = average,
                LuminanceVariance = variance,
                EdgeDensity = values.Count == 0 ? 0 : Math.Clamp(edgeCount / (double)values.Count, 0, 1)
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
            List<WallpaperImageGridCell> selected = cells
                .Where(cell => definition.Item2.Contains(cell.Column) && definition.Item3.Contains(cell.Row)).ToList();
            double brightness = selected.Average(cell => cell.AverageLuminance);
            double variance = selected.Average(cell => cell.LuminanceVariance);
            double edge = selected.Average(cell => cell.EdgeDensity);
            return new WallpaperSafeTextZone
            {
                Name = definition.Item1,
                Brightness = brightness,
                LuminanceVariance = variance,
                EdgeDensity = edge,
                SafetyScore = SafetyScore(edge, variance),
                RecommendedTextColor = brightness >= 0.45 ? "#111111" : "#FFFFFF"
            };
        }).OrderByDescending(zone => zone.SafetyScore).Take(5).ToList();
    }

    internal static double SafetyScore(double edgeDensity, double luminanceVariance) =>
        Math.Clamp((1 - edgeDensity) * 0.7 + (1 - Math.Min(1, luminanceVariance * 8)) * 0.3, 0, 1);

    private static double RelativeLuminance(byte red, byte green, byte blue) =>
        (0.2126 * Linear(red / 255d)) + (0.7152 * Linear(green / 255d)) + (0.0722 * Linear(blue / 255d));

    private static double Linear(double channel) => channel <= 0.04045
        ? channel / 12.92
        : Math.Pow((channel + 0.055) / 1.055, 2.4);
}
