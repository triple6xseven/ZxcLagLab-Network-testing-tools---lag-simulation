using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

partial class Win {
    readonly List<Button> themeBtns = new();
    TextBox logBox; long logVer = -1;

    void CardLanguage() {
        var sc = Card(UI("Язык", "Language"));
        var lc = Chips(L.Labels, Math.Max(0, Array.IndexOf(L.Codes, S.Lang)), k => { S.Lang = L.Codes[k]; L.Set(S.Lang); Dirty(); Rebuild(); });
        sc.Children.Add(lc); Tip(lc, "lang.tip");
    }

    // ---------- Оформление ----------
    void FillInterfaceOptions(StackPanel sc) {
        Row(sc, "tips", "Tips", v => Rebuild());
        Row(sc, "resize", "ResizeAnim", v => flow.Anim = v);
        Row(sc, "smooth.charts", "SmoothCharts", v => {
            S.PingSmooth = v;
            if (spark != null) spark.Smooth = v;
            if (liveSpark != null) liveSpark.Smooth = v;
        });
        Row(sc, "live.graph", "LiveGraph", v => { if (S.Tab == 0) BuildTab(); });
        Row(sc, "kill.feed", "KillFeed", v => UpdFeedUi());
        Number(sc, UI("Время событий, с", "Event lifetime, s"), S.FeedSeconds, 1, 30, v => { S.FeedSeconds=v; Dirty(); });
        Row(sc, "eq.bars", "EqBars", v => {if(eq!=null)eq.Visibility=v?Visibility.Visible:Visibility.Collapsed;});
        sc.Children.Add(Cap("layout", null, 8));
        var yc = Chips(new[] { L.T("lay.auto"), L.T("lay.port"), L.T("lay.land") }, S.Layout, k => { S.Layout = k; ApplyLayout(true); Dirty(); }, "Layout");
        sc.Children.Add(yc); Tip(yc, "layout.tip");
    }

    void FillHomeLayoutOptions(StackPanel sc) {
        // --- Главная: что показывать и в каком порядке ---
        sc.Children.Add(Cap("home.layout", null, 10));
        sc.Children.Add(Tx(L.T("home.layout.hint"), 11.5, false, "Sub"));
        var homeIds = new[] { "bind", "quick", "target", "fx", "script", "presets", "ping", "look", "fun", "input", "sound", "window", "data", "logs", "monitor" };
        var homeNames = new[] { "c.bind", "c.pre", "c.target", "c.fx", "c.script", "c.pm", "c.ping", "c.look", "c.fun", "c.input", "c.sound", "c.window", "c.data", "c.log", "Network now" };
        var cur = (S.HomeLayout ?? "").Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries).Select(x => x.Trim().ToLowerInvariant()).ToList();
        if (cur.Count == 0) cur = new List<string> { "bind", "quick", "target", "fx", "script" };
        var homePanel = new StackPanel { Margin = new Thickness(0, 4, 0, 0) };
        void RebuildHomeUi() {
            homePanel.Children.Clear();
            for (int i = 0; i < cur.Count; i++) {
                int idx = i;
                string id = cur[i];
                int ni = Array.IndexOf(homeIds, id);
                string label = ni >= 0 ? L.T(homeNames[ni]) : id;
                var row = new Grid { Margin = new Thickness(0, 2, 0, 2) };
                row.ColumnDefinitions.Add(new ColumnDefinition());
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                var lb = Tx((idx + 1) + ". " + label, 13);
                var up = Btn("↑", () => {
                    if (idx <= 0) return;
                    (cur[idx - 1], cur[idx]) = (cur[idx], cur[idx - 1]);
                    S.HomeLayout = string.Join(",", cur); Dirty(); RebuildHomeUi(); if (S.Tab == 0) BuildTab();
                });
                up.Width = 32; up.Padding = new Thickness(0);
                var dn = Btn("↓", () => {
                    if (idx >= cur.Count - 1) return;
                    (cur[idx + 1], cur[idx]) = (cur[idx], cur[idx + 1]);
                    S.HomeLayout = string.Join(",", cur); Dirty(); RebuildHomeUi(); if (S.Tab == 0) BuildTab();
                });
                dn.Width = 32; dn.Padding = new Thickness(0);
                var rm = Btn("×", () => {
                    cur.RemoveAt(idx);
                    S.HomeLayout = string.Join(",", cur); Dirty(); RebuildHomeUi(); if (S.Tab == 0) BuildTab();
                });
                rm.Width = 32; rm.Padding = new Thickness(0);
                Grid.SetColumn(up, 1); Grid.SetColumn(dn, 2); Grid.SetColumn(rm, 3);
                row.Children.Add(lb); row.Children.Add(up); row.Children.Add(dn); row.Children.Add(rm);
                homePanel.Children.Add(row);
            }
            // добавить отсутствующие
            var missing = homeIds.Where(id => !cur.Contains(id)).ToList();
            if (missing.Count > 0) {
                var addRow = new WrapPanel { Margin = new Thickness(0, 6, 0, 0) };
                foreach (var mid in missing) {
                    int ni = Array.IndexOf(homeIds, mid);
                    string label = ni >= 0 ? L.T(homeNames[ni]) : mid;
                    var ab = Btn("+ " + label, () => {
                        cur.Add(mid);
                        S.HomeLayout = string.Join(",", cur); Dirty(); RebuildHomeUi(); if (S.Tab == 0) BuildTab();
                    });
                    Chip(ab); addRow.Children.Add(ab);
                }
                homePanel.Children.Add(addRow);
            }
        }
        RebuildHomeUi();
        sc.Children.Add(homePanel);
    }

    // ---------- Фан-режим: что именно включать ----------
    void CardFun() => FillAnimationOptions(Card("c.fun"));

    void FillAnimationOptions(StackPanel c) {
        // Мастер: включает/выключает все fun-тумблеры разом
        Row(c, "fun.all", "FunAll", v => {
            S.FunClick = S.FunHover = S.FunSlider = S.FunTabs = v;
            S.FunShake = S.FunConfetti = S.FunTrail = S.FunWobble = S.FunGlow = v;
            Fx.Apply(S); AbsurdApply(); Fx.Wobble(title, Fx.Fun && Fx.DoWobble); UpdBtn(); Refresh(); Dirty();
        });
        Row(c, "fun.click", "FunClick", v => { S.FunAll = AllFunOn(); Fx.Apply(S); });
        Row(c, "fun.hover", "FunHover", v => { S.FunAll = AllFunOn(); Fx.Apply(S); });
        Row(c, "fun.slider", "FunSlider", v => { S.FunAll = AllFunOn(); Fx.Apply(S); });
        Row(c, "fun.tabs", "FunTabs", v => { S.FunAll = AllFunOn(); Fx.Apply(S); });
        Row(c, "fun.shake", "FunShake", v => { S.FunAll = AllFunOn(); Fx.Apply(S); });
        Row(c, "fun.confetti", "FunConfetti", v => { S.FunAll = AllFunOn(); Fx.Apply(S); });
        Row(c, "fun.trail", "FunTrail", v => { S.FunAll = AllFunOn(); Fx.Apply(S); });
        Row(c, "fun.wobble", "FunWobble", v => { S.FunAll = AllFunOn(); Fx.Apply(S); Fx.Wobble(title, Fx.Fun && Fx.DoWobble); });
        Row(c, "fun.glow", "FunGlow", v => { S.FunAll = AllFunOn(); Fx.Apply(S); UpdBtn(); });
        // Абсурд — как раньше: отдельный режим «всё сразу» через OR, тумблеры не трогает
        Row(c, "fun.absurd", "Absurd", v => { Fx.Apply(S); AbsurdApply(); Fx.Wobble(title, Fx.Fun && Fx.DoWobble); UpdBtn(); });
    }

    bool AllFunOn() => S.FunClick && S.FunHover && S.FunSlider && S.FunTabs && S.FunShake && S.FunConfetti && S.FunTrail && S.FunWobble && S.FunGlow;

    // ---------- Ввод ----------
    void CardInput() {
        var c = Card("c.input");
        c.Children.Add(Tx(MouseNavigationHint, 12, false, "Sub"));
        c.Children.Add(Cap("wheel"));
        var wc = Chips(new[] { L.T("wheel.0"), L.T("wheel.1"), L.T("wheel.2") }, S.Wheel, k => { S.Wheel = k; Sld.Wheel = k; Refresh(); Dirty(); });
        c.Children.Add(wc); Tip(wc, "wheel.tip");
        c.Children.Add(Tx(L.T("wheel.hint"), 11.5, false, "Sub"));
        if (Hotkey.HookAvailable) {
            Row(c, "hook.force", "ForceHook", v => { SyncHotkeys(); Refresh(); });
            var hs = Tx("", 11.5, false, "Sub"); c.Children.Add(hs);
            void Upd() { hs.Text = string.Format(L.T("hook.state"), L.T(Hotkey.HookMode ? "hook.on" : "hook.off")); }
            Upd(); refresh.Add(Upd);
        }
        BuildCursorFenceOptions(c);
    }

    // ---------- Звук ----------
    void CardSound() {
        var c = Card("c.sound");
        Row(c, "beep", "Beep");
        SRow(c, "sndVol", "SndVol", 0, 100, "%");
        c.Children.Add(Cap("snd.dev", null, 6));
        var names = new List<string> { L.T("snd.default") }; names.AddRange(Sfx.Devices());
        var dc = Chips(names.ToArray(), Math.Min(Math.Max(0, S.SndDev + 1), names.Count - 1), k => { S.SndDev = k - 1; Dirty(); });
        c.Children.Add(dc); Tip(dc, "snd.dev.tip");
        var tb = Btn(L.T("snd.test"), () => {
            Sfx.Play(1, S.SndDev, S.SndVol);
            Task.Delay(550).ContinueWith(_ => Dispatcher.BeginInvoke(new Action(() => Sfx.Play(0, S.SndDev, S.SndVol))));
        });
        Chip(tb); c.Children.Add(tb);
        c.Children.Add(Tx(L.T("snd.obs"), 11.5, false, "Sub"));
    }

    // ---------- Окно ----------
    void CardWindow() {
        var c = Card("c.window");
        Row(c, "ontop", "OnTop", v => Topmost = v);
        Row(c, "overlay", "Overlay", v => UpdBadge());
        Toggle(c, UI("Показывать состояние курсора в оверлеях", "Show cursor status in overlays"),
            S.NetworkOverlay.CursorStatus, v =>
            {
                S.NetworkOverlay.CursorStatus = v;
                UpdBadge();
                RefreshOverlay();
                SaveUiOptions();
            });
        c.Children.Add(Cap("overlay.pos", null, 6));
        c.Children.Add(Chips(new[] { "↖", "↗", "↙", "↘" }, S.OverlayPos, k => { S.OverlayPos = k; UpdBadge(); Dirty(); }, "OverlayPos"));
    }

    // ---------- Данные ----------
    void CardData() {
        var c = Card("c.data");
        Row(c, "remember", "Remember");
        var w = new WrapPanel { Background = Brushes.Transparent, Margin = new Thickness(0, 6, 0, 0) };
        var open = Btn(L.T("data.open"), () => {
            try { System.IO.Directory.CreateDirectory(Settings.Dir_); Process.Start(new ProcessStartInfo("explorer.exe", Settings.Dir_) { UseShellExecute = true }); } catch { }
        });
        Chip(open); w.Children.Add(open);
        Button rb = null; bool armed = false;
        rb = Btn(L.T("data.reset"), () => {
            if (!armed) {
                armed = true; rb.Content = L.T("data.reset2");
                Task.Delay(3000).ContinueWith(_ => Dispatcher.BeginInvoke(new Action(() => { armed = false; rb.Content = L.T("data.reset"); })));
                return;
            }
            ResetAll();
        });
        Chip(rb); w.Children.Add(rb);
        c.Children.Add(w); Tip(w, "data.tip");
    }

    void ResetAll() {
        var d = new Settings(); d.Seed();
        foreach (var f in typeof(Settings).GetFields()) if (!f.IsStatic) f.SetValue(S, f.GetValue(d));
        E.AllowDriverLoad = S.AllowWinDivertLoad;
        L.Set(S.Lang); Sld.Wheel = S.Wheel; Fx.Apply(S); AbsurdApply(); Topmost = S.OnTop; flow.Anim = S.ResizeAnim;
        Log.Configure(S.LogOn, S.LogFile, S.LogLevel);
        ApplyTheme(); ApplyLayout(false); RainApply(); SyncHotkeys(); sel = null;
        Build(); Dirty();
    }

    // ---------- Логи ----------
    void CardLogs() {
        var c = Card("c.log");
        Row(c, "log.on", "LogOn", v => { Log.Configure(S.LogOn, S.LogFile, S.LogLevel); logVer = -1; UpdLogUi(); });
        Row(c, "log.file", "LogFile", v => Log.Configure(S.LogOn, S.LogFile, S.LogLevel));
        c.Children.Add(Cap("log.level", null, 6));
        var lc = Chips(new[] { L.T("lvl.0"), L.T("lvl.1"), L.T("lvl.2") }, S.LogLevel, k => { S.LogLevel = k; Log.Configure(S.LogOn, S.LogFile, k); Dirty(); });
        c.Children.Add(lc); Tip(lc, "log.level.tip");
        var w = new WrapPanel { Background = Brushes.Transparent };
        void Mk(string key, Action a) { var b = Btn(L.T(key), a); Chip(b); w.Children.Add(b); }
        Mk("log.copy", () => Clip(string.Join("\n", Log.Last(3000))));
        Mk("log.clear", () => { Log.Clear(); logVer = -1; UpdLogUi(); });
        Mk("log.open", () => { try { System.IO.Directory.CreateDirectory(Log.Dir); Process.Start(new ProcessStartInfo("explorer.exe", Log.Dir) { UseShellExecute = true }); } catch { } });
        c.Children.Add(w);
        logBox = new TextBox {
            IsReadOnly = true, AcceptsReturn = true, TextWrapping = TextWrapping.NoWrap, FontFamily = new FontFamily("Consolas"), FontSize = 11.5, Height = 340,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Auto
        };
        c.Children.Add(logBox); Tip(logBox, "log.box.tip");
        logVer = -1; UpdLogUi();
    }

    void UpdLogUi() {
        if (logBox == null) return;
        if (!Log.On) { if (logVer != -2) { logBox.Text = L.T("log.empty"); logVer = -2; } return; }
        long v = Log.Version; if (v == logVer) return;
        logVer = v;
        logBox.Text = string.Join("\n", Log.Last(400)); logBox.ScrollToEnd();
    }
}
