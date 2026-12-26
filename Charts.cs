using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;

class ScenarioTimeline : FrameworkElement
{
    public Scenario Plan;
    public string Selected;
    public double Playhead, PixelsPerSecond = 20, Offset, Snap = 0.1;
    public bool Compact;
    public Func<string, Brush> Res = _ => Brushes.Gray;
    public event Action<string> Pick;
    public event Action<string, double> Move;
    readonly List<(Rect rect, ScenarioClip clip)> hits = new();
    NetworkConfig[] preview;
    Scenario previewPlan;
    double previewScale, previewOffset, previewWidth;
    public void InvalidatePlan() { preview = null; InvalidateVisual(); }
    ScenarioClip dragging;
    double downX, original;
    public ScenarioTimeline()
    {
        ClipToBounds = true; Focusable = true;
        MouseLeftButtonDown += (_, e) => { var hit = hits.LastOrDefault(x => x.rect.Contains(e.GetPosition(this))); if (hit.clip == null) return; Pick?.Invoke(hit.clip.Id); if (!Compact) { dragging = hit.clip; original = dragging.Start; downX = e.GetPosition(this).X; CaptureMouse(); } e.Handled = true; };
        MouseLeftButtonUp += (_, e) => { if (dragging == null) return; if (Math.Abs(e.GetPosition(this).X - downX) < 4) { dragging = null; ReleaseMouseCapture(); return; } double start = Math.Max(0, original + (e.GetPosition(this).X - downX) / PixelsPerSecond); if (Snap > 0) start = Math.Round(start / Snap) * Snap; Move?.Invoke(dragging.Id, start); dragging = null; ReleaseMouseCapture(); };
        LostMouseCapture += (_, _) => dragging = null;
    }
    FormattedText Text(string s, double size, Brush b) => new(s, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, new Typeface("Segoe UI"), size, b, VisualTreeHelper.GetDpi(this).PixelsPerDip);
    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth, h = ActualHeight; if (w < 50 || Plan == null) return; hits.Clear(); PlotSurface.Draw(this, dc, Res("Track"));
        double scale = Compact ? (w - 16) / Math.Max(1, Plan.Length) : PixelsPerSecond, start = Compact ? 0 : Offset;
        dc.DrawText(Text((L.I == 1 ? "Timeline · s" : "Шкала времени · с") + (Compact ? "" : L.I == 1 ? "     Planned effects ↓ / ↑" : "     Эффекты по плану ↓ / ↑"), 11, Res("Sub")), new Point(8, 4));
        if (Plan.Clips.Count == 0)
        {
            dc.DrawText(Text(L.I == 1 ? "Add a step to preview its timing." : "Добавьте шаг для предпросмотра.", 11, Res("Sub")), new Point(8, 31));
            return;
        }
        double grid = Compact ? Math.Max(1, Math.Ceiling(Plan.Length / 8)) : Math.Max(0.1, Math.Ceiling(60 / scale));
        for (double t = Math.Floor(start / grid) * grid; t < start + w / scale; t += grid) { double x = 8 + (t - start) * scale; dc.DrawLine(new Pen(Res("Sub"), 0.3), new(x, 22), new(x, h)); dc.DrawText(Text(t.ToString("0.#"), 10, Res("Sub")), new(x + 2, h - 17)); }
        var lanes = new List<double>();
        foreach (var clip in Plan.Clips.OrderBy(x => x.Start))
        {
            if (clip.End < start || clip.Start > start + w / scale) continue;
            int lane = 0; while (lane < lanes.Count && lanes[lane] > clip.Start) lane++; if (lane == lanes.Count) lanes.Add(0); lanes[lane] = clip.End;
            double y = Compact ? 26 : 28 + lane * 34; if (y > (Compact ? h - 25 : Math.Clamp(h * .35, 28, 110))) continue;
            var rect = new Rect(8 + (clip.Start - start) * scale, y, Math.Max(2, clip.Duration * clip.Repeat * scale - 2), Compact ? 26 : 28);
            dc.DrawRoundedRectangle(Res(clip.Id == Selected ? "Accent2" : "Accent"), new Pen(Res("Text"), clip.Id == Selected ? 2 : 0), rect, 3, 3);
            if (rect.Width > 24) { dc.PushClip(new RectangleGeometry(rect)); dc.DrawText(Text(clip.Name, 11, Res("OnAccent")), new(rect.X + 4, rect.Y + 5)); dc.Pop(); }
            hits.Add((rect, clip));
            if (!Compact && rect.Width > 95 && (clip.RampIn > 0 || clip.RampOut > 0))
            {
                dc.PushClip(new RectangleGeometry(rect));
                var label = Text($"↑ {clip.RampIn:0.#}s   ↓ {clip.RampOut:0.#}s", 9, Res("OnAccent"));
                dc.DrawText(label, new Point(rect.Right - label.Width - 5, rect.Bottom - 11)); dc.Pop();
            }
        }
        if (!Compact && h >= 230) DrawEffects(dc, scale, start, Math.Min(118, 66 + Math.Max(0, lanes.Count - 1) * 34), w, h);
        foreach (var m in Plan.Markers) { double x = 8 + (m.Time - start) * scale; dc.DrawLine(new Pen(Res("Sub"), 1) { DashStyle = DashStyles.Dash }, new(x, 24), new(x, h - 20)); }
        double px = 8 + (Playhead - start) * scale; dc.DrawLine(new Pen(Res("Bad"), 2), new(px, 22), new(px, h));
    }
    void DrawEffects(DrawingContext dc, double scale, double start, double top, double width, double height)
    {
        if (preview == null || previewPlan != Plan || previewScale != scale || previewOffset != start || previewWidth != width) {
            previewPlan = Plan; previewScale = scale; previewOffset = start; previewWidth = width;
            int count = Math.Clamp((int)width, 80, 360); preview = new NetworkConfig[count]; double length = Plan.Length;
            for (int i = 0; i < count; i++) { double time = start + (width - 16) / scale * i / (count - 1); preview[i] = time >= length ? new() : Plan.Evaluate(time, new()); }
        }
        double rowHeight = (height - top - 22) / 3;
        Plot(L.I == 1 ? "Delay · ms" : "Задержка · мс", p => p.DelayOn ? p.Delay : 0, 0);
        Plot(L.I == 1 ? "Loss · %" : "Потери · %", p => p.LossOn ? p.Loss : 0, 1);
        Plot(L.I == 1 ? "Bandwidth · KiB/s (gaps = unlimited)" : "Лимит скорости · KiB/s (пробел = без лимита)", p => p.BwOn ? p.Kbps : -1, 2);
        void Plot(string label, Func<EffectProfile,double> get, int row) {
            double y = top + row * rowHeight, max = 1;
            foreach (var v in preview) if(v.Enabled)max=Math.Max(max,Math.Max(get(v.Inbound),get(v.Outbound)));
            bool any=preview.Any(v=>v.Enabled&&(get(v.Inbound)>=0||get(v.Outbound)>=0));
            dc.DrawText(Text(label + "  ·  " + (any?max.ToString("0.#"):"∞"), 9, Res("Sub")),new(8,y));
            double baseY=y+rowHeight-5, plotHeight=Math.Max(5,rowHeight-23);
            dc.DrawLine(new Pen(Res("Sub"),.25),new(8,baseY),new(width-8,baseY));
            for(int direction=0;direction<2;direction++) {
                var geometry=new StreamGeometry();using(var g=geometry.Open()){bool open=false;for(int i=0;i<preview.Length;i++){double v=preview[i].Enabled?get(direction==0?preview[i].Inbound:preview[i].Outbound):0;if(v<0){open=false;continue;}var point=new Point(8+(width-16)*i/(preview.Length-1),baseY-plotHeight*v/max);if(!open){g.BeginFigure(point,false,false);open=true;}else g.LineTo(point,true,false);}}
                geometry.Freeze();dc.DrawGeometry(null,new Pen(Res(direction==0?"Accent":"Accent2"),direction==0?2:1){DashStyle=direction==0?DashStyles.Solid:DashStyles.Dash},geometry);
            }
        }
    }
}
class TelemetryChart : FrameworkElement
{
    readonly Queue<(double time, double delay, double held, int queue)> values = new();
    public Func<string, Brush> Res = _ => Brushes.Gray;
    double first = -1;
    ProbeSample[] probes = Array.Empty<ProbeSample>();
    public void SetProbes(ProbeSample[] value) { probes = value; }
    public void Push(Engine e, RunReport report) { double t = Engine.Now() / 1000; if (first < 0) first = t; values.Enqueue((t - first, e.LiveDelay, e.ActualHoldMs, e.Qn)); while (values.Count > 512) values.Dequeue(); InvalidateVisual(); }
    FormattedText Text(string s, double size, Brush b) => new(s, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, new Typeface("Segoe UI"), size, b, VisualTreeHelper.GetDpi(this).PixelsPerDip);
    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth, h = ActualHeight; if (w < 90) return; var a = values.ToArray();
        PlotSurface.Draw(this, dc, Res("Track"));
        Plot(0, h / 4 - 8, "Added delay / actual residence (ms)", a.Select(v => v.delay).ToArray(), a.Select(v => v.held).ToArray(), a.Select(v => v.time).ToArray());
        Plot(h / 4, h / 4 - 8, "Queue (packets)", a.Select(v => (double)v.queue).ToArray(), null, a.Select(v => v.time).ToArray());
        Plot(2 * h / 4, h / 4 - 8, "Measured RTT (ms) · ICMP", probes.Select(v => v.Rtt).ToArray(), null, probes.Select(v => v.Time).ToArray());
        Plot(3 * h / 4, h / 4 - 12, "RTT jitter (ms) · mean successive variation / 20 probes", probes.Select(v => v.Jitter).ToArray(), null, probes.Select(v => v.Time).ToArray());
        dc.DrawText(Text("Time (s) · each panel: last 60 s, latest at right", 10, Res("Sub")), new(8, h - 13));
        void Plot(double top, double ph, string title, double[] series, double[] second, double[] times)
        {
            dc.DrawText(Text(title, 11, Res("Text")), new(8, top + 4)); if (series.Length < 2) return; double max = Math.Max(1, series.Concat(second ?? Array.Empty<double>()).Max());
            for (int i = 0; i < 3; i++) { double y = top + 28 + (ph - 38) * i / 2; dc.DrawText(Text((max * (1 - i / 2.0)).ToString("0.#"), 9, Res("Sub")), new(3, y)); dc.DrawLine(new Pen(Res("Sub"), 0.3), new(40, y), new(w - 6, y)); }
            Draw(series, "Accent"); if (second != null) { Draw(second, "Accent2"); dc.DrawText(Text("Added / residence", 10, Res("Accent2")), new(Math.Max(8, w - 120), top + 4)); }
            void Draw(double[] s, string brush) { var geo = new StreamGeometry(); using (var g = geo.Open()) { bool open = false; for (int i = 0; i < s.Length; i++) { if (s[i] < 0) { open = false; continue; } if (times[i] < times[^1] - 60 && (i + 1 >= s.Length || times[i + 1] < times[^1] - 60)) continue; var pt = new Point(40 + (w - 48) * (1 - (times[^1] - times[i]) / 60), top + 28 + (ph - 38) * (1 - s[i] / max)); if (!open) { g.BeginFigure(pt, false, false); open = true; } else g.LineTo(pt, true, false); } } dc.PushClip(new RectangleGeometry(new Rect(40, top + 28, w - 48, ph - 38))); dc.DrawGeometry(null, new Pen(Res(brush), 1.5), geo); dc.Pop(); }
        }
    }
}
