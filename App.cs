using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

static class Program {
    [STAThread]
    static int Main(string[] args) {
        if(args.Length==2&&args[0]=="--ui-check")Settings.DirectoryOverride=Path.GetFullPath(args[1]);
        else if (args.Length > 0) { N.AttachConsole(uint.MaxValue); return CommandLine.Run(args); }
        AppDomain.CurrentDomain.UnhandledException += (_, e) => Crash(e.ExceptionObject as Exception);
        var app = new Application();
        app.DispatcherUnhandledException += (_, e) => { Crash(e.Exception); MessageBox.Show("zxc LagLab could not complete a UI operation. Details: "+Path.Combine(Settings.Dir_,"crash.log"),"zxc LagLab",MessageBoxButton.OK,MessageBoxImage.Error);e.Handled=true;app.Shutdown(1); };
        var window=new Win();if(Settings.DirectoryOverride!=null)window.Title="zxc LagLab "+Engine.Version+" · UI check";app.Run(window); return 0;
    }

    static void Crash(Exception e) {
        try {
            Directory.CreateDirectory(Settings.Dir_);
            File.AppendAllText(Path.Combine(Settings.Dir_, "crash.log"), DateTime.Now + "\n" + e + "\n\n");
            if (Log.On) Log.E("crash: " + e);
        } catch { }
    }
}

partial class Win : Window {
    readonly Settings S;
    readonly Engine E;
    readonly Grid host = new();
    readonly Rain rain = new();
    readonly HackerRain hackerRain = new();
    readonly StudioBackdrop studioBackdrop = new();
    readonly Particles fxl = new();
    readonly ScrollViewer sv = new();
    readonly StackPanel col = new();
    readonly Flow flow = new();
    readonly List<(FrameworkElement el, string key)> tips = new();
    readonly List<Action> refresh = new();
    readonly DispatcherTimer saveT = new() { Interval = TimeSpan.FromMilliseconds(700) };
    readonly DispatcherTimer statT = new() { Interval = TimeSpan.FromSeconds(4) };
    readonly Dictionary<int, Preset> tagMap = new();
    readonly Random R = new();
    readonly DispatcherTimer capT = new() { Interval = TimeSpan.FromSeconds(8) };
    readonly DispatcherTimer displayTimer = new(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(250) };

    Button big, gbBtn;
    TextBlock title, status, stats;
    Spark spark;
    Spark liveSpark;
    EqBars eq;
    KillFeed feed = new();
    StackPanel feedUi;


    TextBox procBox; Popup procPop;
    Badge badge;
    bool busy, wantOff; int gen, flushTick; long lastHit, lastDrop, lastDup;
    bool Hold => S.Hold && Hotkey.HookAvailable;     // «пока держишь» работает через хук

    public Win(IPacketTransport testTransport = null) {
        S = Settings.Load();
        TextOptions.SetTextFormattingMode(this, TextFormattingMode.Display);
        TextOptions.SetTextRenderingMode(this, TextRenderingMode.Grayscale);
        UseLayoutRounding = true;
        L.LoadOverrides(); L.Set(S.Lang);
        Log.Configure(S.LogOn, S.LogFile, S.LogLevel);
        Sld.Wheel = S.Wheel;
        E = new Engine(S, testTransport);
        E.Event += RecordCaptureEffectMark;
        E.AllowDriverLoad = S.AllowWinDivertLoad;
        InitMonitoring();
        InitCursorFence();
        E.Observe=(bytes,length,address)=>{if(!traffic.Capturing)traffic.Record(bytes,length,address);};
        try{E.SetTrafficRules(S.UseLocalTestScope ? Array.Empty<TrafficRule>() : S.TrafficRules??new());}catch(Exception error){Log.W("Saved flow rules: "+error.Message);S.TrafficRules=new();}
        InitScenarios();
        Fx.Apply(S); Fx.Layer = fxl;

        Title = "zxc LagLab"; Width = 1380; Height = Math.Min(940, SystemParameters.WorkArea.Height - 40); MinWidth = 740; MinHeight = 560;
        Icon = MakeIcon(); Topmost = S.OnTop; AllowDrop = true; Drop += OnDrop;
        InitStyles(); InitSurfaceStyles(); InitMaterialTemplates(); ApplyTheme();
        SetResourceReference(BackgroundProperty, "Bg");

        col.Margin = new Thickness(24, 18, 24, 24);
        sv.Content = col; sv.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
        sv.CanContentScroll = false;
        ApplySmoothScroll();
        rain.ClipToBounds = true; flow.Anim = S.ResizeAnim;
        feedUi = new StackPanel { HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 18, 20), IsHitTestVisible = false };
        host.Children.Add(hackerRain); host.Children.Add(rain); host.Children.Add(fxl); host.Children.Add(shell); host.Children.Add(feedUi);
        InstallWindowChrome();
        // Первый запуск — спросить язык, пока настройки ещё не сохранены
        if (!S.LangPicked) {
            ContentRendered += (_, _) => AskLanguageFirstRun();
        }

        Build(); ApplyLayout(false); RainApply(); AbsurdApply();
        MouseMove += (_, e) => { if (Fx.Fun && Fx.DoTrail) Fx.Layer?.Trail(e.GetPosition(fxl)); };
        if (S.HasWin) ApplySavedBounds();
        Loaded += (_, _) => StudioBounds.KeepCaptionVisible(this);
        Loaded += (_, _) => LoadSavedWallpaper();
        Loaded += (_, _) => {
            if (S.NetworkOverlay.WasOpen && networkOverlay == null)
                ToggleNetworkOverlay();
        };
        SizeChanged += (_, _) => SaveBounds();
        LocationChanged += (_, _) => SaveBounds();
        Deactivated += (_, _) => CancelCap();
        capT.Tick += (_, _) => { CancelCap(); Say(L.T("msg.capcancel"), false); };
        if (S.Overlay) UpdBadge();

        saveT.Tick += (_, _) => { saveT.Stop(); S.Save(); };
        statT.Tick += (_, _) => { statT.Stop(); status.Text = ""; status.Visibility=Visibility.Collapsed; };
        displayTimer.Tick += (_, _) => Tick();
        displayTimer.Start();

        StateChanged += (_, _) => { RainApply(); if (WindowState != WindowState.Minimized) SaveBounds(); };

        Hotkey.Fired += OnHotkey;
        if (Log.On) Log.I("window ready");
    }

    void Tick() {
        traffic.SetEngineObservation(E.On);
        bool minimized = WindowState == WindowState.Minimized;
        if (!minimized) TrafficTick();
        long dDrop = Math.Max(0, E.Dropped-lastDrop), dDup = Math.Max(0,E.Duped-lastDup);
        long dHit = Math.Max(0,E.Hit-lastHit);
        lastDrop=E.Dropped;lastDup=E.Duped;lastHit=E.Hit;
        if((S.KillFeed||networkOverlay?.IsVisible==true&&S.NetworkOverlay.Activity)&&S.FeedPackets){if(dDrop>0)feed.Push(string.Format(UI("Потеряно: {0}","Dropped: {0}"),dDrop));if(dDup>0)feed.Push(string.Format(UI("Дубликаты: {0}","Duplicates: {0}"),dDup));}
        while(notices.TryDequeue(out var message))if(S.FeedSteps)feed.Push(message);
        feed.Trim(S.FeedSeconds,S.FeedLines);
        if (minimized) return;
        string counts = string.Format(L.T("stats"),E.Seen,E.Hit,E.Dropped,E.Duped,E.Qn);
        if (stats.Text != counts) stats.Text = counts;
        if(S.Tab==0) { spark.Push(dHit*4); if(S.EqBars)eq?.Push(E.On?dHit+dDrop*2:0); }
        if(feed.Version!=feedVersion){feedVersion=feed.Version;UpdFeedUi();}
        UpdateScenarioStatus();
        UpdateDashboard();
        telemetry?.Push(E,runner.Report);if(liveSpark!=null)liveSpark.Push(E.On?E.ActualHoldMs:0);
        if(S.Tab==2)UpdPingUi();if(S.Tab==4)UpdLogUi();
        if(S.LogFile&&Log.On&&!SmoothWheel.Busy&&(++flushTick&3)==0)Log.Flush();
    }
    long feedVersion=-1;
    void UpdFeedUi(){
        feedUi.Children.Clear();if(!S.KillFeed)return;
        foreach(var item in feed.Items){var text=Tx(item.text,12);var border=new Border{Child=text,Padding=new Thickness(10,5,10,5),Margin=new Thickness(0,0,0,4),CornerRadius=new CornerRadius(6)};border.SetResourceReference(Border.BackgroundProperty,"Card");feedUi.Children.Add(border);}
    }
    // ================= каркас: шапка + вкладки =================
    void Build() {
        ExitScenarioWorkspace(); BuildShell();
        UpdBtn(); BuildTab();
    }

    void ApplySavedBounds() {
        double vl = SystemParameters.VirtualScreenLeft, vt = SystemParameters.VirtualScreenTop, vw = SystemParameters.VirtualScreenWidth, vh = SystemParameters.VirtualScreenHeight;
        var desktop = new Rect(vl, vt, vw, vh);
        var bounds = StudioBounds.Restore(S.WinX, S.WinY, S.WinW, S.WinH, MinWidth, MinHeight, desktop);
        WindowStartupLocation = WindowStartupLocation.Manual;
        Left = bounds.Left; Top = bounds.Top; Width = bounds.Width; Height = bounds.Height;
        if (S.WinMax) WindowState = WindowState.Maximized;
    }

    // Размер и положение запоминаются всегда, в том числе после ручного изменения мышью.
    void SaveBounds() {
        if (WindowState == WindowState.Minimized || !IsLoaded) return;
        var b = WindowState == WindowState.Maximized ? RestoreBounds : new Rect(Left, Top, Width, Height);
        if (b.Width < 100 || b.Height < 100) return;
        S.HasWin = true; S.WinMax = WindowState == WindowState.Maximized; S.WinX = b.X; S.WinY = b.Y; S.WinW = b.Width; S.WinH = b.Height;
        SaveUiOptions();
    }

    void BuildTab() {
        RecordPageVisit();
        CancelCap();
        dashboardStats=null;liveSpark=null;scenarioStatus=null;measurementStatus=null;telemetry=null;timeline=null;clipInspector=null;clipList=null;libraryList=null;
        ExitScenarioWorkspace();
        ExitTrafficWorkspace();
        ClearMonitorPage();
        runGuide = null; overviewTargetEditor = null; globalEffectStatus = null;
        themeGallery=null;
        col.Children.Clear(); col.Children.Add(flow);
        flow.Children.Clear(); flow.Reset(); tips.Clear(); refresh.Clear();
        UpdateNavigation(); ApplyLayout(false);
        SyncMonitoring();
        Tip(big, "hdr.tip");
        switch (S.Tab) {
            case 0:
                BuildRunGuide();
                // Настраиваемый порядок карточек на главной
                var home=S.HomeLayout=="bind,quick,target,fx,script"?"target,monitor,fx,script,bind,quick":S.HomeLayout;
                var order = (home ?? "target,monitor,fx,script,bind,quick")
                    .Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries)
                    .Select(x => x.Trim().ToLowerInvariant());
                foreach (var id in order) {
                    switch (id) {
                        case "bind": CardBind(); break;
                        case "monitor": CardMonitor(); break;
                        case "quick": CardQuick(); break;
                        case "target": CardTarget(); break;
                        case "fx": CardFx(); break;
                        case "script": CardScript(); break;
                        case "presets": CardPresets(); break;
                        case "ping": CardPing(); break;
                        case "look": CardLook(); break;
                        case "fun": CardFun(); break;
                        case "input": CardInput(); break;
                        case "sound": CardSound(); break;
                        case "window": CardWindow(); break;
                        case "data": CardData(); break;
                        case "logs": CardLogs(); break;
                    }
                }
                break;
            case 1: CardPresets(); break;
            case 2: CardPing(); break;
            case 3: CardLanguage(); CardOverlayShortcut(); CardInput(); CardSound(); CardWindow(); CardData(); CardAbout(); break;
            case 5: BuildScenarioWorkspace(); ApplyTips(); return;
            case 6: CardManualResult(); CardTelemetry(); break;
            case 8: CardNetworkAdvanced(); break;
            case 9: BuildConnections(); ApplyTips(); return;
            case 10: BuildPackets(); ApplyTips(); return;
            case 11: BuildTrafficRules(); break;
            case 12: BuildStreamEditor(); break;
            case 13: BuildMonitoringPage(); break;
            case 7: BuildAppearance(); ApplyTips(); return;
            default: CardLogs(); break;
        }
        if (S.Tab is 1 or 2 or 4) flow.Force = 1;
        flow.InvalidateMeasure();
        ApplyTips();
        sv.ScrollToTop();
        if (Fx.Fun && Fx.Tabs) PopCards();
    }

    void Rebuild() { Dispatcher.BeginInvoke(new Action(Build)); }

    // ================= вкладка «Главная» =================
    void CardBind() {
        var kb = Card("c.bind");
        gbBtn = Btn("", () => BeginCap(gbBtn, SetGlobalBind));
        gbBtn.MouseRightButtonUp += (_, _) => ClearGlobalBind();
        var grow = new DockPanel { Margin = new Thickness(0, 0, 0, 4), Background = Brushes.Transparent };
        var gx = Btn("✕", ClearGlobalBind); gx.Padding = new Thickness(11, 7, 11, 7); gx.Margin = new Thickness(6, 0, 0, 0); DockPanel.SetDock(gx, Dock.Right);
        grow.Children.Add(gx); grow.Children.Add(gbBtn); kb.Children.Add(grow); Tip(gbBtn, "bind.tip"); Tip(gx, "bind.clear");
        refresh.Add(UpdGlobalBind); UpdGlobalBind();
        if (Hotkey.HookAvailable) Row(kb, "hold", "Hold");
        else kb.Children.Add(Tx(L.T("bind.std"), 11.5, false, "Sub"));
        Row(kb, "beep", "Beep"); Row(kb, "auto", "Auto");
        SRow(kb, "autoMs", "AutoMs", 100, 10000, U("ms"));
    }

    void ClearGlobalBind() { S.BindVk = 0; S.BindMods = 0; SyncHotkeys(); Refresh(); Dirty(); }

    void CardTarget() {
        var tg = overviewTargetEditor = Card("c.target");
        Row(tg, "all", "All");
        tg.Children.Add(Cap("proc", null, 6, noIcon: true));
        var prow = new DockPanel { Background = Brushes.Transparent, Margin = new Thickness(0, 0, 0, 4) };
        var pick = Btn("↻", ShowProcs); pick.Padding = new Thickness(12, 4, 12, 4); pick.Margin = new Thickness(6, 0, 0, 0); DockPanel.SetDock(pick, Dock.Right);
        procBox = new TextBox { Text = S.Proc };
        procBox.TextChanged += (_, _) => { S.Proc = procBox.Text; Dirty(); };
        prow.Children.Add(pick); prow.Children.Add(procBox); tg.Children.Add(prow); Tip(prow, "proc.tip"); Tip(procBox, "proc.tip");
        procPop = new Popup { PlacementTarget = procBox, Placement = PlacementMode.Bottom, StaysOpen = false, AllowsTransparency = true, PopupAnimation = PopupAnimation.Fade };
        tg.Children.Add(procPop);
        var advanced = new StackPanel();
        var exp = new Expander { Header=UI("Точная фильтрация и протоколы", "Precise filters and protocols"),Content=advanced,Margin=new Thickness(0,8,0,8),IsExpanded=!string.IsNullOrWhiteSpace(S.Ip)||!string.IsNullOrWhiteSpace(S.Port) };
        tg.Children.Add(exp);
        Row(advanced, "tree", "Tree");
        TxtRow(advanced, "ip", "Ip", noIcon: true); TxtRow(advanced, "port", "Port");
        Row(advanced, "tcp", "Tcp"); Row(advanced, "udp", "Udp"); Row(advanced, "icmp", "Icmp"); Row(advanced, "loop", "Loop");
        tg.Children.Add(Cap("dir", null, 8));
        var dc = Chips(new[] { L.T("dir0"), L.T("dir1"), L.T("dir2") }, S.Dir, k => { S.Dir = k; Dirty(); }, "Dir");
        tg.Children.Add(dc); Tip(dc, "dir.tip");
    }

    void CardFx() {
        var fx = Card("c.fx");
        Row(fx, "fx.delay", "DelayOn"); SRow(fx, "delay", "Delay", 0, 2000, U("ms")); SRow(fx, "jitter", "Jitter", 0, 500, U("ms"), "jitter.tip");
        var jitterOptions = new StackPanel(); fx.Children.Add(new Expander { Header=UI("Модель jitter", "Jitter model"),Content=jitterOptions,Margin=new Thickness(0,8,0,10) });
        Choice(jitterOptions, UI("Распределение", "Distribution"),Enum.GetNames<JitterDistribution>(),(int)S.Distribution,i=>{S.Distribution=(JitterDistribution)i;Dirty();});
        Number(jitterOptions,UI("Корреляция (0–0.99)","Correlation (0–0.99)"),S.JitterCorrelation,0,.99,v=>{S.JitterCorrelation=v;Dirty();});
        jitterOptions.Children.Add(Tx(UI("Jitter здесь — амплитуда вариации добавленной задержки. Измеренный RTT-jitter находится в «Измерениях».","Jitter here is the amplitude of added delay variation. Measured RTT jitter is on Measurements."),11,false,"Sub"));
        Row(fx, "fx.loss", "LossOn"); SRow(fx, "loss", "Loss", 0, 100, "%"); SRow(fx, "burst", "Burst", 0, 100, "%", "burst.tip");
        Row(fx, "fx.bw", "BwOn"); SRow(fx, "kbps", "Kbps", 8, 4096, U("kb"));
        var more=new StackPanel();fx.Children.Add(new Expander{Header=UI("Freeze, всплески, дубликаты и перестановки","Freeze, spikes, duplicates and reorder"),Content=more,Margin=new Thickness(0,10,0,0),IsExpanded=S.FreezeOn||S.SpikeOn||S.DupOn||S.ReOn});
        Row(more, "fx.freeze", "FreezeOn"); SRow(more, "freezeMs", "FreezeMs", 0, 10000, U("ms"), "freezeMs.tip");
        Row(more, "fx.spike", "SpikeOn"); SRow(more, "spikeEvery", "SpikeEvery", 1, 30, U("s"), "spikeEvery.tip"); SRow(more, "spikeMs", "SpikeMs", 50, 3000, U("ms"));
        Row(more, "fx.dup", "DupOn"); SRow(more, "dup", "Dup", 0, 50, "%");
        Row(more, "fx.re", "ReOn"); SRow(more, "re", "Re", 0, 100, "%"); SRow(more, "reMs", "ReMs", 0, 1000, U("ms"), "reMs.tip");
    }

    void ShowProcs() {
        var names = new List<string>();
        foreach (var p in Process.GetProcesses()) {
            try { if (p.MainWindowHandle != IntPtr.Zero) names.Add(p.ProcessName); } catch { } finally { p.Dispose(); }
        }
        var list = new StackPanel();
        foreach (var n in names.Distinct().OrderBy(x => x, StringComparer.OrdinalIgnoreCase)) {
            string nn = n;
            var b = Btn(nn, () => { procBox.Text = string.IsNullOrWhiteSpace(procBox.Text) ? nn : procBox.Text.TrimEnd().TrimEnd(',') + ", " + nn; procPop.IsOpen = false; });
            b.Margin = new Thickness(0, 0, 0, 3); list.Children.Add(b);
        }
        var box = new Border {
            Padding = new Thickness(8), Margin = new Thickness(0, 6, 0, 0), BorderThickness = new Thickness(1.5),
            Child = new ScrollViewer { MaxHeight = 300, MinWidth = 240, Content = list, VerticalScrollBarVisibility = ScrollBarVisibility.Auto }
        };
        box.SetResourceReference(Border.BackgroundProperty, "PopupSurface");
        box.SetResourceReference(Border.BorderBrushProperty, "SurfaceOutline");
        box.SetResourceReference(Border.CornerRadiusProperty, "SurfaceCorner");
        procPop.Child = box; procPop.IsOpen = true;
    }

    // ================= включение / выключение =================
    async void Flip() => await ToggleEffectsAsync();
    async Task ToggleEffectsAsync() {
        if (busy || startingScenario || stoppingAll) return;
        if(!E.On&&traffic.Capturing)traffic.StopCapture();
        busy = true;
        UpdateRunGuide();
        string err = null;
        try {
            if (E.On) { await runner.StopAsync(true); await E.StopAsync(); E.Override(null); gen++; }
            else {
                err = await E.StartAsync();
                if (err == null) { int g = ++gen; if (S.Auto) AutoOff(g); }
            }
        } catch (Exception ex) { if (Log.On) Log.E("flip: " + ex); err = "err.code|" + ex.GetType().Name; }
        busy = false;
        bool off = wantOff; wantOff = false;
        if (err != null) { runLaunchStatus = ErrorMessage(err); UpdateRunGuide(); Err(err); return; }
        runLaunchStatus = "";
        if (off && E.On) {
            if (stoppingAll) await E.StopAsync();
            else { await ToggleEffectsAsync(); return; }
        }
        Fin();
        UpdateRunGuide();
    }

    void AutoOff(int g) {
        Task.Delay((int)S.AutoMs).ContinueWith(_ => Dispatcher.BeginInvoke(new Action(() => { if (E.On && g == gen) Flip(); })));
    }

    long lastFinFx;
    void Fin() {
        SyncRecordState();
        UpdBtn(); UpdBadge();
        string msg = L.T(E.On ? "st.on" : "st.off");
        if ((L.I == 2 || L.Roflan) && R.Next(3) == 0) msg = L.Quote();
        Say(msg, false);
        if (S.Beep) Sfx.Play(E.On ? 1 : 0, S.SndDev, S.SndVol);
        // Тяжёлые FX не чаще раза в 400мс — иначе UI лагает при спаме бинда
        long now = Stopwatch.GetTimestamp();
        if (E.On && (now - lastFinFx) * 1000.0 / Stopwatch.Frequency > 400) {
            lastFinFx = now;
            Fx.Splash(big, 14); Fx.Shake(host);
            if (Fx.Fun && Fx.DoConfetti) Fx.Layer?.Confetti(ActualWidth);
        }
    }

    // Ошибки показываем строкой статуса и коротким звуком, без окон: окно поверх игры выбросило бы тебя из неё.
    string ErrorMessage(string key) {
        var p = key.Split('|');
        return p.Length > 1 ? string.Format(L.T(p[0]), p[1]) : L.T(p[0]);
    }
    void Err(string key) {
        Say(ErrorMessage(key), true);
        if (S.Beep) Sfx.Play(2, S.SndDev, S.SndVol);
    }

    void Say(string m, bool bad) {
        if (status == null) return;
        status.Text = m; status.SetResourceReference(TextBlock.ForegroundProperty, bad ? "Bad" : "Good");
        status.Visibility=Visibility.Visible;
        statT.Stop(); statT.Interval = TimeSpan.FromSeconds(bad ? 12 : 4); statT.Start();
    }

    void UpdBtn() {
        big.Content = UI(E.On ? "■  Остановить" : "▶  Включить эффекты", E.On ? "■  Stop effects" : "▶  Enable effects");
        big.SetResourceReference(Control.BackgroundProperty, E.On ? "Accent2" : "Accent");
        big.SetResourceReference(Control.ForegroundProperty,"OnAccent");
        Fx.Pulse(big,false); Fx.SoftGlow(big,false);
        big.BeginAnimation(OpacityProperty,null);
        if(E.On&&Fx.Fun&&Fx.DoGlow)big.BeginAnimation(OpacityProperty,new DoubleAnimation(0.8,1,TimeSpan.FromSeconds(1)){AutoReverse=true,RepeatBehavior=RepeatBehavior.Forever});
        UpdateShellState();
    }
    // Карточки выезжают по очереди при смене вкладки.
    void PopCards(){
        // A short compositor-only transition. No staggered Dispatcher jobs or layout springs.
        flow.BeginAnimation(OpacityProperty,new DoubleAnimation(0.92,1,TimeSpan.FromMilliseconds(150)));
    }
    bool absurdOn; double hue, hueAcc;

    void AbsurdApply() {
        bool on = S.Fun && S.Absurd;
        if (on == absurdOn) return;
        absurdOn = on;
        if (on) { rain.Configure("★♥♪☺✿❀✦♫", 1, 34, 3.2, Colors.HotPink); RainApply(); Ticker.Add(AbsurdStep); }
        else ApplyTheme();
    }

    bool AbsurdStep(double dt) {
        if (!absurdOn) return false;
        hueAcc += dt; if (hueAcc < 1 / 20.0) return true;
        hue = (hue + hueAcc * 70) % 360; hueAcc = 0;
        Resources["Accent"] = Hsv(hue, 0.55, 1); Resources["Accent2"] = Hsv((hue + 40) % 360, 0.8, 0.95);
        return true;
    }

    static Brush Hsv(double h, double s, double v) {
        double c = v * s, x = c * (1 - Math.Abs(h / 60 % 2 - 1)), m = v - c, r = 0, g = 0, b = 0;
        if (h < 60) { r = c; g = x; } else if (h < 120) { r = x; g = c; } else if (h < 180) { g = c; b = x; }
        else if (h < 240) { g = x; b = c; } else if (h < 300) { r = x; b = c; } else { r = c; b = x; }
        var br = new SolidColorBrush(Color.FromRgb((byte)((r + m) * 255), (byte)((g + m) * 255), (byte)((b + m) * 255))); br.Freeze();
        return br;
    }

    // ================= бинды =================
    void OnHotkey(int tag, bool down) {
        Dispatcher.BeginInvoke(new Action(() => {
            if (tag == CursorLockTag) {
                if (down) ToggleCursorFence();
            } else if (tag == OverlayHotkeyTag) {
                if (down) ToggleNetworkOverlay();
            } else if (tag == 0) {
                if (Hold) { if (down) { if (!E.On) Flip(); } else if (busy) wantOff = true; else if (E.On) Flip(); }
                else if (down) Flip();
            } else if (tagMap.TryGetValue(tag, out var p)) Activate(p, down);
        }));
    }

    void SyncHotkeys() {
        tagMap.Clear();
        var l = new List<Hotkey.Entry>(); int tag = 1;
        if (S.BindVk != 0) l.Add(new Hotkey.Entry { Tag = 0, Kind = S.BindKind, Vk = S.BindVk, Mods = S.BindMods });
        foreach (var p in S.Presets)
            foreach (var b in new[] { p.B1, p.B2 })
                if (b != null && !b.Empty) { l.Add(new Hotkey.Entry { Tag = tag, Kind = b.Kind, Vk = b.Vk, Mods = b.Mods }); tagMap[tag] = p; tag++; }
        // Хук ставится только когда он нужен: кнопки мыши, CapsLock/NumLock/ScrollLock, «пока держишь» или включено вручную.
        if (S.CursorLockBind is { Empty: false, Kind: 0, Mods: > 0 } cursor && Owner(cursor, cursor, false, ignoreOverlay: true) == null)
            l.Add(new Hotkey.Entry { Tag = CursorLockTag, Kind = 0, Vk = cursor.Vk, Mods = cursor.Mods });
        if (S.OverlayBind is { Empty: false } overlay && Owner(overlay, overlay, false) == null)
            l.Add(new Hotkey.Entry { Tag = OverlayHotkeyTag, Kind = overlay.Kind, Vk = overlay.Vk, Mods = overlay.Mods });
        Hotkey.SetMode(S.ForceHook || Hold || l.Any(x => x.Kind == 1 || x.Vk == 0x14 || x.Vk == 0x90 || x.Vk == 0x91));
        var failed = Hotkey.SetAll(l.ToArray());
        if (cursorFence.Monitor.HasValue && !Hotkey.IsRegistered(CursorLockTag)) ReleaseCursorFence();
        if (failed.Length > 0 && status != null) {
            var names = failed.Select(t => t == OverlayHotkeyTag ? UI("Сетевой оверлей", "Network overlay") : t == CursorLockTag ? UI("Блокировка курсора", "Cursor lock") :
                t == 0 ? L.T("bind.global") : tagMap.TryGetValue(t, out var pr) ? PName(pr) : "?").Distinct();
            Say(string.Format(L.T("msg.bindfail"), string.Join(", ", names)), true);
        }
    }

    // Плавная прокрутка: колесо задаёт цель, Ticker догоняет с ease-out.
    bool scrollHooked;
    void ApplySmoothScroll(){
        sv.CanContentScroll=false;
        if(scrollHooked)return;scrollHooked=true;
        _=new SmoothWheel(sv,()=>S.SmoothScroll,()=>S.ScrollDurationMs);
    }
    void AskLanguageFirstRun() {
        var dialog = CreateLanguageDialog(code =>
        {
            S.Lang = code; S.LangPicked = true; L.Set(code); Dirty(); S.Save(); Rebuild();
        });
        dialog.ShowDialog();
    }

    Window CreateLanguageDialog(Action<string> pick)
    {
        var dlg = new Window {
            Title = "zxc LagLab · Language", Width = 490, SizeToContent = SizeToContent.Height,
            WindowStartupLocation = WindowStartupLocation.CenterOwner, Owner = this,
            ResizeMode = ResizeMode.NoResize, WindowStyle = WindowStyle.None, ShowInTaskbar = false,
            Background = ResourceBrush("Card"), UseLayoutRounding = true,
            FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI")
        };
        dlg.Resources.MergedDictionaries.Add(Resources);
        TextBlock Label(string text, double size, string color, bool bold = false) => new()
        {
            Text = text, FontSize = size, Foreground = ResourceBrush(color),
            TextWrapping = TextWrapping.Wrap, FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal
        };
        var panel = new StackPanel();
        var brand = new DockPanel { Margin = new Thickness(0, 0, 0, 21), LastChildFill = true, Background = Brushes.Transparent };
        brand.MouseLeftButtonDown += (_, e) => { if (e.ChangedButton == MouseButton.Left && e.ButtonState == MouseButtonState.Pressed) dlg.DragMove(); };
        var close = new Button { Content = "×", Width = 32, Height = 30, Padding = new Thickness(0), IsCancel = true, ToolTip = "Закрыть / Close" };
        close.Click += (_, _) => dlg.Close();
        System.Windows.Automation.AutomationProperties.SetName(close, close.ToolTip.ToString());
        DockPanel.SetDock(close, Dock.Right);
        brand.Children.Add(close);
        brand.Children.Add(new Image { Source = Icon, Width = 32, Height = 32, Margin = new Thickness(0, 0, 10, 0) });
        var name = Label("zxc LagLab", 15, "Text", true);
        name.VerticalAlignment = VerticalAlignment.Center;
        brand.Children.Add(name);
        panel.Children.Add(brand);
        panel.Children.Add(Label("Выберите язык", 27, "Text", true));
        var subtitle = Label("Choose your language", 14, "Sub");
        subtitle.Margin = new Thickness(0, 3, 0, 17);
        panel.Children.Add(subtitle);
        var choices = new System.Windows.Controls.Primitives.UniformGrid { Columns = 2, Margin = new Thickness(-4, 0, -4, 0) };
        string[] descriptions = { "Русский интерфейс", "English interface", "Фирменный сленг", "Игровой сленг" };
        Button first = null;
        for (int i = 0; i < L.Codes.Length; i++)
        {
            string code = L.Codes[i];
            var option = new StackPanel { MinWidth = 145 };
            option.Children.Add(Label(L.Labels[i], 16, "Text", true));
            option.Children.Add(Label(descriptions[i], 12, "Sub"));
            var b = new Button { Content = option, Tag = code, MinHeight = 66,
                Margin = new Thickness(4), Padding = new Thickness(13, 9, 13, 9), Background = ResourceBrush("Track") };
            System.Windows.Automation.AutomationProperties.SetName(b, L.Labels[i]);
            b.Click += (_, _) => { pick(code); dlg.Close(); };
            first ??= b;
            choices.Children.Add(b);
        }
        panel.Children.Add(choices);
        dlg.Content = new Border { Child = panel, BorderBrush = ResourceBrush("PanelOutline"),
            BorderThickness = new Thickness(1), Padding = new Thickness(24, 20, 24, 23) };
        dlg.Loaded += (_, _) => first?.Focus();
        return dlg;
    }

}
