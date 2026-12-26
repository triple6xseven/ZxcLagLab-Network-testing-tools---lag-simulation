using System;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shell;
using System.Windows.Threading;

partial class Win
{
    void ApplyTransparency()
    {
        var t = Theme.All.FirstOrDefault(x => x.Name == S.Theme) ?? Theme.All[0];
        byte alpha = S.GlassEnabled ? (byte)(Math.Clamp(S.GlassOpacity, 0, 100) * 2.55) : studioBackdrop.Artwork != null ? (byte)225 : (byte)255;
        var color = Col(t.Card); color.A = alpha; var card = new SolidColorBrush(color); card.Freeze(); Resources["Card"] = card;
        Resources["Sidebar"] = card;
        studioBackdrop.Intensity=S.GlassEnabled?S.GlassOpacity/100:t.Name=="Glass"?.25:1;studioBackdrop.InvalidateVisual();
        var h = new WindowInteropHelper(this).Handle; if (h != IntPtr.Zero) ApplyGlass(h, t);
    }
    Border caption;
    TextBlock captionTitle;
    Grid chromeRoot;
    bool chromeInsetPending;
    void InstallWindowChrome()
    {
        WindowStyle = WindowStyle.None;
        WindowChrome.SetWindowChrome(this, new WindowChrome { CaptionHeight = 36, ResizeBorderThickness = new Thickness(6), CornerRadius = new CornerRadius(0), GlassFrameThickness = new Thickness(0), UseAeroCaptionButtons = false });
        var root = chromeRoot = new Grid { ClipToBounds = true }; root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(36) }); root.RowDefinitions.Add(new RowDefinition());
        caption = new Border(); caption.SetResourceReference(Border.BackgroundProperty, "Card"); var row = new DockPanel { LastChildFill = true }; caption.Child = row;
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center }; DockPanel.SetDock(buttons, Dock.Right); row.Children.Add(buttons);
        void CaptionButton(string text, string name, Action action) { var b = Btn(text, action); b.Width = 44; b.Height = 30; b.Margin = new Thickness(2, 3, 2, 3); b.Padding = new Thickness(0); b.FontSize = 15; WindowChrome.SetIsHitTestVisibleInChrome(b, true); System.Windows.Automation.AutomationProperties.SetName(b, name); buttons.Children.Add(b); captionButtons.Add(b); }
        CaptionButton("—", "Minimize", () => SystemCommands.MinimizeWindow(this)); CaptionButton("□", "Maximize / restore", () => { if (WindowState == WindowState.Maximized) SystemCommands.RestoreWindow(this); else SystemCommands.MaximizeWindow(this); }); CaptionButton("×", "Close", () => Close());
        captionTitle = Tx("zxc LagLab · " + Engine.Version, 12, true); captionTitle.Margin = new Thickness(12, 0, 0, 0); row.Children.Add(captionTitle);
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        var support = Btn("GitHub Support", () => {
            try {
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("https://github.com/sponsors/triple6xseven") { UseShellExecute = true });
            } catch (System.ComponentModel.Win32Exception) { Say("Could not open GitHub Support.", true); }
        });
        support.HorizontalAlignment = HorizontalAlignment.Right;
        support.Margin = new Thickness(8, 0, 12, 8);
        Grid.SetRow(support, 2);
        Grid.SetRowSpan(studioBackdrop, 3); root.Children.Add(studioBackdrop);
        root.Children.Add(caption); Grid.SetRow(host, 1); root.Children.Add(host); root.Children.Add(support); Content = root;
        ApplyThemeChrome(Theme.All.FirstOrDefault(t => t.Name == S.Theme) ?? Theme.All[0]);
        StateChanged += (_, _) => {
            captionButtons[1].Content = WindowState == WindowState.Maximized ? "❐" : "□";
            RenderOptions.SetBitmapScalingMode(studioBackdrop, WindowState == WindowState.Maximized ? BitmapScalingMode.Linear : BitmapScalingMode.HighQuality);
            if (WindowState != WindowState.Minimized) ApplyTransparency();
            ScheduleChromeInsets();
        };
        SizeChanged += (_, _) => ScheduleChromeInsets();
        LocationChanged += (_, _) => ScheduleChromeInsets();
        Loaded += (_, _) => ScheduleChromeInsets();
        PreviewKeyDown += (_, e) => { if (e.Key == Key.Escape && Keyboard.Modifiers == (ModifierKeys.Control | ModifierKeys.Shift)) { StopScenario(true); e.Handled = true; } };
    }

    [StructLayout(LayoutKind.Sequential)] struct ChromePoint { public int X, Y; }
    [StructLayout(LayoutKind.Sequential)] struct ChromeRect { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)] struct ChromeMonitor
    {
        public int Size;
        public ChromeRect Bounds, Work;
        public int Flags;
    }
    [DllImport("user32.dll")] static extern bool GetClientRect(IntPtr window, out ChromeRect bounds);
    [DllImport("user32.dll")] static extern bool ClientToScreen(IntPtr window, ref ChromePoint point);
    [DllImport("user32.dll")] static extern IntPtr MonitorFromWindow(IntPtr window, int flags);
    [DllImport("user32.dll", EntryPoint = "GetMonitorInfoW")] static extern bool GetChromeMonitorInfo(IntPtr monitor, ref ChromeMonitor info);

    void ScheduleChromeInsets()
    {
        if (chromeInsetPending) return;
        chromeInsetPending = true;
        Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() =>
        {
            chromeInsetPending = false;
            var inset = S.CustomCaption ? MaximizedContentInsets(this) : new Thickness(0);
            if (chromeRoot.Margin != inset) chromeRoot.Margin = inset;
        }));
    }

    static Thickness MaximizedContentInsets(Window window)
    {
        if (window.WindowState != WindowState.Maximized) return new Thickness(0);
        var handle = new WindowInteropHelper(window).Handle;
        var origin = new ChromePoint();
        var monitor = new ChromeMonitor { Size = Marshal.SizeOf<ChromeMonitor>() };
        if (handle == IntPtr.Zero || !GetClientRect(handle, out var client) || !ClientToScreen(handle, ref origin) ||
            !GetChromeMonitorInfo(MonitorFromWindow(handle, 2), ref monitor)) return new Thickness(0);
        var dpi = VisualTreeHelper.GetDpi(window);
        var work = monitor.Work;
        return new Thickness(Math.Max(0, work.Left - origin.X) / dpi.DpiScaleX,
            Math.Max(0, work.Top - origin.Y) / dpi.DpiScaleY,
            Math.Max(0, origin.X + client.Right - work.Right) / dpi.DpiScaleX,
            Math.Max(0, origin.Y + client.Bottom - work.Bottom) / dpi.DpiScaleY);
    }
    IntPtr backdropWindow;
    int backdropType;
    bool backdropAvailable;

    void ApplyGlass(IntPtr hwnd, Theme theme)
    {
        // The maximized HWND can extend beyond its client area. Do not draw
        // a full-window DWM glass sheet into that margin beside the taskbar.
        bool glass = S.GlassEnabled && WindowState == WindowState.Normal && !SystemParameters.HighContrast && RenderCapability.Tier > 0;
        int type = glass ? N.DWMSBT_TRANSIENTWINDOW : N.DWMSBT_NONE;
        if (hwnd != backdropWindow || type != backdropType)
        {
            backdropWindow = hwnd; backdropType = type;
            backdropAvailable = OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22621) && N.DwmSetWindowAttribute(hwnd, N.DWMWA_SYSTEMBACKDROP_TYPE, ref type, 4) == 0;
            N.ExtendFrame(hwnd, glass && backdropAvailable);
            if (glass && !backdropAvailable) Log.I("System backdrop unavailable; opaque Aero fallback enabled");
        }
        bool wallpaper = studioBackdrop.Artwork != null;
        if (glass && backdropAvailable)
        {
            Background = Brushes.Transparent; var source = HwndSource.FromHwnd(hwnd); if (source?.CompositionTarget != null) source.CompositionTarget.BackgroundColor = Colors.Transparent;
            var tint = Col(theme.Bg); tint.A = (byte)(Math.Clamp(S.GlassOpacity, 0, 100) * 2.55);
            Background = new SolidColorBrush(tint); host.Background = Brushes.Transparent;
            if (caption != null) { var color = Col(theme.Card); color.A = wallpaper ? (byte)80 : tint.A; caption.Background = new SolidColorBrush(color); }
        }
        else
        {
            Background = (Brush)Resources["Bg"]; host.Background = Brushes.Transparent;
            var source = HwndSource.FromHwnd(hwnd);
            if (source?.CompositionTarget != null) source.CompositionTarget.BackgroundColor = Col(theme.Bg);
            if (caption != null) {
                var shade = Col(theme.Bg); shade.A = 85;
                caption.Background = wallpaper ? new SolidColorBrush(shade) :
                    theme.ControlKind == 1 ? Gradient("#2188F1","#0754C2") : theme.ControlKind == 2 ? Gradient(theme.Track,theme.Card) : (Brush)Resources["Card"];
            }
        }
    }
}
