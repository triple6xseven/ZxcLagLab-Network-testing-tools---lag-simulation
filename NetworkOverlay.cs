using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shell;
using System.Windows.Threading;

sealed class NetworkOverlay : Window
{
    readonly NetworkOverlayPreferences settings;
    readonly Action save;
    readonly DispatcherTimer update;
    readonly DispatcherTimer idleOpacityTimer;
    readonly TextBlock detail;
    readonly MonitoringChart chart, lossChart;
    readonly StackPanel systemCharts = new();
    readonly Dictionary<MonitorGroups, (StackPanel panel, TextBlock value, MonitoringChart chart)> cards = new();
    readonly WrapPanel commands = new();
    readonly Button effectButton;
    readonly bool english;
    internal Button PositionButton { get; }
    internal Button OpacityButton { get; }
    internal Button ProcessButton { get; }
    internal Slider OpacitySlider { get; }
    readonly TextBlock opacityValue;
    readonly StackPanel opacityPanel, processPanel;
    internal TextBlock ProcessStatus { get; }
    readonly Border frame;
    readonly ScrollViewer scroll;
    Theme activeStyle;
    readonly ScaleTransform scale = new();
    bool ready;
    bool idleOpacityEnabled, dimmed;
    long lastInteraction;
    double idleDelay, normalOpacity = .94;
    const int ExtendedStyle = -20;
    const int Transparent = 0x20, NoActivate = 0x08000000;

    public NetworkOverlay(NetworkOverlayPreferences settings, Action save, Action render, bool english, Action effects, Action stop, Action<Window> chooseProcess)
    {
        this.settings = settings;
        this.save = save;
        this.english = english;
        TextOptions.SetTextFormattingMode(this, TextFormattingMode.Display);
        TextOptions.SetTextRenderingMode(this, TextRenderingMode.Grayscale);
        FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI");
        UseLayoutRounding = true;
        Resources[typeof(Button)] = XamlReader.Parse(
            "<Style xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' TargetType='Button'><Setter Property='Foreground' Value='{DynamicResource Text}'/><Setter Property='Background' Value='{DynamicResource Track}'/><Setter Property='Cursor' Value='Hand'/><Setter Property='Template'><Setter.Value><ControlTemplate TargetType='Button'><Border x:Name='shell' CornerRadius='{DynamicResource OverlayCorner}' Background='{TemplateBinding Background}' BorderBrush='{DynamicResource PanelOutline}' BorderThickness='1' Padding='{TemplateBinding Padding}'><ContentPresenter HorizontalAlignment='Center' VerticalAlignment='Center'/></Border><ControlTemplate.Triggers><Trigger Property='IsMouseOver' Value='True'><Setter TargetName='shell' Property='BorderBrush' Value='{DynamicResource Accent}'/></Trigger><Trigger Property='IsEnabled' Value='False'><Setter TargetName='shell' Property='Opacity' Value='.4'/></Trigger></ControlTemplate.Triggers></ControlTemplate></Setter.Value></Setter></Style>");
        Title = english ? "zxc LagLab · Network overlay" : "zxc LagLab · Сетевой оверлей";
        MinWidth = 290;
        MinHeight = 125;
        ShowInTaskbar = false;
        ShowActivated = false;
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        WindowChrome.SetWindowChrome(this, new WindowChrome { CaptionHeight = 34, ResizeBorderThickness = new Thickness(7), UseAeroCaptionButtons = false, GlassFrameThickness = new Thickness(0) });
        var area = settings.Left.HasValue && settings.Top.HasValue
            ? new Rect(SystemParameters.VirtualScreenLeft, SystemParameters.VirtualScreenTop, SystemParameters.VirtualScreenWidth, SystemParameters.VirtualScreenHeight)
            : SystemParameters.WorkArea;
        var bounds = StudioBounds.Restore(settings.Left ?? double.NaN, settings.Top ?? double.NaN, settings.Width, settings.Height, MinWidth, MinHeight, area);
        WindowStartupLocation = WindowStartupLocation.Manual;
        Left = bounds.Left;
        Top = bounds.Top;
        Width = bounds.Width;
        Height = bounds.Height;

        var content = new DockPanel { Margin = new Thickness(12, 0, 12, 10), ClipToBounds = true };
        var header = new DockPanel { Height = 34 };
        Button HeaderButton(string glyph, string description, Action click)
        {
            var button = new Button { Content = glyph, Width = 27, Height = 23, Padding = new Thickness(0), Margin = new Thickness(3, 0, 0, 0) };
            DescribeButton(button, description);
            button.Click += (_, _) => click();
            WindowChrome.SetIsHitTestVisibleInChrome(button, true);
            DockPanel.SetDock(button, Dock.Right);
            header.Children.Add(button);
            return button;
        }
        HeaderButton("×", english ? "Close overlay" : "Закрыть оверлей", Close);
        PositionButton = HeaderButton("↔", "", () =>
        {
            settings.Locked = !settings.Locked;
            ApplyPreferences(); save();
        });
        OpacityButton = HeaderButton("◐", english ? "Overlay opacity" : "Прозрачность оверлея", () =>
            opacityPanel.Visibility = opacityPanel.Visibility == Visibility.Visible ? Visibility.Collapsed : Visibility.Visible);
        var title = Text(english ? "Network overlay" : "Сетевой оверлей", 12, true);
        title.VerticalAlignment = VerticalAlignment.Center;
        header.Children.Add(title);
        DockPanel.SetDock(header, Dock.Top);
        content.Children.Add(header);
        opacityPanel = new StackPanel { Visibility = Visibility.Collapsed, Margin = new Thickness(0, 2, 0, 7) };
        opacityValue = Text("", 11);
        opacityPanel.Children.Add(opacityValue);
        OpacitySlider = new Slider { Minimum = 25, Maximum = 100, TickFrequency = 1, IsSnapToTickEnabled = true };
        System.Windows.Automation.AutomationProperties.SetName(OpacitySlider, english ? "Overlay opacity" : "Прозрачность оверлея");
        opacityPanel.Children.Add(OpacitySlider);
        OpacitySlider.ValueChanged += (_, e) =>
        {
            if (Math.Abs(e.NewValue / 100 - settings.Opacity) < .005) return;
            settings.Opacity = e.NewValue / 100;
            ApplyPreferences(); save();
        };
        DockPanel.SetDock(opacityPanel, Dock.Top);
        content.Children.Add(opacityPanel);
        var surface = new Grid { LayoutTransform = scale };
        surface.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        surface.RowDefinitions.Add(new RowDefinition());
        surface.RowDefinitions.Add(new RowDefinition { Height = new GridLength(.8, GridUnitType.Star) });
        surface.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        var summary = new StackPanel();
        effectButton = new Button { Margin = new Thickness(0, 0, 5, 5), Padding = new Thickness(8, 4, 8, 4) };
        var stopButton = new Button { Content = english ? "■ Stop all" : "■ Стоп всё", Margin = new Thickness(0, 0, 0, 5), Padding = new Thickness(8, 4, 8, 4) };
        effectButton.Click += (_, _) => { effects(); render(); };
        stopButton.Click += (_, _) => { stop(); render(); };
        commands.Children.Add(effectButton); commands.Children.Add(stopButton); summary.Children.Add(commands);
        detail = Text("", 11);
        detail.Margin = new Thickness(0, 0, 0, 6);
        summary.Children.Add(detail);
        processPanel = new StackPanel { Visibility = Visibility.Collapsed, Margin = new Thickness(0, 4, 0, 8) };
        processPanel.Children.Add(Text(english ? "Process monitoring" : "Наблюдение за процессом", 11, true));
        ProcessStatus = Text("", 11);
        processPanel.Children.Add(ProcessStatus);
        ProcessButton = new Button { Content = english ? "Choose process…" : "Выбрать процесс…", Padding = new Thickness(8, 4, 8, 4),
            Margin = new Thickness(0, 5, 0, 0), HorizontalAlignment = HorizontalAlignment.Left };
        ProcessButton.Click += (_, _) => chooseProcess(this);
        processPanel.Children.Add(ProcessButton);
        summary.Children.Add(processPanel); surface.Children.Add(summary);
        chart = new MonitoringChart { MinHeight = 64 };
        Grid.SetRow(chart, 1);
        surface.Children.Add(chart);
        lossChart = new MonitoringChart { MinHeight = 58, Margin = new Thickness(0, 5, 0, 0) };
        Grid.SetRow(lossChart, 2);
        surface.Children.Add(lossChart);
        Grid.SetRow(systemCharts, 3); surface.Children.Add(systemCharts);
        var scaleHost = new Border { Child = surface };
        scroll = new ScrollViewer { Content = scaleHost, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
        content.Children.Add(scroll);
        frame = new Border { Child = content, CornerRadius = new CornerRadius(10), BorderThickness = new Thickness(1) };
        frame.SetResourceReference(Border.BackgroundProperty, "PopupSurface");
        frame.SetResourceReference(Border.BorderBrushProperty, "PanelOutline");
        Content = frame;
        scroll.SizeChanged += (_, _) => surface.MinHeight = Math.Max(0, scroll.ViewportHeight / Math.Max(.75, scale.ScaleY) - 2);

        update = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(500) };
        update.Tick += (_, _) => render();
        idleOpacityTimer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(125) };
        idleOpacityTimer.Tick += (_, _) => UpdateIdleOpacity(PointerOverOverlay() || IsMouseCaptureWithin, Environment.TickCount64);
        IsVisibleChanged += (_, _) =>
        {
            if (IsVisible) MarkInteraction();
            SyncIdleOpacityTimer();
            if (IsVisible) { update.Start(); render(); }
            else update.Stop();
        };
        SourceInitialized += (_, _) =>
        {
            ready = true;
            ApplyPreferences();
        };
        LocationChanged += (_, _) => StoreBounds();
        SizeChanged += (_, _) => StoreBounds();
        Loaded += (_, _) => StudioBounds.KeepCaptionVisible(this);
        Closed += (_, _) => { update.Stop(); idleOpacityTimer.Stop(); };
        MouseEnter += (_, _) => { if (!settings.ClickThrough) MarkInteraction(); };
        MouseLeave += (_, _) => { if (!settings.ClickThrough) MarkInteraction(); };
        PreviewKeyDown += (_, e) => { MarkInteraction(); if (e.Key == Key.Escape) Close(); };
        ApplyPreferences();
    }

    static void DescribeButton(Button button, string description)
    {
        button.ToolTip = description;
        System.Windows.Automation.AutomationProperties.SetName(button, description);
    }

    TextBlock Text(string value, double size, bool bold = false)
    {
        var text = new TextBlock { Text = value, FontSize = size, TextWrapping = TextWrapping.Wrap, FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal };
        text.SetResourceReference(TextBlock.ForegroundProperty, "Text");
        return text;
    }

    public void ApplyPreferences()
    {
        ApplyStyle();
        double factor = double.IsFinite(settings.Scale) ? Math.Clamp(settings.Scale, .75, 1.6) : 1;
        if (scale.ScaleX != factor) scale.ScaleX = scale.ScaleY = factor;
        normalOpacity = double.IsFinite(settings.Opacity) ? Math.Clamp(settings.Opacity, .25, 1) : .94;
        if (idleOpacityEnabled != settings.AutoDim || idleDelay != settings.IdleSeconds)
        {
            idleOpacityEnabled = settings.AutoDim;
            idleDelay = settings.IdleSeconds;
            lastInteraction = Environment.TickCount64;
            dimmed = false;
        }
        SyncIdleOpacityTimer();
        SetOverlayOpacity(false);
        PositionButton.Content = settings.Locked ? "▣" : "↔";
        DescribeButton(PositionButton, settings.Locked
            ? english ? "Unlock overlay position" : "Разблокировать положение"
            : english ? "Lock overlay position" : "Зафиксировать положение");
        opacityValue.Text = (english ? "Opacity · " : "Непрозрачность · ") + $"{normalOpacity * 100:0}%";
        if (Math.Abs(OpacitySlider.Value - normalOpacity * 100) >= .5)
        {
            // Skip user-change handling when this slider is updated from Settings.
            OpacitySlider.SetCurrentValue(Slider.ValueProperty, Math.Round(normalOpacity * 100));
        }
        Topmost = settings.Topmost;
        ResizeMode = settings.Locked ? ResizeMode.NoResize : ResizeMode.CanResize;
        if (WindowChrome.GetWindowChrome(this) is { } chrome)
        {
            chrome.CaptionHeight = settings.Locked ? 0 : 34;
            chrome.ResizeBorderThickness = new Thickness(settings.Locked ? 0 : 7);
        }
        if (ready)
        {
            var handle = new WindowInteropHelper(this).Handle;
            int style = GetWindowLongW(handle, ExtendedStyle);
            int desired = settings.ClickThrough ? style | Transparent | NoActivate : style & ~(Transparent | NoActivate);
            if (desired != style) SetWindowLongW(handle, ExtendedStyle, desired);
        }
    }

    void SyncIdleOpacityTimer()
    {
        if (IsVisible && idleOpacityEnabled) idleOpacityTimer.Start();
        else idleOpacityTimer.Stop();
    }

    void MarkInteraction() => UpdateIdleOpacity(true, Environment.TickCount64);

    internal void UpdateIdleOpacity(bool interacting, long now)
    {
        if (!idleOpacityEnabled) return;
        if (interacting) lastInteraction = now;
        bool shouldDim = !interacting && now - lastInteraction >= idleDelay * 1000;
        if (dimmed == shouldDim) return;
        dimmed = shouldDim;
        SetOverlayOpacity(dimmed);
    }

    void SetOverlayOpacity(bool animate)
    {
        double target = dimmed ? normalOpacity * settings.IdlePercent / 100 : normalOpacity;
        double current = Opacity;
        BeginAnimation(OpacityProperty, null);
        Opacity = target;
        if (animate && Math.Abs(current - target) > .001)
            BeginAnimation(OpacityProperty, new DoubleAnimation(current, target, TimeSpan.FromMilliseconds(170)) { FillBehavior = FillBehavior.Stop });
    }

    [StructLayout(LayoutKind.Sequential)] struct ScreenPoint { public int X, Y; }
    [StructLayout(LayoutKind.Sequential)] struct ScreenRect { public int Left, Top, Right, Bottom; }
    [DllImport("user32.dll")] static extern bool GetCursorPos(out ScreenPoint point);
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr window, out ScreenRect bounds);

    bool PointerOverOverlay()
    {
        var handle = new WindowInteropHelper(this).Handle;
        return handle != IntPtr.Zero && GetCursorPos(out var p) && GetWindowRect(handle, out var bounds) &&
            p.X >= bounds.Left && p.X < bounds.Right && p.Y >= bounds.Top && p.Y < bounds.Bottom;
    }

    public static readonly string[] Styles = { "Network Studio", "Glass", "Alienwave", "Dark Fantasy", "zxc 2003",
        "Hacker", "Windows XP", "Snow", "Crimson Nocturne", "Vaporwave" };

    public static Theme ResolveStyle(string name) =>
        Theme.All.FirstOrDefault(theme => theme.Name == name && Styles.Contains(name)) ?? Theme.All[0];

    void ApplyStyle()
    {
        var style = ResolveStyle(settings.Style);
        if (ReferenceEquals(activeStyle, style)) return;
        activeStyle = style;
        void SetBrush(string key, string hex)
        {
            var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
            brush.Freeze(); Resources[key] = brush;
        }
        SetBrush("Text", style.Text); SetBrush("Sub", style.Sub);
        SetBrush("Track", style.Track); SetBrush("Accent", style.Accent); SetBrush("Accent2", style.Accent2);
        SetBrush("Bad", style.Dark ? "#FF6B8B" : "#C12652");
        SetBrush("PanelOutline", style.Artwork != null ? style.Accent : style.Sub);
        var surface = new LinearGradientBrush((Color)ColorConverter.ConvertFromString(style.Card), (Color)ColorConverter.ConvertFromString(style.Bg), 65);
        surface.Freeze(); Resources["PopupSurface"] = surface;
        var corner = style.ControlKind switch { 1 => new CornerRadius(3), 3 => new CornerRadius(3, 18, 3, 18),
            4 => new CornerRadius(2), 5 => new CornerRadius(18, 5, 18, 5), _ => new CornerRadius(10) };
        frame.CornerRadius = corner; Resources["OverlayCorner"] = corner;
        chart.InvalidateVisual();
        lossChart.InvalidateVisual();
        foreach (var card in cards.Values) card.chart.InvalidateVisual();
    }

    internal bool PassesClicks
    {
        get
        {
            var handle = new WindowInteropHelper(this).Handle;
            return handle != IntPtr.Zero && (GetWindowLongW(handle, ExtendedStyle) & (Transparent | NoActivate)) == (Transparent | NoActivate);
        }
    }

    void StoreBounds()
    {
        if (!ready || ActualWidth < 1 || ActualHeight < 1) return;
        if (IsVisible) MarkInteraction();
        settings.Left = Left;
        settings.Top = Top;
        settings.Width = Width;
        settings.Height = Height;
        save();
    }

    public void Render(string text, MetricTrace[] traces, MetricTrace loss, string empty)
    {
        if (detail.Text != text) detail.Text = text;
        chart.Visibility = traces == null ? Visibility.Collapsed : Visibility.Visible;
        lossChart.Visibility = loss == null ? Visibility.Collapsed : Visibility.Visible;
        chart.WindowSeconds = SafeWindow(settings.RttWindow);
        lossChart.WindowSeconds = SafeWindow(settings.LossWindow);
        if (traces != null) chart.Update(traces, "ms", empty);
        if (loss != null) lossChart.Update(new[] { loss }, "%", empty, 100);
    }

    static double SafeWindow(double seconds) => double.IsFinite(seconds) ? Math.Clamp(seconds, 10, 120) : 60;

    public void SetControls(string text, bool enabled)
    {
        commands.Visibility = settings.Controls && !settings.ClickThrough ? Visibility.Visible : Visibility.Collapsed;
        effectButton.Content = text;
        effectButton.IsEnabled = enabled;
    }

    public void SetProcessWidget(bool visible, string status)
    {
        processPanel.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
        ProcessButton.Visibility = settings.ClickThrough ? Visibility.Collapsed : Visibility.Visible;
        if (ProcessStatus.Text != status) ProcessStatus.Text = status;
    }

    public MonitoringChart SetMetric(MonitorGroups group, string title, string value, double seconds)
    {
        if (!cards.TryGetValue(group, out var card))
        {
            var panel = new StackPanel { Margin = new Thickness(0, 6, 0, 0) };
            var label = Text(title, 11, true);
            var status = Text("", 10);
            var graph = new MonitoringChart { Height = 78 };
            panel.Children.Add(label); panel.Children.Add(status); panel.Children.Add(graph);
            card = (panel, status, graph);
            cards[group] = card;
            systemCharts.Children.Add(panel);
        }
        card.panel.Visibility = Visibility.Visible;
        if (card.value.Text != value) card.value.Text = value;
        card.chart.WindowSeconds = SafeWindow(seconds);
        return card.chart;
    }

    public bool ChartInView(MonitoringChart graph) => Win.ChartInViewport(graph, scroll);

    public void HideMetric(MonitorGroups group)
    {
        if (cards.TryGetValue(group, out var card)) card.panel.Visibility = Visibility.Collapsed;
    }

    [DllImport("user32.dll")] static extern int GetWindowLongW(IntPtr window, int index);
    [DllImport("user32.dll")] static extern int SetWindowLongW(IntPtr window, int index, int value);
}
