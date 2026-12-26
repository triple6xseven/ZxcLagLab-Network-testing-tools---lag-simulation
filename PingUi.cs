using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;

class PingSeries {
    public const int Cap = 900;
    public PingServer Srv; public Color Col; public bool Busy;
    readonly float[] v = new float[Cap]; readonly bool[] lag = new bool[Cap]; readonly double[] ts = new double[Cap];
    int head, count; readonly object lk = new();

    public static double Now() => Stopwatch.GetTimestamp() * 1000.0 / Stopwatch.Frequency;

    public void Add(float ms, bool lagOn) { lock (lk) { v[head] = ms; lag[head] = lagOn; ts[head] = Now(); head = (head + 1) % Cap; if (count < Cap) count++; } }
    public void Clear() { lock (lk) { head = 0; count = 0; } }

    // последние n отсчётов от старого к новому; -1 = потеря; dt = время отсчёта в мс
    public int Last(int n, float[] dv, bool[] dl, double[] dt) {
        lock (lk) {
            int got = Math.Min(Math.Min(n, count), dv.Length), s = (head - got + Cap) % Cap;
            for (int i = 0; i < got; i++) { int k = (s + i) % Cap; dv[i] = v[k]; dl[i] = lag[k]; dt[i] = ts[k]; }
            return got;
        }
    }
}

class PingMon {
    public readonly List<PingSeries> Series = new();
    public int IntervalMs = 1000; public Func<bool> LagOn = () => false; public long Ver;
    CancellationTokenSource cts;
    public bool Running => cts != null;

    public void Toggle() { if (cts != null) Stop(); else Start(); }
    public void Start() { if (cts != null) return; cts = new CancellationTokenSource(); foreach (var s in Series) if (s.Srv.On) Run(s); }
    public void Stop() { cts?.Cancel(); cts = null; }
    public void Run(PingSeries s) { if (cts == null || s.Busy || !s.Srv.On) return; s.Busy = true; _ = Loop(s, cts.Token); }

    async Task Loop(PingSeries s, CancellationToken ct) {
        try {
            using var png = new Ping();
            while (!ct.IsCancellationRequested && s.Srv.On) {
                string host = s.Srv.Host == "gateway" ? Gateway() : s.Srv.Host;
                float ms = -1;
                try { var r = await png.SendPingAsync(host, 1500); if (r.Status == IPStatus.Success) ms = r.RoundtripTime; }
                catch (Exception e) { if (Log.Dbg) Log.D("ping " + host + ": " + e.Message); }
                if (ct.IsCancellationRequested) break;
                s.Add(ms, LagOn()); Interlocked.Increment(ref Ver);
                try { await Task.Delay(IntervalMs, ct); } catch { break; }
            }
        } finally { s.Busy = false; }
    }

    static string Gateway() {
        try {
            foreach (var ni in NetworkInterface.GetAllNetworkInterfaces()) {
                if (ni.OperationalStatus != OperationalStatus.Up || ni.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;
                var gw = ni.GetIPProperties().GatewayAddresses.FirstOrDefault(g => g.Address.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork && !g.Address.Equals(IPAddress.Any));
                if (gw != null) return gw.Address.ToString();
            }
        } catch { }
        return "192.168.0.1";
    }
}

// Живой график: несколько серверов сразу, полосы на фоне = моменты, когда zxc mode был включён.
// Плавный режим рисует по реальному времени, поэтому линия едет без рывков.
class PingChart : FrameworkElement {
    class B { public float[] V = new float[PingSeries.Cap]; public bool[] L = new bool[PingSeries.Cap]; public double[] T = new double[PingSeries.Cap]; public int N; public Pen Pen; }
    public List<PingSeries> Series = new(); public int WindowSec = 60, IntervalMs = 1000; public bool Smooth = true;
    public Func<string, Brush> Res = _ => Brushes.Gray;
    readonly Dictionary<PingSeries, B> bufs = new();
    static readonly double[] Steps = { 60, 100, 150, 200, 300, 500, 800, 1000, 1500, 2000 };
    double mx = -1;

    public PingChart() {
        Height = 210; MinWidth = 220; ClipToBounds = true; Cursor = Cursors.Cross;
        MouseMove += (_, e) => { mx = e.GetPosition(this).X; InvalidateVisual(); };
        MouseLeave += (_, _) => { mx = -1; InvalidateVisual(); };
    }

    FormattedText Txt(string s, double size, Brush b) =>
        new FormattedText(s, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, new Typeface("Segoe UI"), size, b, VisualTreeHelper.GetDpi(this).PixelsPerDip);

    static double Nice(double v) { foreach (var s in Steps) if (v <= s) return s; return Math.Ceiling(v / 500) * 500; }

    protected override void OnRender(DrawingContext dc) {
        double W = ActualWidth, H = ActualHeight;
        if (W < 80 || H < 60) return;
        Brush track = Res("Track"), sub = Res("Sub"), text = Res("Text"), acc2 = Res("Accent2"), bad = Res("Bad"), card = Res("Card");
        PlotSurface.Draw(this, dc, track, 12);
        const double PL = 40, PT = 12, PR = 10, PB = 8;
        double pw = W - PL - PR, ph = H - PT - PB;
        double span = WindowSec * 1000.0, now = PingSeries.Now();
        int n0 = Math.Max(2, (int)(span / Math.Max(100, IntervalMs))), want = Smooth ? n0 + 3 : n0;
        double Xof(B bb, int i) => Smooth ? PL + pw * (1 - (now - bb.T[i]) / span) : PL + pw * (n0 - bb.N + i) / (double)(n0 - 1);

        double top = 0; bool any = false;
        foreach (var s in Series.ToList()) {
            if (!s.Srv.On) continue;
            if (!bufs.TryGetValue(s, out var b)) { b = new B { Pen = new Pen(new SolidColorBrush(s.Col), 1.8) { LineJoin = PenLineJoin.Round } }; b.Pen.Freeze(); bufs[s] = b; }
            b.N = s.Last(want, b.V, b.L, b.T);
            for (int i = 0; i < b.N; i++) if (!Smooth || Xof(b, i) >= PL - 2) top = Math.Max(top, b.V[i]);
            if (b.N > 0) any = true;
        }
        double ymax = Nice(Math.Max(40, top * 1.15));
        var gridPen = new Pen(sub, 0.5) { DashStyle = DashStyles.Dot };
        for (int i = 0; i <= 4; i++) {
            double y = PT + ph * i / 4;
            dc.DrawLine(gridPen, new Point(PL, y), new Point(PL + pw, y));
            var t = Txt($"{ymax * (4 - i) / 4:0}", 10, sub); dc.DrawText(t, new Point(PL - t.Width - 5, y - t.Height / 2));
        }
        if (!any) { var t = Txt("—", 18, sub); dc.DrawText(t, new Point(PL + pw / 2 - t.Width / 2, PT + ph / 2 - t.Height / 2)); return; }

        var first = Series.FirstOrDefault(s => s.Srv.On && bufs.ContainsKey(s) && bufs[s].N > 0);
        if (first != null) {
            var fb = bufs[first];
            Brush band = acc2 is SolidColorBrush sc ? new SolidColorBrush(Color.FromArgb(46, sc.Color.R, sc.Color.G, sc.Color.B)) : Brushes.Transparent;
            int st = -1;
            for (int i = 0; i <= fb.N; i++) {
                bool on = i < fb.N && fb.L[i];
                if (on && st < 0) st = i;
                if (!on && st >= 0) {
                    double x1 = Math.Max(PL, Xof(fb, st)), x2 = Math.Min(PL + pw, Xof(fb, i - 1));
                    if (x2 > x1) dc.DrawRectangle(band, null, new Rect(x1, PT, Math.Max(2, x2 - x1), ph));
                    st = -1;
                }
            }
        }

        dc.PushClip(new RectangleGeometry(new Rect(PL,PT,pw,ph)));
        var lossPen = new Pen(bad, 1.5);
        foreach (var s in Series) {
            if (!s.Srv.On || !bufs.TryGetValue(s, out var b) || b.N < 1) continue;
            var geo = new StreamGeometry();
            using (var g = geo.Open()) {
                bool open = false, lastOk = false; double lastY = 0;
                for (int i = 0; i < b.N; i++) {
                    double x = Xof(b, i);
                    if (x < PL && (i+1>=b.N || Xof(b,i+1)<PL)) continue;
                    if (b.V[i] < 0) { open = false; lastOk = false; dc.DrawLine(lossPen, new Point(Math.Max(PL, x), PT + ph - 9), new Point(Math.Max(PL, x), PT + ph)); continue; }
                    double y = PT + ph - Math.Min(1, b.V[i] / ymax) * ph;
                    var pt = new Point(x, y);
                    if (!open) { g.BeginFigure(pt, false, false); open = true; } else g.LineTo(pt, true, true);
                    lastY = y; lastOk = true;
                }
                if (Smooth && open && lastOk) g.LineTo(new Point(PL + pw, lastY), true, true);   // линия тянется до «сейчас»
            }
            geo.Freeze(); dc.DrawGeometry(null, b.Pen, geo);
        }

        dc.Pop();
        if (mx >= PL && mx <= PL + pw) {
            dc.DrawLine(new Pen(text, 0.8), new Point(mx, PT), new Point(mx, PT + ph));
            var lines = new List<(string, Color)>();
            foreach (var s in Series) {
                if (!s.Srv.On || !bufs.TryGetValue(s, out var b) || b.N == 0) continue;
                int j = -1; double best = double.MaxValue;
                for (int i = 0; i < b.N; i++) { double d = Math.Abs(Xof(b, i) - mx); if (d < best) { best = d; j = i; } }
                if (j < 0 || best > pw / n0 * 1.5 + 6) continue;
                lines.Add(((b.V[j] < 0 ? "×" : $"{b.V[j]:0} ms") + "  " + s.Srv.Name, s.Col));
            }
            if (lines.Count > 0) {
                double bw = 0, bh = 6;
                var fts = lines.Select(l => Txt(l.Item1, 11, text)).ToList();
                foreach (var f in fts) { bw = Math.Max(bw, f.Width); bh += f.Height + 1; }
                double bx = Math.Min(Math.Max(PL, mx + 10), W - bw - 22);
                dc.DrawRoundedRectangle(card, new Pen(acc2, 1), new Rect(bx, PT + 4, bw + 18, bh), 6, 6);
                double y = PT + 7;
                for (int k = 0; k < fts.Count; k++) {
                    dc.DrawEllipse(new SolidColorBrush(lines[k].Item2), null, new Point(bx + 8, y + fts[k].Height / 2), 3.5, 3.5);
                    dc.DrawText(fts[k], new Point(bx + 15, y)); y += fts[k].Height + 1;
                }
            }
        }
    }
}

partial class Win {
    readonly PingMon pm = new();
    PingChart chart; Button pingBtn; long pingVer = -1; double chartAcc;
    readonly double[] td = new double[PingSeries.Cap];
    readonly List<(PingSeries s, TextBlock stat)> pingRows = new();
    readonly float[] tv = new float[PingSeries.Cap]; readonly bool[] tl = new bool[PingSeries.Cap];
    static readonly Color[] Pal = { Color.FromRgb(255, 95, 177), Color.FromRgb(77, 195, 255), Color.FromRgb(255, 200, 77), Color.FromRgb(110, 231, 160), Color.FromRgb(179, 136, 255), Color.FromRgb(255, 138, 91), Color.FromRgb(94, 234, 212) };
    static readonly int[] PEvery = { 500, 1000, 2000 }, PWin = { 60, 120, 300 };

    void SyncPing() {
        pm.Series.RemoveAll(x => !S.Pings.Contains(x.Srv));
        foreach (var ps in S.Pings)
            if (!pm.Series.Any(x => x.Srv == ps)) pm.Series.Add(new PingSeries { Srv = ps, Col = Pal[pm.Series.Count % Pal.Length] });
        pm.IntervalMs = S.PingEvery; pm.LagOn = () => E.On;
    }

    void CardPing() {
        SyncPing();
        var c = Card("c.ping");
        pingBtn = Btn("", () => { pm.Toggle(); UpdPingBtn(); StartChartAnim(); }); pingBtn.Margin = new Thickness(0, 0, 0, 6);
        c.Children.Add(pingBtn); Tip(pingBtn, "ping.tip"); UpdPingBtn();

        Row(c, "ping.smooth", "SmoothCharts", v => { S.PingSmooth = v; chart.Smooth = v; StartChartAnim(); chart.InvalidateVisual(); Dirty(); });
        var opts = new WrapPanel { Background = Brushes.Transparent };
        var ic = Chips(new[] { L.T("ping.i0"), L.T("ping.i1"), L.T("ping.i2") }, Math.Max(0, Array.IndexOf(PEvery, S.PingEvery)), k => { S.PingEvery = PEvery[k]; pm.IntervalMs = S.PingEvery; chart.IntervalMs = S.PingEvery; Dirty(); });
        var wc = Chips(new[] { L.T("ping.w0"), L.T("ping.w1"), L.T("ping.w2") }, Math.Max(0, Array.IndexOf(PWin, S.PingWin)), k => { S.PingWin = PWin[k]; chart.WindowSec = S.PingWin; chart.InvalidateVisual(); Dirty(); });
        opts.Children.Add(Tx(L.T("ping.every") + ": ", 12, false, "Sub")); opts.Children.Add(ic);
        c.Children.Add(opts);
        var wrow = new WrapPanel { Background = Brushes.Transparent };
        wrow.Children.Add(Tx(L.T("ping.win") + ": ", 12, false, "Sub")); wrow.Children.Add(wc);
        c.Children.Add(wrow);

        chart = new PingChart { Series = pm.Series, WindowSec = S.PingWin, IntervalMs = S.PingEvery, Smooth = S.SmoothCharts, Res = k => (Brush)Resources[k], Margin = new Thickness(0, 4, 0, 8) };
        c.Children.Add(chart); Tip(chart, "ping.chart.tip");

        pingRows.Clear();
        foreach (var s in pm.Series.ToList()) {
            var ss = s; var ps = s.Srv;
            var g = new Grid { Margin = new Thickness(0, 4, 0, 4), Background = Brushes.Transparent };
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            g.ColumnDefinitions.Add(new ColumnDefinition());
            var sw = new Sw(ps.On);
            sw.Changed += v => { ps.On = v; if (v) pm.Run(ss); Dirty(); chart.InvalidateVisual(); };
            var dot = new Ellipse { Width = 10, Height = 10, Fill = new SolidColorBrush(s.Col), Margin = new Thickness(10, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center };
            var info = new StackPanel();
            string nm = ps.Host == "gateway" ? L.T("ping.gw") : ps.Name;
            info.Children.Add(Tx(nm + (ps.Host == "gateway" ? "" : "  " + ps.Host), 13, true));
            var stat = Tx("—", 11, false, "Sub"); info.Children.Add(stat);
            Grid.SetColumn(dot, 1); Grid.SetColumn(info, 2);
            g.Children.Add(sw); g.Children.Add(dot); g.Children.Add(info);
            if (ps.Custom) g.MouseRightButtonUp += (_, _) => { S.Pings.Remove(ps); pm.Series.Remove(ss); BuildTab(); Dirty(); };
            c.Children.Add(g); Tip(g, ps.Custom ? "ping.del.tip" : "ping.srv.tip");
            pingRows.Add((s, stat));
        }

        c.Children.Add(Cap("ping.add", null, 8));
        var an = new TextBox(); var ah = new TextBox();
        var ar = new Grid { Background = Brushes.Transparent };
        ar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        ar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(6) });
        ar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.4, GridUnitType.Star) });
        ar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var ab = Btn(L.T("ping.addbtn"), () => {
            string host = ah.Text.Trim(); if (host.Length == 0) return;
            S.Pings.Add(new PingServer { Name = an.Text.Trim().Length > 0 ? an.Text.Trim() : host, Host = host, Custom = true, On = true });
            Dirty(); BuildTab();
        });
        ab.Margin = new Thickness(6, 0, 0, 0); ab.Padding = new Thickness(12, 4, 12, 4);
        Grid.SetColumn(ah, 2); Grid.SetColumn(ab, 3);
        ar.Children.Add(an); ar.Children.Add(ah); ar.Children.Add(ab);
        c.Children.Add(ar);
        c.Children.Add(Tx(L.T("ping.addhint"), 11, false, "Sub"));
        pingVer = -1; UpdPingUi(); StartChartAnim();
    }

    // Плавный график перерисовывается ~40 раз в секунду, пока открыта вкладка и идёт пинг.
    void StartChartAnim() { if (S.SmoothCharts && pm.Running) Ticker.Add(ChartStep); }

    bool ChartStep(double dt) {
        if (chart == null || S.Tab != 2 || !S.SmoothCharts || !pm.Running) return false;
        chartAcc += dt; if (chartAcc < 1 / 40.0) return true;
        chartAcc = 0; chart.InvalidateVisual();
        return true;
    }

    void UpdPingBtn() { if (pingBtn != null) pingBtn.Content = L.T(pm.Running ? "ping.stop" : "ping.go"); }

    void UpdPingUi() {
        if (chart == null || pingRows.Count == 0) return;
        long v = Interlocked.Read(ref pm.Ver);
        if (v == pingVer) return;
        pingVer = v;
        int n = Math.Max(2, S.PingWin * 1000 / Math.Max(100, S.PingEvery));
        foreach (var (s, stat) in pingRows) {
            int got = s.Last(n, tv, tl, td);
            double sum = 0, mn = double.MaxValue, mxv = 0, jit = 0; int ok = 0, lost = 0, jn = 0; double prev = -1, last = -1;
            for (int i = 0; i < got; i++) {
                if (tv[i] < 0) { lost++; prev = -1; continue; }
                ok++; sum += tv[i]; mn = Math.Min(mn, tv[i]); mxv = Math.Max(mxv, tv[i]); last = tv[i];
                if (prev >= 0) { jit += Math.Abs(tv[i] - prev); jn++; }
                prev = tv[i];
            }
            stat.Text = got == 0 ? "—" : ok == 0 ? L.T("ping.fail")
                : string.Format(L.T("ping.row"), last, sum / ok, mn, mxv, jn > 0 ? jit / jn : 0, lost * 100.0 / got);
        }
        chart.InvalidateVisual();
    }
}
