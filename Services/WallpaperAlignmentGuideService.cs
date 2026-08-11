namespace NewDesk.Services;

public sealed record WallpaperElementLayoutBox(
    Guid Id,
    double X,
    double Y,
    double Width,
    double Height);

public sealed record WallpaperAlignmentResult(
    double X,
    double Y,
    double? VerticalGuide,
    double? HorizontalGuide);

public sealed class WallpaperAlignmentGuideService
{
    public const double DefaultThreshold = 8;
    public const double DefaultMargin = 64;

    public WallpaperAlignmentResult Snap(
        double requestedX,
        double requestedY,
        double elementWidth,
        double elementHeight,
        double canvasWidth,
        double canvasHeight,
        IEnumerable<WallpaperElementLayoutBox> otherElements,
        double threshold = DefaultThreshold)
    {
        double maxX = Math.Max(0, canvasWidth - elementWidth);
        double maxY = Math.Max(0, canvasHeight - elementHeight);
        double x = Math.Clamp(requestedX, 0, maxX);
        double y = Math.Clamp(requestedY, 0, maxY);

        var xTargets = new List<(double Position, double Guide)>
        {
            (DefaultMargin, DefaultMargin),
            ((canvasWidth - elementWidth) / 2, canvasWidth / 2),
            (canvasWidth - DefaultMargin - elementWidth, canvasWidth - DefaultMargin)
        };
        var yTargets = new List<(double Position, double Guide)>
        {
            (DefaultMargin, DefaultMargin),
            ((canvasHeight - elementHeight) / 2, canvasHeight / 2),
            (canvasHeight - DefaultMargin - elementHeight, canvasHeight - DefaultMargin)
        };

        foreach (WallpaperElementLayoutBox other in otherElements)
        {
            xTargets.Add((other.X, other.X));
            xTargets.Add((other.X + other.Width / 2 - elementWidth / 2, other.X + other.Width / 2));
            xTargets.Add((other.X + other.Width - elementWidth, other.X + other.Width));
            yTargets.Add((other.Y, other.Y));
            yTargets.Add((other.Y + other.Height / 2 - elementHeight / 2, other.Y + other.Height / 2));
            yTargets.Add((other.Y + other.Height - elementHeight, other.Y + other.Height));
        }

        (double Position, double Guide)? nearestX = FindNearest(x, xTargets, threshold);
        (double Position, double Guide)? nearestY = FindNearest(y, yTargets, threshold);
        if (nearestX.HasValue) x = Math.Clamp(nearestX.Value.Position, 0, maxX);
        if (nearestY.HasValue) y = Math.Clamp(nearestY.Value.Position, 0, maxY);
        return new WallpaperAlignmentResult(x, y, nearestX?.Guide, nearestY?.Guide);
    }

    private static (double Position, double Guide)? FindNearest(
        double requested,
        IEnumerable<(double Position, double Guide)> targets,
        double threshold) => targets
        .Select(target => (Target: target, Distance: Math.Abs(target.Position - requested)))
        .Where(candidate => candidate.Distance <= threshold)
        .OrderBy(candidate => candidate.Distance)
        .Select(candidate => ((double Position, double Guide)?)candidate.Target)
        .FirstOrDefault();
}
