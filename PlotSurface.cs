using System;
using System.Windows;
using System.Windows.Media;

static class PlotSurface
{
    public static void Draw(FrameworkElement owner, DrawingContext drawing, Brush fallback, double fallbackRadius = 5)
    {
        var size = owner.RenderSize;
        if (size.Width <= 2 || size.Height <= 2) return;
        double radius = owner.TryFindResource("SurfaceCorner") is CornerRadius corner ? corner.TopLeft : fallbackRadius;
        var fill = owner.TryFindResource("SurfaceFill") as Brush ?? fallback;
        var outline = owner.TryFindResource("PlotOutline") as Pen;
        var inset = owner.TryFindResource("PlotInset") as Pen;
        drawing.DrawRoundedRectangle(fill, outline, new Rect(.5, .5, size.Width - 1, size.Height - 1), radius, radius);
        if (inset?.Brush is SolidColorBrush { Color.A: > 0 } && size.Width > 16 && size.Height > 16)
        {
            double innerRadius = Math.Max(0, radius - 2);
            drawing.DrawRoundedRectangle(null, inset, new Rect(3.5, 3.5, size.Width - 7, size.Height - 7),
                innerRadius, innerRadius);
        }
    }
}
