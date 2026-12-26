using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Threading;
using System.Windows.Media;
using System.Windows.Media.Imaging;

partial class Win {
    // ================= мелкие помощники =================
    static Color Col(string h) => (Color)ColorConverter.ConvertFromString(h);
    static string U(string u) => u switch { "ms" => L.T("u.ms"), "s" => L.T("u.s"), "kb" => L.T("u.kb"), _ => u };

    object Get(string f) => typeof(Settings).GetField(f).GetValue(S);
    void Set(string f, object v) => typeof(Settings).GetField(f).SetValue(S, v);
    void Dirty() { settingsRevision++; SyncRecordState(); saveT.Stop(); saveT.Start(); }
    void Refresh() { foreach (var r in refresh) r(); SyncRecordState(); }
    void Tip(FrameworkElement e, string key) { tips.Add((e, key)); }
    // Значок ⓘ рисуем только там, где подсказка действительно есть.
    string Lb(string key, string tipKey = null) { string tk = tipKey ?? key + ".tip"; return L.T(key) + (S.Tips && L.T(tk) != tk ? "\u00A0ⓘ" : ""); }

    // Подпись с подсказкой. noIcon — без «ⓘ» в тексте (только hover на поле).
    TextBlock Cap(string key, string tipKey = null, double top = 0, bool noIcon = false) {
        string tk = tipKey ?? key + ".tip";
        var t = Tx(noIcon ? L.T(key) : Lb(key, tk), 12, false, "Sub");
        t.Background = Brushes.Transparent;
        if (top > 0) t.Margin = new Thickness(0, top, 0, 2);
        if (!noIcon && L.T(tk) != tk) Tip(t, tk);
        return t;
    }

    TextBlock Tx(string text, double size = 13, bool bold = false, string brush = "Text") {
        var t = new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center };
        TrackTextSize(t, TextBlock.FontSizeProperty, size);
        if (bold) t.FontWeight = FontWeights.SemiBold;
        t.SetResourceReference(TextBlock.ForegroundProperty, brush);
        return t;
    }

    void Chip(Button b) { b.Margin = new Thickness(0, 0, 6, 6); b.Padding = new Thickness(11, 5, 11, 5); }

    Button Btn(string text, Action a) {
        var b = new Button { Content = text };
        b.Click += (_, _) => { Fx.Pop(b); a?.Invoke(); };
        b.MouseEnter += (_, _) => { if (Fx.Fun && Fx.Hover) Fx.Scale(b, 1.06, true); };
        b.MouseLeave += (_, _) => { if (b.RenderTransform is ScaleTransform) Fx.Scale(b, 1, false); };
        return b;
    }

    StackPanel Card(string key) {
        var s = new StackPanel();
        var t = Tx(L.T(key), 16, true); t.Margin = new Thickness(0, 0, 0, 14); s.Children.Add(t);
        var b = new Border { CornerRadius = new CornerRadius(12), Padding = new Thickness(20), Child = s };
        b.SetResourceReference(Border.CornerRadiusProperty,"CardCorner");
        b.SetResourceReference(Border.BorderThicknessProperty,"FrameThickness");
        b.SetResourceReference(Border.BorderBrushProperty,"PanelOutline");
        b.SetResourceReference(Border.BackgroundProperty, "Card");
        // Flat frame: no blur or animation during scrolling.
        if (S.Frames) {
            b.SetResourceReference(Border.BorderBrushProperty, "PanelOutline");
        }
        flow.Children.Add(b);
        return s;
    }

    void Row(StackPanel p, string key, string field, Action<bool> after = null, string tipKey = null) {
        var g = new Grid { Margin = new Thickness(0, 5, 0, 5), Background = Brushes.Transparent };
        g.ColumnDefinitions.Add(new ColumnDefinition());
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var lb = Tx(Lb(key), 14); lb.Margin = new Thickness(0, 0, 10, 0);
        var sw = new Sw((bool)Get(field));
        sw.Changed += v => { Set(field, v); after?.Invoke(v); Dirty(); };
        Grid.SetColumn(sw, 1);
        g.Children.Add(lb); g.Children.Add(sw); p.Children.Add(g);
        Tip(g, tipKey ?? key + ".tip");
        refresh.Add(() => sw.Put((bool)Get(field)));
    }

    void SRow(StackPanel p, string key, string field, double min, double max, string unit, string tipKey = null) {
        var g = new Grid { Margin = new Thickness(0, 2, 0, 2), Background = Brushes.Transparent };
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(118) });
        g.ColumnDefinitions.Add(new ColumnDefinition());
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(84) });
        var lb = Tx(tipKey != null ? Lb(key) : L.T(key), 12, false, "Sub");
        var sl = new Sld(min, max, Math.Clamp(Convert.ToDouble(Get(field)), min, max));
        var vt = Tx("", 12); vt.TextAlignment = TextAlignment.Right; vt.Cursor = Cursors.IBeam;
        var ed = new TextBox { Visibility = Visibility.Collapsed, FontSize = 12, Padding = new Thickness(2, 0, 2, 0), TextAlignment = TextAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
        var cell = new Grid { Background = Brushes.Transparent }; cell.Children.Add(vt); cell.Children.Add(ed);
        void Show() { vt.Text = (Sld.Wheel != 0 ? "↕ " : "") + $"{sl.Val:0} {unit}"; }
        Show();
        void EndEdit(bool ok) {
            if (ed.Visibility != Visibility.Visible) return;
            if (ok) {
                string d = new string(ed.Text.Where(ch => char.IsDigit(ch) || ch == '.' || ch == ',' || ch == '-').ToArray()).Replace(',', '.');
                if (double.TryParse(d, NumberStyles.Float, CultureInfo.InvariantCulture, out var v)) { sl.Put(v); Set(field, sl.Val); Show(); Dirty(); }
            }
            ed.Visibility = Visibility.Collapsed; vt.Visibility = Visibility.Visible;
        }
        vt.MouseLeftButtonUp += (_, _) => { ed.Text = $"{sl.Val:0}"; vt.Visibility = Visibility.Hidden; ed.Visibility = Visibility.Visible; ed.Focus(); ed.SelectAll(); };
        ed.KeyDown += (_, e) => { if (e.Key == Key.Enter) { EndEdit(true); e.Handled = true; } else if (e.Key == Key.Escape) { EndEdit(false); e.Handled = true; } };
        ed.LostKeyboardFocus += (_, _) => EndEdit(true);
        sl.Changed += v => { Set(field, v); Show(); Dirty(); };
        Grid.SetColumn(sl, 1); Grid.SetColumn(cell, 2);
        g.Children.Add(lb); g.Children.Add(sl); g.Children.Add(cell); p.Children.Add(g);
        if (tipKey != null) Tip(g, tipKey);
        Tip(vt, "val.tip");
        refresh.Add(() => { sl.Put(Convert.ToDouble(Get(field))); Show(); });
    }

    void TxtRow(StackPanel p, string key, string field, string tipKey = null, bool noIcon = false) {
        string tk = tipKey ?? key + ".tip";
        var lb = Tx(noIcon ? L.T(key) : Lb(key, tk), 12, false, "Sub"); lb.Margin = new Thickness(0, 6, 0, 2); p.Children.Add(lb);
        var tb = new TextBox { Text = (string)Get(field) };
        tb.TextChanged += (_, _) => { Set(field, tb.Text); Dirty(); };
        p.Children.Add(tb); Tip(tb, tk);
        refresh.Add(() => tb.Text = (string)Get(field));
    }

    WrapPanel Chips(string[] names, int cur, Action<int> pick, string field = null) {
        var wp = new WrapPanel { Margin = new Thickness(0, 2, 0, 4), Background = Brushes.Transparent };
        var bs = new List<Button>();
        void Paint(int sel) {
            for (int j = 0; j < bs.Count; j++) {
                bs[j].SetResourceReference(Control.BackgroundProperty, j == sel ? "Accent" : "Track");
                bs[j].SetResourceReference(Control.ForegroundProperty, j == sel ? "OnAccent" : "Text");
            }
        }
        for (int i = 0; i < names.Length; i++) {
            int idx = i;
            var b = Btn(names[i], () => { Paint(idx); pick(idx); });
            Chip(b); bs.Add(b); wp.Children.Add(b);
        }
        Paint(cur);
        if (field != null) refresh.Add(() => Paint(Convert.ToInt32(Get(field))));
        return wp;
    }

    // ================= стили и темы =================
    void InitStyles() {
        const string ns = "xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'";

        Resources[typeof(Button)] = XamlReader.Parse(
            "<Style " + ns + " TargetType='Button'>" +
            "<Setter Property='Background' Value='{DynamicResource Accent}'/>" +
            "<Setter Property='Foreground' Value='{DynamicResource OnAccent}'/>" +
            "<Setter Property='Padding' Value='12,7,12,7'/>" +
            "<Setter Property='Cursor' Value='Hand'/>" +
            "<Setter Property='Template'><Setter.Value><ControlTemplate TargetType='Button'>" +
            "<Border x:Name='bd' Background='{TemplateBinding Background}' BorderBrush='{TemplateBinding BorderBrush}' BorderThickness='{TemplateBinding BorderThickness}' CornerRadius='{DynamicResource ButtonCorner}' Padding='{TemplateBinding Padding}'>" +
            "<ContentPresenter HorizontalAlignment='Center' VerticalAlignment='Center'/></Border>" +
            "<ControlTemplate.Triggers>" +
            "<Trigger Property='IsMouseOver' Value='True'><Setter TargetName='bd' Property='Opacity' Value='0.86'/></Trigger>" +
            "<Trigger Property='IsPressed' Value='True'><Setter TargetName='bd' Property='Opacity' Value='0.7'/></Trigger>" +
            "</ControlTemplate.Triggers></ControlTemplate></Setter.Value></Setter></Style>");

        Resources[typeof(TextBox)] = XamlReader.Parse(
            "<Style " + ns + " TargetType='TextBox'>" +
            "<Setter Property='Background' Value='{DynamicResource SurfaceFill}'/>" +
            "<Setter Property='Foreground' Value='{DynamicResource Text}'/>" +
            "<Setter Property='CaretBrush' Value='{DynamicResource Text}'/>" +
            "<Setter Property='BorderBrush' Value='{DynamicResource SurfaceOutline}'/>" +
            "<Setter Property='Padding' Value='6,4,6,4'/>" +
            "<Setter Property='Template'><Setter.Value><ControlTemplate TargetType='TextBox'>" +
            "<Grid><Border x:Name='edge' Background='{TemplateBinding Background}' BorderBrush='{TemplateBinding BorderBrush}' BorderThickness='1' CornerRadius='{DynamicResource SurfaceCorner}'/>" +
            "<Border Margin='3' BorderBrush='{DynamicResource SurfaceInset}' BorderThickness='1' CornerRadius='{DynamicResource SurfaceCorner}' IsHitTestVisible='False'/>" +
            "<ScrollViewer x:Name='PART_ContentHost' Margin='{TemplateBinding Padding}' Focusable='False'/></Grid>" +
            "<ControlTemplate.Triggers><Trigger Property='IsKeyboardFocusWithin' Value='True'><Setter TargetName='edge' Property='BorderBrush' Value='{DynamicResource Accent}'/><Setter TargetName='edge' Property='BorderThickness' Value='2'/></Trigger>" +
            "<Trigger Property='IsEnabled' Value='False'><Setter TargetName='edge' Property='Opacity' Value='.45'/></Trigger></ControlTemplate.Triggers>" +
            "</ControlTemplate></Setter.Value></Setter></Style>");

        string ScrollBarTemplate(bool horizontal)
        {
            string orientation = horizontal ? "Horizontal" : "Vertical";
            string reversed = horizontal ? "False" : "True";
            string decrease = horizontal ? "PageLeft" : "PageUp";
            string increase = horizontal ? "PageRight" : "PageDown";
            string margin = horizontal ? "0,1,0,1" : "1,0,1,0";
            return "<Setter Property='Template'><Setter.Value><ControlTemplate TargetType='ScrollBar'>" +
                $"<Grid Background='Transparent'><Track x:Name='PART_Track' Orientation='{orientation}' IsDirectionReversed='{reversed}'>" +
                $"<Track.DecreaseRepeatButton><RepeatButton Command='ScrollBar.{decrease}Command' Opacity='0' Focusable='False'/></Track.DecreaseRepeatButton>" +
                "<Track.Thumb><Thumb><Thumb.Template><ControlTemplate TargetType='Thumb'>" +
                $"<Border CornerRadius='4' Margin='{margin}' Background='{{DynamicResource Accent}}'/>" +
                "</ControlTemplate></Thumb.Template></Thumb></Track.Thumb>" +
                $"<Track.IncreaseRepeatButton><RepeatButton Command='ScrollBar.{increase}Command' Opacity='0' Focusable='False'/></Track.IncreaseRepeatButton>" +
                "</Track></Grid></ControlTemplate></Setter.Value></Setter>";
        }
        Resources[typeof(System.Windows.Controls.Primitives.ScrollBar)] = XamlReader.Parse(
            "<Style " + ns + " TargetType='ScrollBar'><Setter Property='Width' Value='9'/>" + ScrollBarTemplate(false) +
            "<Style.Triggers><Trigger Property='Orientation' Value='Horizontal'>" +
            "<Setter Property='Width' Value='Auto'/><Setter Property='Height' Value='9'/>" + ScrollBarTemplate(true) +
            "</Trigger></Style.Triggers></Style>");
    }

    void ApplyTheme() {
        var t = Theme.All.FirstOrDefault(x => x.Name == S.Theme) ?? Theme.All[0];
        Resources["ButtonCorner"]=new CornerRadius(t.ControlKind==1?3:t.ControlKind==2?5:t.ControlKind==3?2:t.ControlKind==4?3:7);
        Resources["SwitchCorner"]=new CornerRadius(t.ControlKind==1?2:t.ControlKind==2?5:t.ControlKind==3?1:t.ControlKind==4?3:13);
        Resources["ThumbCorner"]=new CornerRadius(t.ControlKind==1?1:t.ControlKind==3?0:t.ControlKind==4?2:10);
        void B(string k, string h, byte a = 255) { var c = Col(h); c.A = a; var br = new SolidColorBrush(c); br.Freeze(); Resources[k] = br; }
        // Контент всегда читаемый. Лёгкая прозрачность только у Card на glass/aero.
        byte cardA = t.Trail > 1 ? (byte)225 : t.CardAlpha;
        if(S.GlassEnabled)cardA=(byte)(Math.Clamp(S.GlassOpacity,0,100)*2.55);
        B("Bg", t.Bg, 255); B("Card", t.Card, cardA);
        SetResourceReference(BackgroundProperty,"Bg");
        host.Background = Brushes.Transparent;
        studioBackdrop.Prism=t.Name is "Prism Glass" or "Glass" or "zxc";
        studioBackdrop.ZxcLights = t.Name == "zxc";
        ApplyWallpaper(t);
        studioBackdrop.Intensity=S.GlassEnabled?S.GlassOpacity/100:t.Name=="Glass"?.25:1;studioBackdrop.InvalidateVisual();
        B("Text", t.Text); B("Sub", t.Sub); B("Accent", t.Accent); B("Accent2", t.Accent2); B("OnAccent", t.OnAccent); B("Track", t.Track);
        B("PopupSurface",t.Card);
        B("PanelOutline", t.Sub, t.Dark ? (byte)55 : (byte)45);
        B("NavSelected",t.Accent,40); B("Sidebar",t.Card,S.GlassEnabled?(byte)(Math.Clamp(S.GlassOpacity,0,100)*2.55):(byte)240);
        B("Good", t.Dark ? "#4DFFA6" : "#1FAA6A"); B("Bad", t.Dark ? "#FF6B8B" : "#D81B60");
        ApplyTypography();
        var rainPattern = t.Name == "zxc" ? RainPattern.Streaks : RainPattern.Glyphs;
        rain.Configure(t.Glyphs, t.Trail, t.Cell, t.Speed, Col(t.RainCol), rainPattern);
        Fx.GlowColor = ((SolidColorBrush)Resources["Accent2"]).Color;
        fxl.Col = (Brush)Resources["Accent2"]; fxl.Glyphs = t.Glyphs;
        // Характер частиц по теме — чтобы темы реально отличались, а не только глифами.
        fxl.Style = t.Name switch {
            "Bubblegum" or "Sakura" or "Hot Pink" or "Strawberry Milk" or "Cotton Candy" or "Midnight Pink" or "Lavender" => 1,
            "Cyberpunk" or "Hacker" or "Mono" => 2,
            "Ember" or "Sunset" => 3,
            "Ice" or "Nord" => 4,
            "Ocean" => 5,
            "Toxic" => 6,
            "Vaporwave" or "Neon" or "Dracula" => 7,
            _ => 0
        };
        ApplyTips();
        ApplyChrome(t); ApplyThemeChrome(t); UpdateAppearancePreview();
    }

    // Chrome: glass/aero = DWM backdrop + читаемый фон. XP = classic corners. Никакой alpha=1.
    void ApplyChrome(Theme t) {
        try {
            var h = new System.Windows.Interop.WindowInteropHelper(this).Handle;
            if (h == IntPtr.Zero) {
                SourceInitialized -= OnChromeInit;
                SourceInitialized += OnChromeInit;
                return;
            }
            ApplyChromeHwnd(h, t);
        } catch { }
    }

    void OnChromeInit(object s, EventArgs e) {
        SourceInitialized -= OnChromeInit;
        var t = Theme.All.FirstOrDefault(x => x.Name == S.Theme) ?? Theme.All[0];
        try { ApplyChromeHwnd(new System.Windows.Interop.WindowInteropHelper(this).Handle, t); } catch { }
    }

    void ApplyChromeHwnd(IntPtr h, Theme t) {
        // XP: острые углы окна
        try {
            int corner = t.Chrome == 3 ? N.DWMWCP_DONOTROUND : N.DWMWCP_DEFAULT;
            N.DwmSetWindowAttribute(h, N.DWMWA_WINDOW_CORNER_PREFERENCE, ref corner, 4);
        } catch { }
        RainApply();
        ApplyGlass(h,t);
    }

    void PaintThemes() {
        for (int i = 0; i < themeBtns.Count; i++) {
            bool sel = (string)themeBtns[i].Tag == S.Theme;
            themeBtns[i].BorderThickness = new Thickness(2);
            themeBtns[i].SetResourceReference(Control.BorderBrushProperty, sel ? "Text" : "TransparentBrush");
        }
    }

    object MakeTip(string text) {
        var tb = new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap, MaxWidth = 320, FontSize = 12.5 };
        return new ToolTip {
            Content = tb, Padding = new Thickness(10, 7, 10, 7), BorderThickness = new Thickness(1.5),
            Background = (Brush)Resources["Card"], BorderBrush = (Brush)Resources["Accent"], Foreground = (Brush)Resources["Text"]
        };
    }

    void ApplyTips() {
        foreach (var (el, key) in tips) {
            string s = L.T(key);
            if (S.Tips && s != key) {
                el.ToolTip = MakeTip(s);
                ToolTipService.SetInitialShowDelay(el, 300); ToolTipService.SetShowDuration(el, 20000);
            } else el.ToolTip = null;
        }
    }

    void RainApply()
    {
        bool show = S.Bg && WindowState != WindowState.Minimized;
        bool hacker = S.Theme == "Hacker" && !Fx.IsAbsurd;
        hackerRain.SetRunning(show && hacker);
        if (show && !hacker) rain.Start(); else rain.Stop();
    }

    // Раскладка: Авто — колонки по ширине окна; Портрет — одна колонка; Альбом — несколько колонок.
    // При явном Портрет/Альбом формат сохраняется независимо от ручного ресайза (Force).
    void ApplyLayout(bool animate) {
        flow.Force = S.Layout == 1 ? 1 : 0;
        flow.MinCols = 1;
        flow.MinW = S.Layout == 2 ? 390 : 450;
        col.MaxWidth = double.PositiveInfinity;
        col.HorizontalAlignment = HorizontalAlignment.Stretch;
        flow.InvalidateMeasure();
        if (S.Tab is 1 or 2 or 4) flow.Force=1;
    }

    void AnimSize(double tw, double th) {
        if (WindowState != WindowState.Normal) return;
        Width = Math.Max(MinWidth,tw); Height = Math.Max(MinHeight,th);
    }

    void UpdBadge() {
        if (!S.Overlay) { badge?.Hide(); return; }
        badge ??= new Badge();
        var cursorStatus = ShowCursorOverlayStatus ? CursorLockStatus : null;
        badge.Set(E.On, S.OverlayPos, cursorStatus);
        if (!badge.IsVisible) { badge.Show(); badge.Set(E.On, S.OverlayPos, cursorStatus); }
    }

    static ImageSource MakeIcon() {
        var image = new IconBitmapDecoder(new Uri("pack://application:,,,/zxc-mark-10.ico"), BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
        return image.Frames.FirstOrDefault(frame => frame.PixelWidth == 64) ?? image.Frames[0];
    }

    // ================= запись бинда =================
    Button capBtn; Action<Bind> capDone;
    bool cap, hasPend, bC, bN, bS; uint pVk, pMods; int pKind;

    static uint ModsNow() {
        var m = Keyboard.Modifiers;
        return (m.HasFlag(ModifierKeys.Alt) ? 1u : 0u) | (m.HasFlag(ModifierKeys.Control) ? 2u : 0u) | (m.HasFlag(ModifierKeys.Shift) ? 4u : 0u);
    }

    static string BindText(Bind b) {
        string m = ((b.Mods & 2) != 0 ? "Ctrl+" : "") + ((b.Mods & 1) != 0 ? "Alt+" : "") + ((b.Mods & 4) != 0 ? "Shift+" : "");
        if (b.Kind == 1) return m + (b.Vk == 4 ? "Mouse3 (wheel)" : b.Vk == 5 ? "Mouse4 (side)" : "Mouse5 (side)");
        string k = KeyInterop.KeyFromVirtualKey((int)b.Vk).ToString();
        k = k switch { "Capital" => "CapsLock", "Scroll" => "ScrollLock", "Next" => "PageDown", "Prior" => "PageUp", "Return" => "Enter", "Back" => "Backspace", "OemTilde" => "~", _ => k };
        return m + k;
    }

    void UpdGlobalBind() {
        if (gbBtn == null) return;
        gbBtn.Content = cap && capBtn == gbBtn ? L.T("bind.press")
            : S.BindVk == 0 ? L.T("bind.none")
            : string.Format(L.T("bind.btn"), BindText(new Bind { Kind = S.BindKind, Vk = S.BindVk, Mods = S.BindMods }));
    }

    // Кто уже занимает этот бинд: null = свободен.
    new string Owner(Bind b, Bind except, bool exceptGlobal, bool ignoreOverlay = false) {
        if (!exceptGlobal && S.BindVk != 0 && b.Same(new Bind { Kind = S.BindKind, Vk = S.BindVk, Mods = S.BindMods })) return L.T("bind.global");
        if (!ignoreOverlay && S.OverlayBind != except && b.Same(S.OverlayBind)) return UI("Сетевой оверлей", "Network overlay");
        if (S.CursorLockBind != except && b.Same(S.CursorLockBind)) return UI("Блокировка курсора", "Cursor lock");
        foreach (var p in S.Presets)
            foreach (var x in new[] { p.B1, p.B2 })
                if (x != except && b.Same(x)) return PName(p);
        return null;
    }

    void SetGlobalBind(Bind b) {
        string o = Owner(b, null, true);
        if (o != null) { Say(string.Format(L.T("msg.bindused"), o), true); return; }
        S.BindKind = b.Kind; S.BindVk = b.Vk; S.BindMods = b.Mods;
        SyncHotkeys(); Dirty(); Say(L.T("st.bound"), false);
    }

    void CancelCap() {
        if (!cap) return;
        capT.Stop(); cap = false; hasPend = false; capDone = null; Hotkey.Paused = false; Refresh();
    }

    static bool Inside(DependencyObject d, DependencyObject root) {
        while (d != null) {
            if (d == root) return true;
            d = d is Visual || d is System.Windows.Media.Media3D.Visual3D ? VisualTreeHelper.GetParent(d) : LogicalTreeHelper.GetParent(d);
        }
        return false;
    }

    void BeginCap(Button where, Action<Bind> done) {
        if (cap && capBtn == where) { CancelCap(); return; }          // повторный клик по той же кнопке = отмена
        if (cursorFence.Monitor.HasValue)
        {
            ReleaseCursorFence();
            if (cursorFence.Monitor.HasValue) return;
        }
        capT.Stop(); capT.Start();
        capBtn = where; capDone = done; cap = true; hasPend = false;
        bC = Keyboard.IsKeyToggled(Key.CapsLock); bN = Keyboard.IsKeyToggled(Key.NumLock); bS = Keyboard.IsKeyToggled(Key.Scroll);
        Hotkey.Paused = true;
        Refresh(); Focus();
    }

    protected override void OnPreviewKeyDown(KeyEventArgs e) {
        if (!cap) { base.OnPreviewKeyDown(e); return; }
        e.Handled = true;
        var k = e.Key == Key.System ? e.SystemKey : e.Key;
        if (k == Key.Escape) { CancelCap(); return; }
        if (hasPend) return;
        if (k is Key.LeftCtrl or Key.RightCtrl or Key.LeftShift or Key.RightShift or Key.LeftAlt or Key.RightAlt or Key.LWin or Key.RWin or Key.None or Key.ImeProcessed or Key.DeadCharProcessed) return;
        pVk = (uint)KeyInterop.VirtualKeyFromKey(k); pKind = 0; pMods = ModsNow(); hasPend = true;
    }

    protected override void OnPreviewKeyUp(KeyEventArgs e) {
        if (cap && hasPend && pKind == 0) { e.Handled = true; CommitBind(); return; }
        base.OnPreviewKeyUp(e);
    }

    protected override void OnPreviewMouseDown(MouseButtonEventArgs e) {
        if (cap && !hasPend && (e.ChangedButton == MouseButton.XButton1 || e.ChangedButton == MouseButton.XButton2 || e.ChangedButton == MouseButton.Middle)) {
            pKind = 1; pMods = ModsNow(); hasPend = true; e.Handled = true;
            pVk = e.ChangedButton == MouseButton.Middle ? 4u : e.ChangedButton == MouseButton.XButton1 ? 5u : 6u;
            return;
        }
        // клик в любое другое место отменяет запись, чтобы окно не зависало в ожидании клавиши
        if (cap && !hasPend && e.ChangedButton == MouseButton.Left && !(e.OriginalSource is DependencyObject od && Inside(od, capBtn))) CancelCap();
        if (!cap && wallpaperMoveSurface == null && e.ChangedButton is MouseButton.XButton1 or MouseButton.XButton2 or MouseButton.Middle)
        {
            uint button = e.ChangedButton == MouseButton.Middle ? 4u : e.ChangedButton == MouseButton.XButton1 ? 5u : 6u;
            uint modifiers = ModsNow();
            bool Matches(Bind bind) => bind is { Kind: 1 } && bind.Vk == button && bind.Mods == modifiers;
            if (!(S.BindKind == 1 && S.BindVk == button && S.BindMods == modifiers) &&
                !S.Presets.Any(preset => Matches(preset.B1) || Matches(preset.B2)))
            {
                if (e.ChangedButton == MouseButton.Middle) NavigateToVisit(recentPageIndex);
                else NavigatePageHistory(e.ChangedButton == MouseButton.XButton2);
                e.Handled = true;
                return;
            }
        }
        base.OnPreviewMouseDown(e);
    }

    protected override void OnPreviewMouseUp(MouseButtonEventArgs e) {
        if (cap && hasPend && pKind == 1) { e.Handled = true; CommitBind(); return; }
        base.OnPreviewMouseUp(e);
    }

    void CommitBind() {
        var b = new Bind { Kind = pKind, Vk = pVk, Mods = pMods };
        var done = capDone;
        capT.Stop(); cap = false; hasPend = false; capDone = null;
        bool needHook = pKind == 1 || pVk == 0x14 || pVk == 0x90 || pVk == 0x91;
#if LIGHT
        if (needHook) { Hotkey.Paused = false; Say(L.T("msg.noadv"), true); Refresh(); return; }
#else
        // Нажатие CapsLock/NumLock/ScrollLock при записи переключило их состояние в системе: вернём обратно.
        if (pKind == 0) { FixLock(0x14, Key.CapsLock, bC); FixLock(0x90, Key.NumLock, bN); FixLock(0x91, Key.Scroll, bS); }
#endif
        Hotkey.Paused = false;
        done?.Invoke(b);
        Refresh();
    }

#if !LIGHT
    void FixLock(byte vk, Key k, bool before) {
        if (pVk == vk && Keyboard.IsKeyToggled(k) != before) { N.keybd_event(vk, 0, 0, UIntPtr.Zero); N.keybd_event(vk, 0, 2, UIntPtr.Zero); }
    }
#endif

    // ================= жизненный цикл окна =================
    protected override void OnSourceInitialized(EventArgs e) {
        base.OnSourceInitialized(e);
        var h = new WindowInteropHelper(this).Handle;
        HwndSource.FromHwnd(h)?.AddHook(WndProc);
        Hotkey.Attach(h);
        SyncHotkeys();
    }

    IntPtr WndProc(IntPtr hw, int msg, IntPtr w, IntPtr l, ref bool handled) {
        if (Hotkey.OnMessage(msg, w)) handled = true;
        return IntPtr.Zero;
    }

    protected override void OnClosed(EventArgs e) {
        ReleaseCursorFence(true);
        cursorWatch.Stop();
        Hotkey.Fired -= OnHotkey;
        Hotkey.SetMode(false); Hotkey.SetAll(null);
        displayTimer.Stop();
        saveT.Stop();
        statT.Stop();
        capT.Stop();
        StopMonitoringUi();
        runner.Dispose(); pm.Stop(); E.StopNow(); traffic.Dispose();streamProxy.StopAsync().GetAwaiter().GetResult();S.Save(); Log.Shutdown(); badge?.Close();
        base.OnClosed(e);
    }
}
