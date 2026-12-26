using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Shapes;

// Один общий «тикер» кадров для всех анимаций: пружины ползунков, частицы, падающий фон.
static class Ticker {
    static readonly List<Func<double, bool>> Items = new();
    static bool on, ticking; static long last;

    public static void Add(Func<double, bool> f) {
        if (!Items.Contains(f)) Items.Add(f);
        if (!on) { on = true; last = Stopwatch.GetTimestamp(); CompositionTarget.Rendering += Tick; }
    }

    static void Tick(object s, EventArgs e) {
        AdvanceFrame();
    }

    // A window resize can synchronously pump another Rendering event. Callbacks
    // may also register animations; additions start on the following frame.
    internal static void AdvanceFrame() {
        if (ticking) return;
        ticking = true;
        long n = Stopwatch.GetTimestamp();
        double dt = Math.Min(0.05, (n - last) / (double)Stopwatch.Frequency); last = n;
        try {
            var frame = Items.ToArray();
            foreach (var callback in frame) {
                bool keep = false;
                try { keep = callback(dt); }
                catch (Exception error) { Log.W("animation stopped: " + error); }
                if (!keep) Items.Remove(callback);
            }
        } finally {
            ticking = false;
            if (Items.Count == 0) { CompositionTarget.Rendering -= Tick; on = false; }
        }
    }
}

// Режим «бесполезных анимаций».
static class Fx {
    public static bool Fun;
    public static bool Click = true, Hover = true, Spring = true, Tabs = true, DoShake, DoConfetti, DoTrail, DoWobble, DoGlow, IsAbsurd;
    public static Color GlowColor = Colors.HotPink;
    public static Particles Layer;

    // Что именно включено в режиме анимаций. «Абсурд» включает всё сразу.
    public static void Apply(Settings s) {
        Fun = s.Fun; bool a = s.Fun && s.Absurd;
        Click = s.FunClick || a; Hover = s.FunHover || a; Spring = s.FunSlider || a; Tabs = s.FunTabs || a;
        DoShake = s.FunShake || a; DoConfetti = s.FunConfetti || a; DoTrail = s.FunTrail || a; DoWobble = s.FunWobble || a; DoGlow = s.FunGlow || a; IsAbsurd = a;
    }

    public static void Shake(FrameworkElement e) {
        if (!Fun || !DoShake) return;
        if (e.RenderTransform is not TranslateTransform tt) { tt = new TranslateTransform(); e.RenderTransform = tt; }
        var kf = new DoubleAnimationUsingKeyFrames { Duration = TimeSpan.FromMilliseconds(380) };
        double[] v = { 0, -9, 8, -6, 5, -3, 2, 0 };
        for (int i = 0; i < v.Length; i++) kf.KeyFrames.Add(new LinearDoubleKeyFrame(v[i], KeyTime.FromPercent(i / (double)(v.Length - 1))));
        tt.BeginAnimation(TranslateTransform.XProperty, kf);
    }

    public static void Wobble(FrameworkElement e, bool on) {
        if (e.RenderTransform is not RotateTransform rt) { rt = new RotateTransform(); e.RenderTransform = rt; e.RenderTransformOrigin = new Point(.5, .5); }
        if (on) rt.BeginAnimation(RotateTransform.AngleProperty, new DoubleAnimation(-3, 3, TimeSpan.FromMilliseconds(900)) { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever, EasingFunction = new SineEase() });
        else { rt.BeginAnimation(RotateTransform.AngleProperty, null); rt.Angle = 0; }
    }

    // Пульсирующее свечение (фан). Только Opacity — blur фиксированный, GPU не жрёт.
    // Важно: всегда гасим предыдущие анимации, чтобы после Absurd/переключений не оставался «залипший» Effect.
    public static void Glow(FrameworkElement e, bool on) {
        if (e.Effect is DropShadowEffect old) {
            old.BeginAnimation(DropShadowEffect.OpacityProperty, null);
            old.BeginAnimation(DropShadowEffect.BlurRadiusProperty, null);
        }
        if (!on) {
            e.Effect = null;
            return;
        }
        // Если уже есть подходящий pulse-glow — только обновляем цвет и перезапускаем анимацию.
        DropShadowEffect d;
        if (e.Effect is DropShadowEffect existing && Math.Abs(existing.BlurRadius - 18) < 0.5) {
            d = existing;
            d.Color = GlowColor;
        } else {
            d = new DropShadowEffect { Color = GlowColor, ShadowDepth = 0, BlurRadius = 18, Opacity = 0.85 };
            e.Effect = d;
        }
        d.BeginAnimation(DropShadowEffect.OpacityProperty,
            new DoubleAnimation(0.40, 0.95, TimeSpan.FromMilliseconds(700)) {
                AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever, EasingFunction = new SineEase()
            });
    }

    // Статичный неон под кнопкой (Neon Mode). Без анимаций, маленький blur — не лагает.
    public static void SoftGlow(FrameworkElement e, bool on) {
        if (e.Effect is DropShadowEffect d0) {
            d0.BeginAnimation(DropShadowEffect.OpacityProperty, null);
            d0.BeginAnimation(DropShadowEffect.BlurRadiusProperty, null);
        }
        if (!on) {
            e.Effect = null;
            return;
        }
        // Если уже стоит статичный soft — только обновляем цвет, без пересоздания Effect.
        if (e.Effect is DropShadowEffect existing && Math.Abs(existing.BlurRadius - 14) < 0.5) {
            existing.Color = GlowColor;
            existing.Opacity = 0.72;
            existing.BlurRadius = 14;
            existing.ShadowDepth = 0;
            return;
        }
        e.Effect = new DropShadowEffect { Color = GlowColor, ShadowDepth = 0, BlurRadius = 14, Opacity = 0.72 };
    }

    public static void Splash(FrameworkElement e, int n) { if (Fun) Layer?.Burst(e, n); }

    static ScaleTransform Sc(FrameworkElement e) {
        if (e.RenderTransform is not ScaleTransform st) {
            st = new ScaleTransform(1, 1); e.RenderTransform = st; e.RenderTransformOrigin = new Point(.5, .5);
        }
        return st;
    }

    public static void Scale(FrameworkElement e, double to, bool elastic) {
        var st = Sc(e);
        IEasingFunction ez = elastic ? new ElasticEase { Oscillations = 2, Springiness = 5, EasingMode = EasingMode.EaseOut }
                                     : new CubicEase { EasingMode = EasingMode.EaseOut };
        var a = new DoubleAnimation(to, TimeSpan.FromMilliseconds(elastic ? 450 : 150)) { EasingFunction = ez };
        st.BeginAnimation(ScaleTransform.ScaleXProperty, a);
        st.BeginAnimation(ScaleTransform.ScaleYProperty, a);
    }

    public static void Pop(FrameworkElement e) {
        if (!Fun || !Click) return;
        var st = Sc(e);
        st.BeginAnimation(ScaleTransform.ScaleXProperty, null); st.BeginAnimation(ScaleTransform.ScaleYProperty, null);
        st.ScaleX = 0.8; st.ScaleY = 0.8;
        Scale(e, 1, true);
        Splash(e, 7);
    }

    public static void Pulse(FrameworkElement e, bool on) {
        var st = Sc(e);
        if (on && Fun) {
            var a = new DoubleAnimation(1, 1.04, TimeSpan.FromMilliseconds(420)) { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever, EasingFunction = new SineEase() };
            st.BeginAnimation(ScaleTransform.ScaleXProperty, a); st.BeginAnimation(ScaleTransform.ScaleYProperty, a);
        } else {
            st.BeginAnimation(ScaleTransform.ScaleXProperty, null); st.BeginAnimation(ScaleTransform.ScaleYProperty, null);
            st.ScaleX = 1; st.ScaleY = 1;
        }
    }

    public static void Spin(FrameworkElement e) {
        if (!Fun) return;
        if (e.RenderTransform is not RotateTransform rt) {
            rt = new RotateTransform(); e.RenderTransform = rt; e.RenderTransformOrigin = new Point(.5, .5);
        }
        rt.BeginAnimation(RotateTransform.AngleProperty, new DoubleAnimation(0, 360, TimeSpan.FromMilliseconds(700)) { EasingFunction = new BackEase { EasingMode = EasingMode.EaseOut } });
        Splash(e, 12);
    }
}

// Слой частиц поверх всего окна: брызги и круги при кликах.
// Style: 0 normal, 1 float/hearts, 2 matrix, 3 embers, 4 ice, 5 ocean, 6 toxic, 7 vapor
class Particles : Canvas {
    class P { public TextBlock T; public double X, Y, Vx, Vy, Life, Max, Rot, Vr, G = 520; }
    readonly List<P> ps = new();
    readonly Random R = new();
    public Brush Col = Brushes.HotPink;
    public string Glyphs = "♡✦★";
    public new int Style; // тема задаёт характер частиц

    public Particles() { IsHitTestVisible = false; }

    public void Burst(FrameworkElement src, int n) {
        if(SmoothWheel.Busy)return;n=Math.Min(n,Math.Max(0,96-ps.Count));
        Point c;
        try { c = src.TranslatePoint(new Point(src.ActualWidth / 2, src.ActualHeight / 2), this); } catch { return; }
        for (int i = 0; i < n; i++) {
            double a = R.NextDouble() * Math.PI * 2, sp, life, g = 520, lift = 140, vr = (R.NextDouble() - .5) * 600;
            switch (Style) {
                case 1: // hearts / sakura — всплывают, мало гравитации
                    sp = 40 + R.NextDouble() * 120; life = 1.1 + R.NextDouble() * 0.9; g = 40; lift = 80 + R.NextDouble() * 100; vr = (R.NextDouble() - .5) * 200;
                    a = -Math.PI / 2 + (R.NextDouble() - .5) * 1.4; break;
                case 2: // matrix — быстро вниз, длинная жизнь
                    sp = 120 + R.NextDouble() * 280; life = 0.9 + R.NextDouble() * 0.8; g = 780; lift = -40; vr = (R.NextDouble() - .5) * 200;
                    a = Math.PI / 2 + (R.NextDouble() - .5) * 0.9; break;
                case 3: // ember — вверх искры
                    sp = 70 + R.NextDouble() * 200; life = 0.8 + R.NextDouble() * 0.7; g = -120; lift = 180; vr = (R.NextDouble() - .5) * 400;
                    a = -Math.PI / 2 + (R.NextDouble() - .5) * 1.1; break;
                case 4: // ice — медленный дрейф
                    sp = 30 + R.NextDouble() * 90; life = 1.4 + R.NextDouble(); g = 60; lift = 30; vr = (R.NextDouble() - .5) * 120; break;
                case 5: // ocean — горизонтальные «волны»
                    sp = 100 + R.NextDouble() * 180; life = 1.0 + R.NextDouble() * 0.7; g = 180; lift = 40; vr = (R.NextDouble() - .5) * 300;
                    a = (R.NextDouble() < .5 ? 0 : Math.PI) + (R.NextDouble() - .5) * 0.6; break;
                case 6: // toxic — резкие короткие вспышки
                    sp = 160 + R.NextDouble() * 320; life = 0.45 + R.NextDouble() * 0.4; g = 400; lift = 100; vr = (R.NextDouble() - .5) * 900; break;
                case 7: // vapor — медленно, с большой ротацией
                    sp = 50 + R.NextDouble() * 140; life = 1.2 + R.NextDouble() * 0.9; g = 90; lift = 70; vr = (R.NextDouble() - .5) * 1100; break;
                default:
                    sp = 90 + R.NextDouble() * 260; life = 0.7 + R.NextDouble() * 0.6; break;
            }
            var t = new TextBlock {
                Text = Glyphs[R.Next(Glyphs.Length)].ToString(), FontSize = 9 + R.NextDouble() * 15, Foreground = Col,
                IsHitTestVisible = false, RenderTransformOrigin = new Point(.5, .5), RenderTransform = new RotateTransform()
            };
            AddVisual(t);
            ps.Add(new P { T = t, X = c.X, Y = c.Y, Vx = Math.Cos(a) * sp, Vy = Math.Sin(a) * sp - lift, Life = life, Max = life, Vr = vr, G = g });
        }
        Ripple(c);
        Ticker.Add(Step);
    }

    void AddVisual(TextBlock t){
        var transform=new TransformGroup();transform.Children.Add(new RotateTransform());transform.Children.Add(new TranslateTransform());t.RenderTransform=transform;Children.Add(t);
    }
    void Ripple(Point c) {
        var sc = new ScaleTransform(1, 1);
        var e = new Ellipse { Width = 10, Height = 10, Stroke = Col, StrokeThickness = 2, IsHitTestVisible = false, RenderTransformOrigin = new Point(.5, .5), RenderTransform = sc };
        SetLeft(e, c.X - 5); SetTop(e, c.Y - 5);
        Children.Add(e);
        var grow = new DoubleAnimation(1, 9, TimeSpan.FromMilliseconds(500)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } };
        var fade = new DoubleAnimation(0.9, 0, TimeSpan.FromMilliseconds(500));
        fade.Completed += (_, _) => Children.Remove(e);
        sc.BeginAnimation(ScaleTransform.ScaleXProperty, grow); sc.BeginAnimation(ScaleTransform.ScaleYProperty, grow);
        e.BeginAnimation(OpacityProperty, fade);
    }

    public void Confetti(double width) {
        if(SmoothWheel.Busy)return;
        for (int i = 0; i < Math.Min(40,96-ps.Count); i++) {
            var t = new TextBlock {
                Text = "■▲●◆★"[R.Next(5)].ToString(), FontSize = 8 + R.NextDouble() * 10,
                Foreground = new SolidColorBrush(Color.FromRgb((byte)R.Next(80, 256), (byte)R.Next(80, 256), (byte)R.Next(80, 256))),
                IsHitTestVisible = false, RenderTransformOrigin = new Point(.5, .5), RenderTransform = new RotateTransform()
            };
            AddVisual(t);
            double life = 1.6 + R.NextDouble();
            ps.Add(new P { T = t, X = R.NextDouble() * Math.Max(100, width), Y = -10, Vx = (R.NextDouble() - .5) * 120, Vy = 60 + R.NextDouble() * 160, Life = life, Max = life, Vr = (R.NextDouble() - .5) * 700, G = 240 });
        }
        Ticker.Add(Step);
    }

    double lastTrail;
    public void Trail(Point p) {
        if(SmoothWheel.Busy||ps.Count>=96)return;
        double now = Stopwatch.GetTimestamp() * 1000.0 / Stopwatch.Frequency;
        if (now - lastTrail < 50) return;
        lastTrail = now;
        var t = new TextBlock { Text = Glyphs[R.Next(Glyphs.Length)].ToString(), FontSize = 8 + R.NextDouble() * 8, Foreground = Col, IsHitTestVisible = false, RenderTransformOrigin = new Point(.5, .5), RenderTransform = new RotateTransform() };
        AddVisual(t);
        double life = 0.5 + R.NextDouble() * 0.4, g = 80, vx = (R.NextDouble() - .5) * 60, vy = -20 + R.NextDouble() * 40, vr = (R.NextDouble() - .5) * 300;
        switch (Style) {
            case 1: life = 0.8 + R.NextDouble() * 0.6; g = 25; vy = -40 - R.NextDouble() * 50; vr *= 0.4; break;
            case 2: life = 0.35 + R.NextDouble() * 0.3; g = 200; vy = 30 + R.NextDouble() * 80; break;
            case 3: life = 0.6 + R.NextDouble() * 0.5; g = -80; vy = -50 - R.NextDouble() * 70; break;
            case 4: life = 0.9 + R.NextDouble() * 0.6; g = 20; vx *= 0.5; vy *= 0.4; break;
            case 5: g = 40; vx = (R.NextDouble() < .5 ? -1 : 1) * (40 + R.NextDouble() * 80); vy = (R.NextDouble() - .5) * 30; break;
            case 6: life = 0.3 + R.NextDouble() * 0.25; g = 150; vx *= 1.8; vy *= 1.5; vr *= 2; break;
            case 7: life = 0.7 + R.NextDouble() * 0.5; g = 30; vr *= 2.5; break;
        }
        ps.Add(new P { T = t, X = p.X, Y = p.Y, Vx = vx, Vy = vy, Life = life, Max = life, Vr = vr, G = g });
        Ticker.Add(Step);
    }

    bool Step(double dt) {
        for (int i = ps.Count - 1; i >= 0; i--) {
            var p = ps[i]; p.Life -= dt;
            if (p.Life <= 0) { Children.Remove(p.T); ps.RemoveAt(i); continue; }
            p.Vy += p.G * dt; p.X += p.Vx * dt; p.Y += p.Vy * dt; p.Rot += p.Vr * dt;
            var transforms=(TransformGroup)p.T.RenderTransform;var translate=(TranslateTransform)transforms.Children[1];translate.X=p.X;translate.Y=p.Y;
            p.T.Opacity = Math.Min(1, p.Life / p.Max * 1.5);
            ((RotateTransform)((TransformGroup)p.T.RenderTransform).Children[0]).Angle = p.Rot;
        }
        return ps.Count > 0;
    }
}

enum RainPattern { Glyphs, Streaks }

// Background animation. Retained patterns only move their drawing visuals each tick.
class Rain : FrameworkElement {
    readonly Random R = new();
    double[] hy = new double[0], sp = new double[0];
    int cols, rows, trail = 1, tick; double cw = 30, ch = 34, speed = 1, acc;
    string glyphs = "♡"; bool run, sparse;
    RainPattern pattern;
    bool UsesColumns => pattern != RainPattern.Glyphs;
    double columnSpacing;
    FormattedText[][] cache = new FormattedText[0][];
    readonly VisualCollection columns;
    Color col = Colors.Pink;

    public Rain() { columns = new VisualCollection(this); IsHitTestVisible = false; SizeChanged += (_, _) => Lay(); }

    public void Configure(string g, int trailLen, double cell, double spd, Color c, RainPattern pattern = RainPattern.Glyphs) {
        ClearColumns();
        this.pattern = pattern;
        glyphs = g; trail = Math.Min(trailLen, 7); cw = trailLen > 7 ? Math.Max(cell, 26) : cell;
        ch = cw * 1.15; speed = trailLen > 7 ? spd * .65 : spd; col = c; sparse = trailLen == 1;
        cache = Array.Empty<FormattedText[]>();
        if (trail == 0) { Stop(); return; }
        if (run && pattern == RainPattern.Glyphs) Build();
        Lay();
    }

    void Build() {
        double ppd = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        var tf = new Typeface(new FontFamily("Consolas, Segoe UI Symbol, Segoe UI"), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);
        cache = new FormattedText[glyphs.Length][];
        for (int g = 0; g < glyphs.Length; g++) {
            cache[g] = new FormattedText[trail];
            for (int t = 0; t < trail; t++) {
                double a = sparse ? 0.45 : (t == 0 ? 0.95 : 0.6 * (1 - t / (double)trail));
                Color c = (t == 0 && !sparse)
                    ? Color.FromRgb((byte)(col.R + (255 - col.R) * .6), (byte)(col.G + (255 - col.G) * .6), (byte)(col.B + (255 - col.B) * .6))
                    : col;
                var br = new SolidColorBrush(Color.FromArgb((byte)(a * 255), c.R, c.G, c.B)); br.Freeze();
                cache[g][t] = new FormattedText(glyphs[g].ToString(), CultureInfo.InvariantCulture, FlowDirection.LeftToRight, tf, cw * 0.9, br, ppd);
            }
        }
    }

    void Lay() {
        columnSpacing = cw;
        cols = Math.Max(1, (int)(ActualWidth / cw) + 1); rows = Math.Max(1, (int)(ActualHeight / ch) + 1);
        hy = new double[cols]; sp = new double[cols];
        for (int c = 0; c < cols; c++) Respawn(c, true);
        if (run && UsesColumns) BuildColumns();
    }

    protected override int VisualChildrenCount => columns.Count;
    protected override Visual GetVisualChild(int index) => columns[index];

    void ClearColumns() => columns.Clear();

    void BuildColumns()
    {
        if (columns.Count != cols)
        {
            ClearColumns();
            var streakPens = pattern == RainPattern.Streaks
                ? new byte[] { 24, 44, 65 }.Select(alpha =>
                {
                    var pen = new Pen(new SolidColorBrush(Color.FromArgb(alpha, col.R, col.G, col.B)), .85);
                    pen.Freeze();
                    return pen;
                }).ToArray() : Array.Empty<Pen>();
            for (int c = 0; c < cols; c++)
            {
                var visual = new DrawingVisual();
                using (var dc = visual.RenderOpen())
                {
                    for (int t = 0; t < trail; t++)
                    {
                        double x = R.NextDouble() * cw, y = (-t + R.NextDouble() * .75) * ch;
                        double length = 14 + R.NextDouble() * 30;
                        dc.DrawLine(streakPens[R.Next(streakPens.Length)], new Point(x, y), new Point(x - length * .13, y + length));
                    }
                }
                columns.Add(visual);
            }
        }
        PositionColumns();
    }


    void PositionColumns()
    {
        for (int c = 0; c < columns.Count; c++)
            ((DrawingVisual)columns[c]).Offset = new Vector(c * columnSpacing, hy[c] * ch);
    }

    void Respawn(int c, bool first) {
        sp[c] = speed * (0.6 + R.NextDouble() * 0.9);
        double span = sparse ? rows * 2.5 : rows * 1.2;
        hy[c] = first ? R.NextDouble() * rows - (sparse ? R.NextDouble() * rows : 0) : -R.NextDouble() * span;
    }

    bool Step(double dt) {
        if (!run) return false;
        acc += dt; if (acc < (trail > 4 ? 1 / 20.0 : 1 / 30.0)) return true;
        double d = acc; acc = 0; tick++;
        for (int c = 0; c < cols; c++) { hy[c] += sp[c] * d; if (hy[c] - trail > rows) Respawn(c, false); }
        if (UsesColumns) PositionColumns(); else InvalidateVisual();
        return true;
    }

    public void Start() {
        if (run || trail == 0) return;
        if (cache.Length == 0 && pattern == RainPattern.Glyphs) Build();
        run = true; Opacity = 1;
        if (UsesColumns) BuildColumns();
        Ticker.Add(Step);
    }
    public void Stop() { if (!run) return; run = false; Opacity = 0; InvalidateVisual(); }

    protected override void OnRender(DrawingContext dc) {
        if (!run || cache.Length == 0 || UsesColumns) return;
        int n = glyphs.Length;
        for (int c = 0; c < cols && c < hy.Length; c++) {
            for (int t = 0; t < trail; t++) {
                double yy = hy[c] - t; int r = (int)Math.Floor(yy);
                if (yy < -1 || r >= rows) continue;
                int gi = sparse ? (c * 7 + 3) % n : (c * 31 + r * 17 + tick / 5) % n;
                if (gi < 0) gi += n;
                dc.DrawText(cache[gi][t], new Point(c * cw, yy * ch));
            }
        }
    }
}

// Мини-график: time-based как PingChart — линия едет по реальному времени.
// Шкала Y — ступенчатая (Nice), растёт сразу, сжимается только когда пик давно ушёл.
class Spark : FrameworkElement {
    public bool ShowAxis;
    struct Sample { public double T, V; }
    readonly List<Sample> buf = new();
    public bool Smooth = true;
    public double WindowSec = 12;
    double yScale = 40;                     // текущая зафиксированная шкала
    double yHoldUntil;                      // до какого времени не сжимаем шкалу
    bool animOn;
    static readonly double[] Steps = { 10, 20, 40, 60, 100, 150, 200, 300, 500, 800, 1200, 2000, 3000, 5000 };
    public Func<double> Clock = () => Stopwatch.GetTimestamp() * 1000.0 / Stopwatch.Frequency;
    static double Nice(double v) {
        foreach (var s in Steps) if (v <= s) return s;
        return Math.Ceiling(v / 1000) * 1000;
    }

    public Spark() {
        Height = 48; ClipToBounds = true; Margin = new Thickness(0, 6, 0, 0);
        SizeChanged += (_, _) => InvalidateVisual();
    }

    public void Push(double x) {
        double t = Clock();
        x = Math.Max(0, x);
        // не спамим одинаковыми нулями — из‑за них линия «бьётся» о правый край
        if (buf.Count > 0) {
            var last = buf[buf.Count - 1];
            if (x < 0.5 && last.V < 0.5 && t - last.T < 400) return;
            if (Math.Abs(x - last.V) < 0.3 && t - last.T < 80) return;
        }
        buf.Add(new Sample { T = t, V = x });
        double cut = t - WindowSec * 1000 - 500;
        while (buf.Count > 2 && buf[1].T < t - WindowSec * 1000) buf.RemoveAt(0);
        if (Smooth&&buf.Any(s=>s.V>0.01)) EnsureAnim();
        else InvalidateVisual();
    }

    public void Clear() { buf.Clear(); yScale = 40; InvalidateVisual(); }

    void EnsureAnim() {
        if (animOn) return;
        animOn = true;
        Ticker.Add(Step);
    }

    bool Step(double dt) {
        if (!Smooth || !IsVisible) { animOn = false; return false; }
        double now = Clock();
        if (buf.Count == 0 || now - buf[buf.Count - 1].T > WindowSec * 1000 + 800) {
            if (buf.Count > 0) InvalidateVisual();
            animOn = false; return false;
        }
        InvalidateVisual();
        return true;
    }

    protected override void OnRender(DrawingContext dc) {
        double W = ActualWidth, H = ActualHeight;
        if (W < 20 || H < 10) return;

        Brush track = TryFindResource("Track") as Brush ?? Brushes.Gray;
        Brush acc = TryFindResource("Accent2") as Brush ?? Brushes.DeepPink;
        PlotSurface.Draw(this, dc, track, 10);

        if (buf.Count < 1) return;

        double now = Clock(), span = WindowSec * 1000.0;
        double top = 1;
        for (int i = 0; i < buf.Count; i++)
            if (now - buf[i].T <= span) top = Math.Max(top, buf[i].V);

        // Шкала: вверх сразу по Nice-ступеням, вниз — только если пик ниже 55% шкалы и прошло >2с
        double need = Nice(Math.Max(20, top * 1.15));
        if (need > yScale) {
            yScale = need;
            yHoldUntil = now + 2000;
        } else if (now > yHoldUntil && top < yScale * 0.55) {
            double down = Nice(Math.Max(20, top * 1.25));
            if (down < yScale) { yScale = down; yHoldUntil = now + 1500; }
        }
        double ymax = yScale;
        if(ShowAxis){var sub=TryFindResource("Sub") as Brush??Brushes.Gray;var tf=new Typeface("Segoe UI");double dpi=VisualTreeHelper.GetDpi(this).PixelsPerDip;dc.DrawText(new FormattedText(ymax.ToString("0")+" ms",CultureInfo.InvariantCulture,FlowDirection.LeftToRight,tf,10,sub,dpi),new Point(8,5));for(int i=1;i<3;i++)dc.DrawLine(new Pen(sub,.2),new Point(0,H*i/3),new Point(W,H*i/3));}

        var pen = new Pen(acc, 2.0) { LineJoin = PenLineJoin.Round, StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
        pen.Freeze();
        Color ac = Colors.DeepPink;
        if (acc is SolidColorBrush scb) ac = scb.Color;
        var fillBrush = new SolidColorBrush(Color.FromArgb(40, ac.R, ac.G, ac.B)); fillBrush.Freeze();

        var geo = new StreamGeometry();
        var fill = new StreamGeometry();
        using (var g = geo.Open())
        using (var f = fill.Open()) {
            bool open = false;
            Point first = default, last = default;
            for (int i = 0; i < buf.Count; i++) {
                double age = now - buf[i].T;
                if (age > span && (i + 1 >= buf.Count || now - buf[i + 1].T > span)) continue;
                double x = Smooth ? W * (1.0 - age / span) : W * i / Math.Max(1, buf.Count - 1);
                double y = H - 4 - Math.Min(1, buf[i].V / ymax) * (H - 8);
                var pt = new Point(x, y);
                if (!open) { g.BeginFigure(pt, false, false); f.BeginFigure(new Point(pt.X, H), true, true); f.LineTo(pt, true, true); first = pt; open = true; }
                else { g.LineTo(pt, true, true); f.LineTo(pt, true, true); }
                last = pt;
            }
            if (open) {
                if (Smooth) {
                    var end = new Point(W, last.Y);
                    g.LineTo(end, true, true);
                    f.LineTo(end, true, true);
                    f.LineTo(new Point(W, H), true, true);
                    f.LineTo(new Point(first.X, H), true, true);
                } else {
                    f.LineTo(new Point(last.X, H), true, true);
                    f.LineTo(new Point(first.X, H), true, true);
                }
            }
        }
        geo.Freeze(); fill.Freeze();
        dc.PushClip(new RectangleGeometry(new Rect(0,0,W,H),10,10));
        dc.DrawGeometry(fillBrush, null, fill);
        dc.DrawGeometry(null, pen, geo);
        dc.Pop();
    }
}

// Неоновый эквалайзер пакетов в шапке.
class EqBars : FrameworkElement {
    readonly double[] bars = new double[16];
    readonly double[] target = new double[16];
    readonly Random rnd = new();
    bool anim;

    public EqBars() {
        Height = 28; MinWidth = 120; Margin = new Thickness(0, 4, 0, 2); ClipToBounds = true;
    }

    public void Push(double activity) {
        if(activity<=0){Array.Clear(target);if(!anim&&bars.Any(b=>b>0.01)){anim=true;Ticker.Add(Step);}return;}
        double a = Math.Min(1.5, activity / 40.0);
        for (int i = 0; i < bars.Length; i++)
            target[i] = Math.Max(0.08, Math.Min(1, a * (0.4 + rnd.NextDouble()) + (rnd.NextDouble() * 0.15)));
        if (!anim) { anim = true; Ticker.Add(Step); }
    }

    bool Step(double dt) {
        bool live = false;
        for (int i = 0; i < bars.Length; i++) {
            bars[i] += (target[i] - bars[i]) * Math.Min(1, dt * 10);
            target[i] *= 0.92;
            if (bars[i] > 0.05 || target[i] > 0.05) live = true;
        }
        InvalidateVisual();
        if (!live) { anim = false; return false; }
        return true;
    }

    protected override void OnRender(DrawingContext dc) {
        double W = ActualWidth, H = ActualHeight;
        if (W < 20) return;
        Brush acc = TryFindResource("Accent") as Brush ?? Brushes.DeepPink;
        Brush acc2 = TryFindResource("Accent2") as Brush ?? Brushes.Cyan;
        double gap = 2, bw = (W - gap * (bars.Length - 1)) / bars.Length;
        for (int i = 0; i < bars.Length; i++) {
            double h = Math.Max(2, bars[i] * (H - 2));
            var r = new Rect(i * (bw + gap), H - h, Math.Max(1, bw), h);
            dc.DrawRoundedRectangle(i % 2 == 0 ? acc : acc2, null, r, 2, 2);
        }
    }
}

// Kill feed: последние события лага (реальные счётчики).
class KillFeed {
    public readonly List<(string text, double t)> Items = new();
    public long Version;
    static double Now() => Stopwatch.GetTimestamp() * 1000.0 / Stopwatch.Frequency;

    public void Push(string text) {
        Items.Insert(0, (text, Now()));
        Version++;
    }

    public void Trim(double seconds = 5, int cap = 6) {
        double cut = Now() - Math.Clamp(seconds,1,30)*1000;
        if(Items.RemoveAll(x => x.t < cut)>0)Version++;
        while(Items.Count>Math.Clamp(cap,1,20)){Items.RemoveAt(Items.Count-1);Version++;}
    }
}
