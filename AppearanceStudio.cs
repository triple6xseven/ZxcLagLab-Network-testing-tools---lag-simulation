using System;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

partial class Win
{
    Sld testOpacity; TextBlock testOpacityValue; WrapPanel testMaterials;
    string themeCategory = "all", themeSearch = "";
    WrapPanel themeGallery;
    void CardLook()
    {
        var p = Card(UI("Оформление", "Appearance"));
        p.Children.Add(Tx(S.Theme, 18, true, "Accent2"));
        Actions(p, (UI("Открыть студию оформления →", "Open appearance studio →"), () => { S.Tab = 7; BuildTab(); Dirty(); }));
    }
    void BuildAppearance()
    {
        col.Children.Clear(); themeBtns.Clear();
        var intro = new DockPanel { Margin = new Thickness(0, 0, 0, 14) };
        var search = new TextBox { Width = 210, Margin = new Thickness(10, 0, 0, 0), ToolTip = UI("Найти тему", "Find a theme") }; DockPanel.SetDock(search, Dock.Right); intro.Children.Add(search);
        search.Text = themeSearch; search.TextChanged += (_, _) => { themeSearch = search.Text; FillThemeGallery(); };
        var live = Btn("", () => { S.Bg = !S.Bg; RainApply(); Refresh(); Dirty(); });
        live.MaxWidth = 240; live.Margin = new Thickness(8, 0, 0, 0);
        refresh.Add(() => live.Content = S.Bg ? UI("Живой фон · вкл.", "Live background · on") : UI("Живой фон · выкл.", "Live background · off"));
        DockPanel.SetDock(live, Dock.Right); intro.Children.Add(live);
        intro.Children.Add(Tx(UI("Коллекция тем", "Theme collection"), 18, true)); col.Children.Add(intro);
        string[] cats = { "all", "experimental", "studio", "retro", "dark", "light" };
        col.Children.Add(Chips(new[] { UI("Все", "All"), UI("Экспериментальные", "Experimental"), "Studio", "Retro", UI("Тёмные", "Dark"), UI("Светлые", "Light") }, Math.Max(0, Array.IndexOf(cats, themeCategory)), i => { themeCategory = cats[i]; FillThemeGallery(); }));
        themeGallery = new WrapPanel { Margin = new Thickness(0, 6, 0, 0) };
        col.Children.Add(themeGallery); FillThemeGallery();
        BuildOverlayStyleGallery();
        var material = new StackPanel(); material.Children.Add(Tx(UI("Материал и прозрачность", "Material and transparency"), 17, true));
        material.Children.Add(Tx(UI("Доступно во всех темах. Текст и элементы управления сохраняют свою непрозрачность.", "Available in every theme. Text and controls retain their opacity."), 12, false, "Sub"));
        var materials=Chips(new[] { UI("Сплошной", "Solid"), UI("Матовое стекло", "Frosted glass"), UI("Прозрачный", "Transparent") }, !S.GlassEnabled ? 0 : S.GlassOpacity > 30 ? 1 : 2, i => { S.GlassEnabled = i != 0; if(i==0) S.GlassOpacity=100; if (i == 1) S.GlassOpacity = 55; if (i == 2) S.GlassOpacity = 15; ApplyTransparency(); Refresh(); Dirty(); UpdateAppearancePreview(); }); testMaterials=materials; material.Children.Add(materials); refresh.Add(()=>{int selected=!S.GlassEnabled?0:S.GlassOpacity>30?1:2;for(int j=0;j<materials.Children.Count;j++)if(materials.Children[j] is Button choice){choice.SetResourceReference(Control.BackgroundProperty,j==selected?"Accent":"Track");choice.SetResourceReference(Control.ForegroundProperty,j==selected?"OnAccent":"Text");}});
        var value = testOpacityValue = Tx("", 12, true); material.Children.Add(value);
        var opacity = testOpacity = new Sld(0, 100, S.GlassOpacity); material.Children.Add(opacity);
        void OpacityLabel() => value.Text = UI("Непрозрачность заливки: ", "Surface tint opacity: ") + S.GlassOpacity.ToString("0") + "%";
        OpacityLabel(); refresh.Add(() => { opacity.Put(S.GlassOpacity); OpacityLabel(); });
        opacity.Changed += v => { S.GlassOpacity = v; S.GlassEnabled = true; OpacityLabel(); ApplyTransparency(); Refresh(); Dirty(); };
        material.Children.Add(Tx(UI("0% убирает заливку. Системное размытие действует в обычном окне. При разворачивании и при недоступном DWM фон непрозрачный.", "0% removes the tint. System blur applies to restored windows. The background is opaque when maximized or DWM is unavailable."), 11, false, "Sub"));
        var details = new Flow { MinW = 350, MaxCols = 3, Gap = 12, Anim = false, Margin = new Thickness(0, 7, 0, 0) };
        var backgrounds = new StackPanel(); details.Children.Add(backgrounds);
        var interfaceColumn = new StackPanel(); details.Children.Add(interfaceColumn);
        var motion = new StackPanel(); details.Children.Add(motion);
        col.Children.Add(details);
        backgrounds.Children.Add(WorkspacePanel(material));
        BuildWallpaperOptions(backgrounds);
        var options = new StackPanel(); options.Children.Add(Tx(UI("Анимации и прокрутка", "Animation and scrolling"), 17, true));
        Toggle(options, UI("Тематические кнопки окна", "Themed window controls"), S.CustomCaption, v => { S.CustomCaption=v; ApplyCaptionMode(); Dirty(); });
        Toggle(options, UI("Плавная прокрутка", "Smooth scrolling"), S.SmoothScroll, v => { S.SmoothScroll = v; Dirty(); });
        Toggle(options, UI("Анимации интерфейса", "Interface animations"), S.Fun, v => { S.Fun = v; Fx.Apply(S); UpdBtn(); AbsurdApply(); Fx.Wobble(title,Fx.Fun&&Fx.DoWobble); Dirty(); });
        Toggle(options, UI("Обводка панелей", "Panel outlines"), S.Frames, v => { S.Frames = v; Resources["FrameThickness"] = new Thickness(v ? 1 : 0); Dirty(); });
        options.Children.Add(Tx(UI("Плавность прокрутки, мс", "Scroll settling duration, ms"), 12, false, "Sub")); var duration = new Sld(120, 700, S.ScrollDurationMs); options.Children.Add(duration); duration.Changed += v => { S.ScrollDurationMs = v; Dirty(); };
        FillAnimationOptions(options);
        motion.Children.Add(WorkspacePanel(options));
        var interfaceOptions = new StackPanel();
        interfaceOptions.Children.Add(Tx(UI("Подсказки и раскладка", "Hints and layout"), 17, true));
        FillInterfaceOptions(interfaceOptions);
        interfaceColumn.Children.Add(WorkspacePanel(interfaceOptions));
        BuildTypographyOptions(interfaceColumn);
        var home = new StackPanel();
        FillHomeLayoutOptions(home);
        interfaceColumn.Children.Add(new Expander { Header = UI("Карточки обзора", "Overview cards"), Content = WorkspacePanel(home), Margin = new Thickness(4, 8, 4, 0) });
        Refresh(); sv.ScrollToTop();
    }

    void BuildOverlayStyleGallery()
    {
        var widget = new StackPanel();
        widget.Children.Add(Tx(UI("Стиль виджетов оверлея", "Overlay widget style"), 17, true));
        var tiles = new WrapPanel { Margin = new Thickness(0, 8, 0, 0) };
        foreach (var name in NetworkOverlay.Styles)
        {
            var tile = ThemeTile(NetworkOverlay.ResolveStyle(name), false);
            tile.Click += (_, _) =>
            {
                S.NetworkOverlay.Style = name;
                Paint();
                networkOverlay?.ApplyPreferences();
                RefreshOverlay();
                Dirty();
            };
            tiles.Children.Add(tile);
        }
        void Paint()
        {
            string selected = NetworkOverlay.ResolveStyle(S.NetworkOverlay.Style).Name;
            foreach (Button tile in tiles.Children)
                tile.SetResourceReference(Control.BorderBrushProperty, (string)tile.Tag == selected ? "Text" : "TransparentBrush");
        }
        Paint();
        widget.Children.Add(tiles);
        Actions(widget, (UI("Показать / скрыть оверлей", "Show / hide overlay"), ToggleNetworkOverlay));
        var options = new StackPanel();
        options.Children.Add(Tx(UI("Сбор показателей для оверлея", "Data collection for overlay"), 15, true));
        options.Children.Add(Tx(UI("Чтобы видеть показатели ПК в виджетах, включите сбор и нужные источники. Эти настройки общие с разделом мониторинга.",
            "To see PC metrics in widgets, enable collection and the sources you need. These settings are shared with System Monitor."), 11, false, "Sub"));
        Toggle(options, UI("Мониторинг включён", "Enable system monitoring"), S.Monitoring.Enabled, value =>
        { S.Monitoring.Enabled = value; SyncMonitoring(); SaveUiOptions(); });
        var sources = new WrapPanel();
        foreach (var group in SystemMonitor.Groups)
            Toggle(CompactField(sources, 225), GroupLabel(group), S.Monitoring.Groups.HasFlag(group), value =>
            {
                if (value) S.Monitoring.Groups |= group; else S.Monitoring.Groups &= ~group;
                SyncMonitoring(); SaveUiOptions();
            });
        options.Children.Add(sources);
        var overlayOptions = new StackPanel();
        BuildOverlaySettings(overlayOptions);
        options.Children.Add(overlayOptions);
        widget.Children.Add(overlaySettingsExpander = new Expander { Header = UI("Настройки сетевого оверлея", "Network overlay settings"), Content = options });
        col.Children.Add(WorkspacePanel(widget));
    }
    void FillThemeGallery()
    {
        if (themeGallery == null) return; themeGallery.Children.Clear(); themeBtns.Clear();
        foreach (var theme in Theme.All) {
            bool studio = theme.Name is "Prism Glass" or "Glass" or "Alienwave" or "Alien Command" or "Dark Fantasy" or "Vampire" or "Crimson Nocturne" or "zxc 2003";
            bool retro = theme.Pixel || theme.Name is "Windows XP" or "Windows 7 Aero" or "Windows Vista" or "zxc 2003";
            if (themeCategory == "experimental" && theme.Artwork == null && theme.Name != "zxc" || themeCategory == "studio" && !studio || themeCategory == "retro" && !retro || themeCategory == "dark" && !theme.Dark || themeCategory == "light" && theme.Dark || !theme.Name.Contains(themeSearch, StringComparison.OrdinalIgnoreCase)) continue;
            var b = ThemeTile(theme, true);
            b.Click += (_, _) =>
            {
                if (S.Theme == theme.Name) return;
                S.Theme = theme.Name;
                ApplyTheme(); PaintThemes(); Refresh(); Dirty();
            };
            themeGallery.Children.Add(b); themeBtns.Add(b);
        }
        PaintThemes();
    }
    ControlTemplate themeTileTemplate;
    Button ThemeTile(Theme theme, bool artwork)
    {
        var content = new StackPanel();
        content.Children.Add(artwork && theme.Artwork is string art
            ? new Border { Background = Texture(art), Height = 30 }
            : new ThemeSample { Theme = theme, Height = artwork ? 30 : 24 });
        var name = new TextBlock { Text = theme.Name, FontSize = 11.5, Margin = new Thickness(8, 5, 5, 6), Foreground = new SolidColorBrush(Col(theme.Text)), TextTrimming = TextTrimming.CharacterEllipsis };
        content.Children.Add(name);
        themeTileTemplate ??= (ControlTemplate)System.Windows.Markup.XamlReader.Parse("<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' TargetType='Button'><Border x:Name='face' CornerRadius='8' Background='{TemplateBinding Background}' BorderBrush='{TemplateBinding BorderBrush}' BorderThickness='{TemplateBinding BorderThickness}' ClipToBounds='True'><ContentPresenter/></Border><ControlTemplate.Triggers><Trigger Property='IsMouseOver' Value='True'><Setter TargetName='face' Property='Opacity' Value='0.85'/></Trigger></ControlTemplate.Triggers></ControlTemplate>");
        var tile = new Button { Content = content, Tag = theme.Name, Width = 126, Padding = new Thickness(0), Margin = new Thickness(0, 0, 8, 8),
            Background = new SolidColorBrush(Col(theme.Card)), BorderThickness = new Thickness(2), ToolTip = theme.Name, Cursor = System.Windows.Input.Cursors.Hand, Template = themeTileTemplate };
        System.Windows.Automation.AutomationProperties.SetName(tile, theme.Name);
        return tile;
    }
    void UpdateAppearancePreview()
    {
        SyncWallpaperOptions();
        UpdateShellState();
    }
}

// Vector previews remain crisp at every display scale and need no image decoding
// or shader effects while scrolling the gallery.
class ThemeSample : FrameworkElement
{
    public Theme Theme;
    protected override void OnRender(DrawingContext dc)
    {
        var t = Theme; if (t == null || ActualWidth < 1 || ActualHeight < 1) return;
        Brush B(string h) { var b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(h)); b.Freeze(); return b; }
        double w = ActualWidth, h = ActualHeight; dc.PushClip(new RectangleGeometry(new Rect(0, 0, w, h), 5, 5));
        dc.DrawRectangle(new LinearGradientBrush(((SolidColorBrush)B(t.Bg)).Color, ((SolidColorBrush)B(t.Track)).Color, 35), null, new Rect(0, 0, w, h));
        if (t.Name == "Prism Glass") { dc.DrawEllipse(B("#EEC5DD"), null, new Point(w * .2, h * .1), w * .45, h * .7); dc.DrawEllipse(B("#CCDDF2"), null, new Point(w * .8, h * .9), w * .5, h * .9); }
        dc.DrawRoundedRectangle(B(t.Card), null, new Rect(w * .08, h * .15, w * .84, h * .72), 5, 5);
        for(int row=0;row<4;row++) dc.DrawRoundedRectangle(B(row==0?t.Accent:t.Track),null,new Rect(w*.12,h*(.25+row*.12),w*.16,h*.065),2,2);
        var text = new FormattedText("zxc", CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface("Segoe UI Semibold"), Math.Clamp(h * .12, 8, 18), B(t.Accent), VisualTreeHelper.GetDpi(this).PixelsPerDip); dc.DrawText(text, new Point(w * .34, h * .22));
        dc.DrawRoundedRectangle(B(t.Accent), null, new Rect(w * .69, h * .25, w * .16, h * .1), t.ControlKind is 1 or 3 ? 1 : 4, 4);
        for (int i = 0; i < 3; i++) { dc.DrawRoundedRectangle(B(t.Track), null, new Rect(w * .34, h * (.45 + i * .1), w * .3, h * .04), 1, 1); dc.DrawRoundedRectangle(B(i == 0 ? t.Accent : t.Track), null, new Rect(w * .72, h * (.43 + i * .1), w * .12, h * .065), t.ControlKind == 3 ? 0 : 3, 3); }
        dc.Pop();
    }
}
