using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Media;

record MetricTrace(string Name, string Resource, IReadOnlyList<(DateTimeOffset time, double? value)> Samples);

sealed class MonitoringChart : FrameworkElement
{
    static readonly Typeface Font = new("Segoe UI");
    IReadOnlyList<MetricTrace> traces = Array.Empty<MetricTrace>();
    string emptyText = "";
    string unit = "";
    double? scale;
    public double WindowSeconds = 60;
    MonitorReading lastSystemReading;
    double lastSystemWindow;
    public bool NeedsSystemSample(MonitorReading reading)
    {
        if (ReferenceEquals(lastSystemReading, reading) && lastSystemWindow == WindowSeconds) return false;
        lastSystemReading = reading;
        lastSystemWindow = WindowSeconds;
        return true;
    }

    public void Update(IReadOnlyList<MetricTrace> data, string units, string empty, double? maximum = null)
    {
        traces = data;
        unit = units;
        emptyText = empty;
        scale = maximum;
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext dc)
    {
        if (ActualWidth < 30 || ActualHeight < 30) return;
        var track = TryFindResource("Track") as Brush ?? Brushes.DimGray;
        var label = TryFindResource("Sub") as Brush ?? Brushes.White;
        double dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        FormattedText Text(string text) => new(text, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, Font, 10, label, dpi);
        var plot = new Rect(5, 16, Math.Max(1, ActualWidth - 10), Math.Max(1, ActualHeight - 36));
        PlotSurface.Draw(this, dc, track);
        var newest = DateTimeOffset.UtcNow;
        var oldest = newest.AddSeconds(-WindowSeconds);
        var values = traces.SelectMany(trace => trace.Samples)
            .Where(point => point.time >= oldest && point.value is double value && double.IsFinite(value)).ToArray();
        if (values.Length == 0)
        {
            var message = Text(emptyText);
            if (ActualWidth > 18) message.MaxTextWidth = ActualWidth - 16;
            dc.DrawText(message, new Point(8, 8));
            return;
        }
        double max = scale ?? Math.Max(.001, values.Max(p => p.value.Value));
        var grid = new Pen(label, .5);
        dc.PushOpacity(.28);
        for (int i = 0; i <= 4; i++)
        {
            double y = plot.Top + plot.Height * i / 4;
            dc.DrawLine(grid, new Point(plot.Left, y), new Point(plot.Right, y));
        }
        dc.Pop();
        dc.DrawText(Text($"{max:0.##} {unit}"), new Point(plot.Left + 2, 0));
        dc.PushClip(new RectangleGeometry(plot));
        for (int i = 0; i < traces.Count; i++)
        {
            var trace = traces[i];
            var color = TryFindResource(trace.Resource) as Brush ?? label;
            var path = new StreamGeometry();
            using (var draw = path.Open())
            {
                DateTimeOffset? previous = null;
                foreach (var (time, value) in trace.Samples)
                {
                    if (time < oldest || value is not double n || !double.IsFinite(n))
                    {
                        previous = null;
                        continue;
                    }
                    var point = new Point(plot.Right - (newest - time).TotalSeconds * plot.Width / WindowSeconds,
                        plot.Bottom - Math.Clamp(n / max, 0, 1) * (plot.Height - 2) - 1);
                    if (previous is { } earlier && (time - earlier).TotalSeconds <= 5)
                        draw.LineTo(point, true, false);
                    else
                    {
                        draw.BeginFigure(point, false, false);
                        dc.DrawEllipse(color, null, point, 1.6, 1.6);
                    }
                    previous = time;
                }
            }
            path.Freeze();
            dc.DrawGeometry(null, new Pen(color, 1.6) { DashStyle = i == 0 ? DashStyles.Solid : DashStyles.Dash }, path);
        }
        dc.Pop();
        dc.DrawText(Text(string.Join("   ", traces.Select((trace, index) => (index == 0 ? "━ " : "┄ ") + trace.Name))), new Point(7, ActualHeight - 17));
    }
}
