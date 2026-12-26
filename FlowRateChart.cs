using System;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Media;

sealed class FlowRateChart : FrameworkElement
{
    public bool English;
    public string Caption;
    public RatePoint[] Points = Array.Empty<RatePoint>();
    public EffectMark[] Marks = Array.Empty<EffectMark>();
    public Func<string, Brush> Res = _ => Brushes.Gray;

    protected override void OnRender(DrawingContext drawing)
    {
        double width = ActualWidth, height = ActualHeight;
        if (width < 80 || height < 24) return;
        PlotSurface.Draw(this, drawing, Res("Card"));
        var dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        void Label(string text, double x, double y, string brush = "Sub") => drawing.DrawText(new FormattedText(
            text, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, new Typeface("Segoe UI"), 11, Res(brush), dpi), new Point(x, y));
        Label(Caption ?? (English ? "Captured IP traffic · KiB/s" : "Захваченный IP-трафик · КиБ/с"), 10, 6);
        if (width > 400) {
            Label(English ? "━ Out" : "━ Исход.", width - 155, 6, "Accent");
            Label(English ? "┄ In" : "┄ Вход.", width - 73, 6, "Accent2");
        }
        if (height < 63) return;
        if (Points.Length < 2 || !Points.Any(p => p.Available)) {
            Label(English ? "Waiting for a capture interval on this flow" : "Ожидание данных захвата для этого потока", 10, 29);
            return;
        }

        const double left = 44, top = 29, right = 10;
        double bottom = height - 21;
        double max = Math.Max(1, Points.Where(p => p.Available).Max(p => Math.Max(p.Up, p.Down)) / 1024d);
        double maxDuration = Math.Clamp((Points[^1].Time - Points[0].Time).TotalSeconds, .01, 120);
        DateTime from = Points[^1].Time.AddSeconds(-maxDuration);
        var grid = new Pen(Res("PanelOutline"), 1);
        for (int i = 0; i <= 3; i++) {
            double y = top + (bottom - top) * i / 3;
            drawing.DrawLine(grid, new Point(left, y), new Point(width - right, y));
        }
        Label(max.ToString("0.#", CultureInfo.CurrentCulture), 8, top - 5);
        Label("0", 8, bottom - 8);
        Label(English ? $"−{maxDuration:0} s" : $"−{maxDuration:0} с", left, bottom + 3);
        Label(English ? "latest" : "последний", width - 68, bottom + 3);

        void Plot(bool upload, string color, DashStyle dash)
        {
            var geometry = new StreamGeometry();
            using (var context = geometry.Open()) {
                bool active = false;
                DateTime previous = default;
                foreach (var point in Points) {
                    if (!point.Available || point.Time < from) { active = false; continue; }
                    double x = left + (width - left - right) * (point.Time - from).TotalSeconds / maxDuration;
                    double y = bottom - (bottom - top) * (upload ? point.Up : point.Down) / (1024 * max);
                    var p = new Point(x, y);
                    if (active && (point.Time - previous).TotalSeconds <= 3) context.LineTo(p, true, false);
                    else context.BeginFigure(p, false, false);
                    active = true;
                    previous = point.Time;
                }
            }
            geometry.Freeze();
            drawing.DrawGeometry(null, new Pen(Res(color), 1.7) { DashStyle = dash }, geometry);
        }
        Plot(true, "Accent", DashStyles.Solid);
        Plot(false, "Accent2", DashStyles.Dash);
        foreach (var mark in Marks)
        {
            if (mark.Time < from || mark.Time > Points[^1].Time) continue;
            double x = left + (width - left - right) * (mark.Time - from).TotalSeconds / maxDuration;
            string color = mark.Enabled ? "Good" : "Bad";
            drawing.DrawLine(new Pen(Res(color), 1) { DashStyle = DashStyles.Dot }, new Point(x, top), new Point(x, bottom));
            Label(mark.Enabled ? "ON" : "OFF", Math.Min(x + 2, width - 27), top, color);
        }
    }
}
