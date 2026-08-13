using System.Windows;
using System.Windows.Documents;
using System.Windows.Media;

namespace NewDesk.Services.Tutorials;

public sealed class TutorialSpotlightAdorner : Adorner
{
    private readonly FrameworkElement _target;
    private Rect _targetRect;

    public TutorialSpotlightAdorner(UIElement adornedElement, FrameworkElement target) : base(adornedElement)
    {
        _target = target;
        IsHitTestVisible = false;
        UpdateGeometry();
    }

    public void UpdateGeometry()
    {
        try
        {
            Point origin = _target.TranslatePoint(new Point(), AdornedElement);
            _targetRect = new Rect(origin.X - 6, origin.Y - 6, _target.ActualWidth + 12, _target.ActualHeight + 12);
        }
        catch { _targetRect = Rect.Empty; }
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext drawingContext)
    {
        if (_targetRect.IsEmpty) return;
        Rect bounds = new(AdornedElement.RenderSize);
        var overlay = new PathGeometry
        {
            FillRule = FillRule.EvenOdd,
            Figures =
            {
                RectangleFigure(bounds),
                RoundedFigure(_targetRect, 10)
            }
        };
        drawingContext.DrawGeometry(new SolidColorBrush(Color.FromArgb(100, 3, 7, 18)), null, overlay);
        var glow = new Pen(new SolidColorBrush(Color.FromArgb(225, 59, 130, 246)), 3);
        drawingContext.DrawRoundedRectangle(null, glow, _targetRect, 10, 10);
    }

    private static PathFigure RectangleFigure(Rect rect) => new(rect.TopLeft,
        [new LineSegment(rect.TopRight, true), new LineSegment(rect.BottomRight, true), new LineSegment(rect.BottomLeft, true)], true);

    private static PathFigure RoundedFigure(Rect rect, double radius)
    {
        var geometry = new RectangleGeometry(rect, radius, radius);
        return geometry.GetFlattenedPathGeometry().Figures[0];
    }
}
