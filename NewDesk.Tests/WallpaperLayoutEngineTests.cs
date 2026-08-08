using System.Windows;
using NewDesk.Models.Ai.Configuration;
using NewDesk.Services;
using Xunit;

namespace NewDesk.Tests;

public sealed class WallpaperLayoutEngineTests
{
    [Fact]
    public void Layout_AllElementsWithinBounds()
    {
        var result = WallpaperLayoutEngine.CreateDraft(PlanWithThreeElements());
        var bounds = new Rect(0, 0, result.Draft.DesignWidth, result.Draft.DesignHeight);
        Assert.True(result.IsValid);
        Assert.All(result.ElementRects, rect => Assert.True(bounds.Contains(rect)));
    }

    [Fact]
    public void Layout_NoMajorOverlap()
    {
        var result = WallpaperLayoutEngine.CreateDraft(PlanWithThreeElements());
        Assert.True(result.IsValid);
        for (int first = 0; first < result.ElementRects.Count; first++)
        for (int second = first + 1; second < result.ElementRects.Count; second++)
            Assert.True(GetOverlap(result.ElementRects[first], result.ElementRects[second]) <= 0.2);
    }

    [Fact]
    public void Anchor_TopRight_CorrectPlacement()
    {
        var plan = new WallpaperDesignPlan
        {
            Name = "Top right",
            DesignWidth = 1000,
            DesignHeight = 500,
            Elements = [new WallpaperElementPlan { ElementType = "Text", Text = "Hello", Anchor = WallpaperAnchor.TopRight, FontSize = 30 }]
        };
        var result = WallpaperLayoutEngine.CreateDraft(plan);
        Rect rect = result.ElementRects.Single();
        Assert.InRange(rect.Right, 969, 971);
        Assert.InRange(rect.Top, 14, 16);
    }

    private static WallpaperDesignPlan PlanWithThreeElements() => new()
    {
        Name = "Layout",
        DesignWidth = 1200,
        DesignHeight = 800,
        Elements =
        [
            new WallpaperElementPlan { ElementType = "GregorianDate", Anchor = WallpaperAnchor.TopLeft, FontSize = 44 },
            new WallpaperElementPlan { ElementType = "DayOfWeek", Anchor = WallpaperAnchor.TopLeft, FontSize = 34 },
            new WallpaperElementPlan { ElementType = "Text", Text = "Focus", Anchor = WallpaperAnchor.BottomRight, FontSize = 40 }
        ]
    };

    private static double GetOverlap(Rect first, Rect second)
    {
        Rect intersection = Rect.Intersect(first, second);
        if (intersection.IsEmpty) return 0;
        return intersection.Width * intersection.Height /
               Math.Min(first.Width * first.Height, second.Width * second.Height);
    }
}
