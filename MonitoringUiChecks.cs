using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

partial class Win
{
    internal void CheckMonitoringUi(string output)
    {
        monitorProcessId = Environment.ProcessId;
        S.Monitoring.Groups |= MonitorGroups.Temperature;
        S.NetworkOverlay.Target = "127.0.0.1";
        S.NetworkOverlay.Ping = true;
        Show();
        Require(!driverConsentSwitch.On && !E.AllowDriverLoad, "fresh settings require explicit WinDivert consent");
        SetDriverLoadConsent(true);
        Require(Settings.Load().AllowWinDivertLoad && E.AllowDriverLoad, "enabling WinDivert loading saves permission immediately");
        string chosenLanguage = null;
        var welcome = CreateLanguageDialog(code => chosenLanguage = code);
        welcome.ShowActivated = false;
        welcome.Show();
        welcome.UpdateLayout();
        var welcomeContent = (Border)welcome.Content;
        var languageGrid = (System.Windows.Controls.Primitives.UniformGrid)((StackPanel)welcomeContent.Child).Children[^1];
        Require(languageGrid.Children.Count == 4 && languageGrid.Columns == 2 &&
            languageGrid.Children.OfType<System.Windows.Controls.Button>().All(b => b.ActualHeight >= 66 &&
                b.TranslatePoint(new Point(), welcomeContent).Y + b.ActualHeight <= welcomeContent.ActualHeight),
            "welcome dialog fits all four language choices");
        SaveRender(welcomeContent, output, "welcome", 96);
        ((System.Windows.Controls.Button)languageGrid.Children[3]).RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
        Require(chosenLanguage == "roflan" && !welcome.IsVisible, "welcome language selection applies and closes the dialog");
        Require(S.OverlayBind is { Vk: 0x76, Mods: 0 }, "overlay shortcut defaults to F7");
        Require(Owner(S.OverlayBind, null, false) == "Network overlay", "overlay shortcut participates in conflict checks");
        OnHotkey(OverlayHotkeyTag, true);
        Require(WaitFor(() => networkOverlay != null), "overlay shortcut opens the widget window");
        Require(sidebarOverlayButton.Background == Brushes.Transparent && sidebarOverlaySettings.Background == Brushes.Transparent &&
            navigation.Single(n => n.tab == 7).button.Background is SolidColorBrush { Color.A: 0 },
            "opening overlay leaves the sidebar shortcuts and inactive Appearance unhighlighted");
        OnHotkey(OverlayHotkeyTag, false);
        OnHotkey(OverlayHotkeyTag, true);
        Require(WaitFor(() => networkOverlay == null), "the next shortcut press hides the widget window");
        S.OverlayBind = new Bind { Vk = 0x78, Mods = 6 };
        S.Save();
        Require(Settings.Load().OverlayBind.Same(S.OverlayBind), "custom overlay shortcut survives settings reload");
        recentPageButton.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
        Require(recentPageHint.Visibility == Visibility.Visible && recentPageHint.Text.Contains("⇄"),
            "first click on the recent-page button shows an inline hint");
        CheckWallpaperAndCaption(output);
        CheckTypography(output);
        S.GlassEnabled = true;
        S.GlassOpacity = 15;
        WindowState = WindowState.Normal;
        ApplyTransparency();
        int restoredBackdrop = backdropType;
        WindowState = WindowState.Maximized;
        Require(WaitFor(() => backdropType == N.DWMSBT_NONE) && S.GlassEnabled && S.GlassOpacity == 15,
            "maximized window disables DWM backdrop and preserves opacity preference");
        Require(WaitFor(() =>
        {
            var handle = new System.Windows.Interop.WindowInteropHelper(this).Handle;
            var monitor = new ChromeMonitor { Size = System.Runtime.InteropServices.Marshal.SizeOf<ChromeMonitor>() };
            if (!GetChromeMonitorInfo(MonitorFromWindow(handle, 2), ref monitor)) return false;
            var bottom = chromeRoot.PointToScreen(new Point(chromeRoot.ActualWidth, chromeRoot.ActualHeight));
            var top = chromeRoot.PointToScreen(new Point());
            return bottom.Y <= monitor.Work.Bottom + 2 && bottom.X <= monitor.Work.Right + 2 &&
                top.Y >= monitor.Work.Top - 2 && top.X >= monitor.Work.Left - 2;
        }), "maximized workspace stays inside the monitor work area");
        Require(RenderOptions.GetBitmapScalingMode(studioBackdrop) == BitmapScalingMode.Linear,
            "maximized wallpaper uses the lighter scaling mode");
        var testBadge = new Badge();
        testBadge.Set(false, 1, null);
        Require(testBadge.Top >= SystemParameters.WorkArea.Top + caption.ActualHeight + 8,
            "upper badge leaves the title bar clear");
        WindowState = WindowState.Normal;
        Require(WaitFor(() => backdropType == restoredBackdrop), "restored window reapplies the selected backdrop");
        Require(WaitFor(() => chromeRoot.Margin == new Thickness(0)), "restored window clears maximized content insets");
        Require(RenderOptions.GetBitmapScalingMode(studioBackdrop) == BitmapScalingMode.HighQuality,
            "restored window reapplies high-quality wallpaper scaling");
        S.GlassEnabled = false; ApplyTransparency();
        Require(WaitFor(() => machineMonitor.Get(MonitorGroups.Cpu).State == MonitorState.Available), "CPU samples on visible monitor");
        Require(machineMonitor.Get(MonitorGroups.Ram).MemoryTotalBytes > 0, "physical RAM sampled");
        Require(WaitFor(() => machineMonitor.Get(MonitorGroups.Process).MemoryUsedBytes > 0), "selected process sampled");
        ToggleNetworkOverlay();
        Require(WaitFor(() => overlayProbe.Read().Samples.Any(s => s.Status == "Success")), "real local ICMP RTT");
        Require(NetworkOverlay.Styles.Distinct().Count() == 10 && NetworkOverlay.Styles.All(name => NetworkOverlay.ResolveStyle(name).Name == name), "ten overlay styles resolve");
        S.NetworkOverlay.Style = "zxc 2003";
        networkOverlay.ApplyPreferences();
        var widgetAccent = networkOverlay.Resources["Accent"];
        S.Theme = "Snow"; ApplyTheme();
        Require(ReferenceEquals(widgetAccent, networkOverlay.Resources["Accent"]) &&
            !Equals(((SolidColorBrush)Resources["Accent"]).Color, ((SolidColorBrush)widgetAccent).Color), "overlay style stays independent of main theme");
        S.NetworkOverlay.ClickThrough = true;
        S.NetworkOverlay.Locked = true;
        networkOverlay.ApplyPreferences();
        Require(networkOverlay.PassesClicks && networkOverlay.ResizeMode == ResizeMode.NoResize, "native click-through and resize lock");
        S.NetworkOverlay.ClickThrough = false;
        S.NetworkOverlay.Locked = false;
        networkOverlay.ApplyPreferences();
        Require(!networkOverlay.PassesClicks && networkOverlay.ResizeMode == ResizeMode.CanResize, "native click-through recovery");
        Require(overlaySettingsExpander == null, "System Monitor does not duplicate overlay settings");
        sidebarOverlaySettings.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
        Require(S.Tab == 7 && overlaySettingsExpander.IsExpanded, "sidebar opens expanded overlay settings in Appearance");
        Require(overlayTargets.Items.Count > 0 && overlayTargets.Items.Cast<string>().All(x => !string.IsNullOrWhiteSpace(x)) &&
            overlayTargets.Items.Cast<string>().Any(x => x.Contains("1.1.1.1")), "overlay target dropdown has visible labels and addresses");
        CheckOverlayControls();
        OpenGuidePage(13);
        RefreshOverlay();
        SaveRender((FrameworkElement)networkOverlay.Content, output, "overlay", 144);
        ToggleNetworkOverlay();
        Require(!S.NetworkOverlay.WasOpen, "explicit overlay close clears startup restore flag");
        Require(machineMonitor.Get(MonitorGroups.Network).State != MonitorState.Disabled, "closing overlay preserves main-page acquisition");
        Require(overlayProbe.Read().Target == "", "closing overlay detaches ICMP");
        S.Monitoring.Enabled = false;
        SyncMonitoring();
        Require(SystemMonitor.Groups.All(g => machineMonitor.Get(g).State == MonitorState.Disabled), "master switch disables every metric");
        S.Monitoring.Enabled = true;
        SyncMonitoring();
        Require(WaitFor(() => machineMonitor.Get(MonitorGroups.Cpu).State == MonitorState.Available), "master switch restarts acquisition");
        foreach (var layout in new[] { (width: 980, height: 680, dpi: 96, lang: "ru", theme: "Network Studio"),
            (width: 1450, height: 850, dpi: 144, lang: "en", theme: "Prism Glass"),
            (width: 1100, height: 745, dpi: 192, lang: "zxc", theme: "Alienwave") })
        {
            S.Lang = layout.lang;
            L.Set(S.Lang);
            S.Theme = layout.theme;
            ApplyTheme();
            Width = layout.width;
            Height = layout.height;
            Build();
            UpdateLayout();
            RefreshMonitorCards();
            Require(pageTitle.Text == MachinePageName, "localization in navigation title");
            SaveRender((FrameworkElement)Content, output, $"monitor-{layout.lang}-{layout.width}", layout.dpi);
        }
        S.Tab = 0;
        BuildTab();
        Require(SystemMonitor.Groups.All(g => machineMonitor.Get(g).State == MonitorState.Disabled), "unvisited page releases metric demand");
        ToggleNetworkOverlay();
        Require(machineMonitor.Get(MonitorGroups.Network).State != MonitorState.Disabled &&
            machineMonitor.Get(MonitorGroups.Cpu).State == MonitorState.Disabled, "overlay requests only its enabled shared groups");
        S.NetworkOverlay.Graphs = MonitorGroups.Cpu;
        SyncMonitoring();
        Require(WaitFor(() => machineMonitor.Get(MonitorGroups.Cpu).State == MonitorState.Available), "overlay CPU widget enables the shared source");
        Require(S.NetworkOverlay.WasOpen, "an open overlay records its startup restore state");
        ToggleNetworkOverlay();
        Require(machineMonitor.Get(MonitorGroups.Network).State == MonitorState.Disabled, "last consumer releases network source");
        CheckMouseNavigation();
        CheckTrafficSorting();
        CheckRetainedRain();
        S.NetworkOverlay.Ping = false;
        sidebarOverlayButton.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
        Require(networkOverlay != null && S.NetworkOverlay.WasOpen, "sidebar opens the overlay and updates visibility");
        S.NetworkOverlay.Process = true;
        S.NetworkOverlay.Graphs = MonitorGroups.Cpu;
        S.NetworkOverlay.AutoDim = true;
        S.NetworkOverlay.AutoDimSeconds = 2.5;
        S.NetworkOverlay.AutoDimPercent = 35;
        networkOverlay.Left = SystemParameters.WorkArea.Left + 48;
        networkOverlay.Top = SystemParameters.WorkArea.Top + 64;
    }

    internal void CheckRestoredOverlay()
    {
        Show();
        Require(driverConsentSwitch.On && E.AllowDriverLoad, "restart restores WinDivert consent in the sidebar and engine");
        SetDriverLoadConsent(false);
        Require(!Settings.Load().AllowWinDivertLoad && !E.AllowDriverLoad, "revoking WinDivert loading saves permission immediately");
        Require(WaitFor(() => networkOverlay != null) && S.NetworkOverlay.Process && S.NetworkOverlay.Graphs == MonitorGroups.Cpu &&
            Math.Abs(networkOverlay.Left - (SystemParameters.WorkArea.Left + 48)) < 2 &&
            Math.Abs(networkOverlay.Top - (SystemParameters.WorkArea.Top + 64)) < 2,
            "restart restores overlay visibility, widgets and position");
        Require(S.NetworkOverlay.AutoDim && S.NetworkOverlay.IdleSeconds == 2.5 && S.NetworkOverlay.IdlePercent == 35,
            "restart restores idle opacity preferences");
        sidebarOverlayButton.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
        Require(networkOverlay == null && WaitFor(() => !Settings.Load().NetworkOverlay.WasOpen), "sidebar hides overlay and persists the off state");
    }

    void CheckOverlayControls()
    {
        var overlay = networkOverlay;
        void Click(System.Windows.Controls.Button button) => button.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
        var point = new Point(overlay.Left, overlay.Top);
        Click(overlay.PositionButton);
        Require(S.NetworkOverlay.Locked && overlay.ResizeMode == ResizeMode.NoResize &&
            System.Windows.Shell.WindowChrome.GetWindowChrome(overlay).CaptionHeight == 0, "overlay locks from its own toolbar");
        Click(overlay.PositionButton);
        Require(!S.NetworkOverlay.Locked && overlay.ResizeMode == ResizeMode.CanResize &&
            System.Windows.Shell.WindowChrome.GetWindowChrome(overlay).CaptionHeight > 0 && point == new Point(overlay.Left, overlay.Top),
            "overlay unlocks in place and restores caption dragging");
        Click(overlay.OpacityButton);
        double oldOpacity = S.NetworkOverlay.Opacity;
        overlay.OpacitySlider.Value = 62;
        Require(Math.Abs(overlay.Opacity - .62) < .001 && overlayOpacitySlider.Val == 62, "overlay opacity changes live and syncs with settings");
        overlay.OpacitySlider.Value = oldOpacity * 100;
        Click(overlay.OpacityButton);

        var prefs = S.NetworkOverlay;
        prefs.AutoDim = true; prefs.AutoDimSeconds = 1.5; prefs.AutoDimPercent = 40;
        overlay.ApplyPreferences();
        long now = Environment.TickCount64;
        double TargetOpacity() => (double)overlay.GetAnimationBaseValue(OpacityProperty);
        overlay.UpdateIdleOpacity(true, now);
        overlay.UpdateIdleOpacity(false, now + 1499);
        Require(Math.Abs(TargetOpacity() - oldOpacity) < .001, "overlay stays at normal opacity until configured delay");
        overlay.UpdateIdleOpacity(false, now + 1500);
        Require(Math.Abs(TargetOpacity() - oldOpacity * .4) < .001 && Math.Abs(overlay.OpacitySlider.Value / 100 - oldOpacity) < .001,
            $"idle fade uses relative opacity and leaves manual setting intact (target {TargetOpacity():0.000}, manual {overlay.OpacitySlider.Value}, expected {oldOpacity * .4:0.000})");
        overlay.UpdateIdleOpacity(true, now + 1501);
        Require(Math.Abs(overlay.Opacity - oldOpacity) < .001, "hover immediately restores normal opacity");
        overlay.UpdateIdleOpacity(false, now + 3001);
        prefs.AutoDim = false;
        overlay.ApplyPreferences();
        overlay.UpdateIdleOpacity(false, now + 5000);
        Require(Math.Abs(overlay.Opacity - oldOpacity) < .001, "disabling idle fade restores normal opacity");

        S.NetworkOverlay.Process = true;
        SetMonitorProcess(Environment.ProcessId);
        Require(WaitFor(() => machineMonitor.Get(MonitorGroups.Process).State == MonitorState.Available), "process widget requests CPU and memory sampling");
        RefreshOverlay();
        Require(overlay.ProcessButton.IsVisible && overlay.ProcessStatus.Text.Contains($"PID {Environment.ProcessId}") &&
            overlay.ProcessStatus.Text.Contains("CPU"), "process widget shows selected PID and real CPU values");
        bool pickerOpened = false;
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(20) };
        timer.Tick += (_, _) =>
        {
            var dialog = overlay.OwnedWindows.OfType<Window>().FirstOrDefault(window => window.IsVisible);
            if (dialog == null) return;
            pickerOpened = true;
            timer.Stop();
            dialog.Close();
        };
        timer.Start();
        try
        {
            Click(overlay.ProcessButton);
            Require(WaitFor(() => pickerOpened), "process picker opens directly from the overlay");
        }
        finally { timer.Stop(); }

        S.Monitoring.Enabled = false; SyncMonitoring();
        Require(overlay.ProcessStatus.Text.Contains(MachinePageName), "disabled widget explains where to enable system monitoring");
        S.Monitoring.Enabled = true;
        var groups = S.Monitoring.Groups;
        S.Monitoring.Groups &= ~MonitorGroups.Process; SyncMonitoring();
        Require(overlay.ProcessStatus.Text.Contains(GroupLabel(MonitorGroups.Process)) && overlay.ProcessStatus.Text.Contains(MachinePageName),
            "disabled process group explains its own switch");
        S.Monitoring.Groups = groups;
        S.NetworkOverlay.Process = false;
        SyncMonitoring();
    }

    void CheckRetainedRain()
    {
        S.Tab = 7; BuildTab();
        S.Bg = true;
        S.Theme = "Hacker"; ApplyTheme(); UpdateLayout();
        var sheet = (System.Windows.Shapes.Rectangle)hackerRain.Children[0];
        var motion = (TranslateTransform)sheet.RenderTransform;
        var tile = sheet.Fill;
        Require(hackerRain.IsVisible && VisualTreeHelper.GetChildrenCount(rain) == 0 &&
            tile is ImageBrush { IsFrozen: true }, "Hacker uses one tiled surface and bypasses legacy rain");
        double before = motion.Y, initialWidth = Width;
        Width += 140;
        sv.ScrollToVerticalOffset(100);
        UpdateLayout();
        Require(WaitFor(() => motion.Y != before) && ReferenceEquals(tile, sheet.Fill),
            "Hacker animation advances across scrolling and resize with the same tile");
        Width = initialWidth;
        S.Theme = "zxc"; ApplyTheme(); UpdateLayout();
        Require(!hackerRain.IsVisible && studioBackdrop.ZxcLights && VisualTreeHelper.GetChildrenCount(rain) > 0,
            "zxc shows colored lighting and rain and stops Hacker animation");
        S.Bg = false; RainApply();
    }

    void CheckTrafficSorting()
    {
        S.Tab = 9; BuildTab();
        Require(WaitFor(() => traffic.Snapshot().Length > 0), "Windows endpoint rows ready for sorting");
        UpdateTrafficTables(true); UpdateLayout();
        var column = connectionTable.Columns[0];
        System.Windows.Controls.Primitives.DataGridColumnHeader FindHeader(DependencyObject visual)
        {
            if (visual is System.Windows.Controls.Primitives.DataGridColumnHeader header && header.Column == column) return header;
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(visual); i++)
                if (FindHeader(VisualTreeHelper.GetChild(visual, i)) is { } result) return result;
            return null;
        }
        var header = FindHeader(connectionTable);
        Require(header != null, "connection column header rendered");
        var click = header.GetType().GetMethod("OnClick", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
        Require(click != null, "column offers a click handler");
        click.Invoke(header, null);
        Require(WaitFor(() => TrafficLayout.Sorting.GetValueOrDefault("connections")?.FirstOrDefault() is { Descending: false }),
            "ascending table sort saved from column click");
        click.Invoke(header, null);
        Require(WaitFor(() => TrafficLayout.Sorting.GetValueOrDefault("connections")?.FirstOrDefault() is { Descending: true }),
            "descending table sort saved from column click");
        UpdateLayout();
        Require(header.Template.FindName("direction", header) is System.Windows.Controls.TextBlock { Text: "↓", Visibility: Visibility.Visible },
            "descending sort arrow appears next to header");
        S.Tab = 7; BuildTab();
        S.Tab = 9; BuildTab();
        Require(connectionTable.Columns[0].SortDirection == System.ComponentModel.ListSortDirection.Descending,
            "sort direction restored on returning to Connections");
        S.Save();
        Require(Settings.Load().TrafficLayout.Sorting.GetValueOrDefault("connections")?.FirstOrDefault() is { Descending: true },
            "sort direction survives a settings reload");
    }

    void CheckMouseNavigation()
    {
        void Visit(int page) { S.Tab = page; BuildTab(); }
        void Click(System.Windows.Input.MouseButton button) => RaiseEvent(new System.Windows.Input.MouseButtonEventArgs(
            System.Windows.Input.Mouse.PrimaryDevice, Environment.TickCount, button) { RoutedEvent = PreviewMouseDownEvent });
        Visit(7); Visit(9);
        Click(System.Windows.Input.MouseButton.XButton1);
        Require(S.Tab == 7, "side mouse button goes back one page");
        Click(System.Windows.Input.MouseButton.XButton2);
        Require(S.Tab == 9, "side mouse button goes forward one page");
        int visits = visitedPages.Count;
        Click(System.Windows.Input.MouseButton.Middle);
        Require(S.Tab == 7, "middle click jumps straight to the previously viewed page");
        Click(System.Windows.Input.MouseButton.Middle);
        Require(S.Tab == 9 && visitedPages.Count == visits, "middle click toggles the same pair without adding history entries");
        Click(System.Windows.Input.MouseButton.XButton1);
        Visit(3);
        Click(System.Windows.Input.MouseButton.XButton2);
        Require(S.Tab == 3, "a new page clears forward navigation");
        S.BindVk = 5; S.BindKind = 1; S.BindMods = 0;
        Click(System.Windows.Input.MouseButton.XButton1);
        Require(S.Tab == 3, "existing side-button hotkey has priority");
        S.BindVk = 0;
    }

    void CheckWallpaperAndCaption(string output)
    {
        S.Theme = "Alienwave";
        ApplyTheme();
        UpdateLayout();
        var maximize = captionButtons[1];
        maximize.ApplyTemplate();
        var hit = maximize.InputHitTest(new Point(2, 10)) as DependencyObject;
        Require(hit != null && (hit == maximize || maximize.IsAncestorOf(hit)),
            "Alienwave maximize button includes its outer hit area");
        maximize.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
        Require(WaitFor(() => WindowState == WindowState.Maximized), "Alienwave maximize command");
        maximize.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
        Require(WaitFor(() => WindowState == WindowState.Normal), "Alienwave restore command");
        var builtIn = (ImageBrush)studioBackdrop.Artwork;
        Require(builtIn.ImageSource is BitmapSource { PixelWidth: > 768 } &&
            System.Windows.Controls.Grid.GetRowSpan(studioBackdrop) == 2 && caption.Background is SolidColorBrush,
            "full-resolution theme wallpaper spans caption and workspace");

        string file = Path.Combine(AppContext.BaseDirectory, "assets", "dark-forged.png");
        var load = ReadWallpaper(file, save: true);
        Require(WaitFor(() => load.IsCompleted) && customWallpaper?.IsFrozen == true && S.WallpaperPath == file,
            "custom image decodes off the UI thread and persists its path");
        foreach (var placement in Enum.GetValues<WallpaperMode>())
        {
            S.WallpaperPlacement = placement;
            RefreshWallpaper();
            var brush = (ImageBrush)studioBackdrop.Artwork;
            Require(ReferenceEquals(brush.ImageSource, customWallpaper) && placement switch {
                WallpaperMode.Center => brush.Stretch == Stretch.None && brush.TileMode == TileMode.None,
                WallpaperMode.Tile => brush.TileMode == TileMode.Tile && brush.ViewportUnits == BrushMappingMode.Absolute,
                _ => brush.Stretch == Stretch.Fill && brush.TileMode == TileMode.None
            }, $"custom wallpaper {placement}");
        }
        S.WallpaperX = 67; S.WallpaperY = -41;
        RefreshWallpaper();
        Require(((ImageBrush)studioBackdrop.Artwork).Transform is TranslateTransform { X: 67, Y: -41 },
            "custom wallpaper saved offset applies to the brush");
        EditWallpaperPosition();
        Require(wallpaperMoveSurface?.Parent == host, "custom wallpaper can enter drag mode");
        wallpaperMoveSurface.RaiseEvent(new System.Windows.Input.MouseWheelEventArgs(System.Windows.Input.Mouse.PrimaryDevice,
            Environment.TickCount, -120) { RoutedEvent = PreviewMouseWheelEvent });
        Require(wallpaperPreview.Zoom < 1, "wheel zoom works on the custom wallpaper");
        wallpaperMoveSurface.RaiseEvent(new System.Windows.Input.KeyEventArgs(System.Windows.Input.Keyboard.PrimaryDevice,
            PresentationSource.FromVisual(this), Environment.TickCount, System.Windows.Input.Key.Escape) { RoutedEvent = PreviewKeyDownEvent });
        Require(wallpaperMoveSurface == null && S.WallpaperX == 67 && S.WallpaperY == -41, "cancel wallpaper editing preserves saved offsets");
        string originalTheme = S.Theme;
        S.Theme = "zxc"; ApplyTheme();
        Require(studioBackdrop.Artwork is ImageBrush custom && ReferenceEquals(custom.ImageSource, customWallpaper) &&
            custom.Transform is TranslateTransform { X: 67, Y: -41 }, "custom wallpaper and position survive a theme switch");
        S.Theme = originalTheme; ApplyTheme();
        S.ThemeWallpaperAdjustments[originalTheme] = new WallpaperAdjustment(50, 30, 2, WallpaperMode.Tile);
        RestoreThemeWallpaper();
        Require(studioBackdrop.Artwork is ImageBrush restored && ReferenceEquals(restored.ImageSource, builtIn.ImageSource) &&
            restored.Stretch == Stretch.UniformToFill && restored.Transform.Value.IsIdentity &&
            !S.ThemeWallpaperAdjustments.ContainsKey(originalTheme) && S.WallpaperZoom == 1 && S.WallpaperPath == "", "theme wallpaper restore resets framing and uses the theme default");
        EditWallpaperPosition();
        var editor = wallpaperMoveSurface;
        Require(editor?.Parent == host, "theme wallpaper can enter drag mode");
        editor.RaiseEvent(new System.Windows.Input.MouseWheelEventArgs(System.Windows.Input.Mouse.PrimaryDevice,
            Environment.TickCount, 120) { RoutedEvent = PreviewMouseWheelEvent });
        Require(wallpaperPreview.Zoom > 1, "wheel zoom works on the built-in wallpaper");
        var editorControls = (System.Windows.Controls.StackPanel)editor.Children[1];
        var editorActions = (System.Windows.Controls.WrapPanel)editorControls.Children[1];
        ((System.Windows.Controls.Button)editorActions.Children[0]).RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
        Require(wallpaperMoveSurface == null && S.ThemeWallpaperAdjustments["Alienwave"].Zoom > 1 &&
            ((ImageBrush)studioBackdrop.Artwork).Transform is MatrixTransform, "theme wallpaper adjustment is saved separately");
        S.ThemeWallpaperAdjustments.Remove("Alienwave"); RefreshWallpaper();
        SaveRender((FrameworkElement)Content, output, "alien-shared-wallpaper", 96);
        S.Theme = "Network Studio";
        ApplyTheme();
    }

    void CheckTypography(string output)
    {
        var caption = Tx("LagLab", 13);
        S.TextFont = "Cascadia Code";
        S.TextScale = 1.5;
        ApplyTypography();
        Require(new Typeface(FontFamily, FontStyles.Normal, FontWeights.Normal, FontStretches.Normal)
            .TryGetGlyphTypeface(out var glyph) && glyph.FontUri.ToString().Contains("assets/fonts", StringComparison.OrdinalIgnoreCase)
            && "LagLabОбои".All(character => glyph.CharacterToGlyphMap.ContainsKey(character)),
            "Cascadia Code loads from the packaged font file");
        Require(new Settings().TextFont == "Cascadia Code", "new settings default to Cascadia Code");
        foreach (string family in new[] { "Inter", "PT Serif" })
            Require(new Typeface(InterfaceFont(family), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal)
                .TryGetGlyphTypeface(out var style) && style.FontUri.ToString().Contains("assets/fonts", StringComparison.OrdinalIgnoreCase)
                && "Обои".All(character => style.CharacterToGlyphMap.ContainsKey(character)), $"{family} is bundled with Cyrillic");
        Require(WaitFor(() => caption.FontSize == 19.5) && FontSize == 18, "text scales live without rebuilding controls");
        const string alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789АБВГДЕЁЖЗИЙКЛМНОПРСТУФХЦЧШЩЪЫЬЭЮЯабвгдеёжзийклмнопрстуфхцчшщъыьэюя";
        Require(bundledInterfaceFonts.Length == 54, "font catalog includes 51 added families");
        foreach (string family in bundledInterfaceFonts.Skip(3))
            Require(new Typeface(InterfaceFont(family), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal)
                .TryGetGlyphTypeface(out var bundled) && bundled.FontUri.ToString().Contains("assets/fonts", StringComparison.OrdinalIgnoreCase) &&
                alphabet.All(character => bundled.CharacterToGlyphMap.TryGetValue(character, out ushort index) && index != 0),
                $"{family} loads from the portable folder and covers Russian and English");
        S.SmoothScroll = false;
        sv.ScrollToTop();
        UpdateLayout();
        sv.RaiseEvent(new System.Windows.Input.MouseWheelEventArgs(System.Windows.Input.Mouse.PrimaryDevice, Environment.TickCount, -120)
            { RoutedEvent = PreviewMouseWheelEvent });
        Require(WaitFor(() => sv.VerticalOffset >= Math.Min(96, sv.ScrollableHeight) - .1) && !SmoothWheel.Busy,
            "one wheel notch uses the full immediate scroll step");
        S.SmoothScroll = true;
        S.Theme = "zxc"; ApplyTheme(); UpdateLayout();
        SaveRender((FrameworkElement)Content, output, "overdrive-cascadia-150", 96);
        S.TextScale = 1; S.Tab = 7; ApplyTypography(); BuildTab(); UpdateLayout();
        var pixelTile = themeBtns.Single(tile => (string)tile.Tag == "Pixel Arcade");
        pixelTile.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Require(S.Theme == "Pixel Arcade" && S.TextFont == "Cascadia Code", "switching to Pixel Arcade preserves the selected font");
        themeBtns.Single(tile => (string)tile.Tag == "zxc").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        var typography = new StackPanel();
        BuildTypographyOptions(typography);
        var typographyPanel = (StackPanel)((Border)typography.Children[0]).Child;
        var search = typographyPanel.Children.OfType<TextBox>().Single();
        var matches = typographyPanel.Children.OfType<ScrollViewer>().Single();
        search.Text = "zxc";
        var match = ((StackPanel)matches.Content).Children.OfType<Button>().Single();
        Require(matches.Visibility == Visibility.Visible && Equals(match.Content, "Fira Mono") && S.TextFont == "Cascadia Code",
            "zxc search visibly returns Fira Mono without changing the current font");
        match.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Require(S.TextFont == "Fira Mono", "clicking the visible search result applies the font");
        search.Text = "";
        var picker = typographyPanel.Children.OfType<ComboBox>().Single();
        var appliedFamily = FontFamily;
        for (int i = 0; i < picker.Items.Count; i++) picker.SelectedIndex = i;
        Require(ReferenceEquals(FontFamily, appliedFamily), "rapid font navigation skips intermediate window layouts");
        Require(WaitFor(() => S.TextFont == "Yeseva One") && !ReferenceEquals(FontFamily, appliedFamily),
            "last font in a rapid pass applies to the whole window automatically");
        S.TextFont = "Cascadia Code"; ApplyTypography();
        var intro = (System.Windows.Controls.DockPanel)col.Children[0];
        var live = intro.Children.OfType<System.Windows.Controls.Button>().Single();
        Require(live.ActualHeight is > 0 and <= 64 && live.ActualWidth <= 240, "Overdrive live-background button measures to normal size");
        Require(((System.Windows.Controls.WrapPanel)col.Children[1]).ActualHeight < 90, "Overdrive category chips fit in a compact row");
        SaveRender((FrameworkElement)Content, output, "overdrive-appearance", 96);
        var overlayStyles = (System.Windows.Controls.StackPanel)((System.Windows.Controls.Border)col.Children[3]).Child;
        var styleTiles = overlayStyles.Children.OfType<System.Windows.Controls.WrapPanel>().First();
        Require(styleTiles.Children.Count == NetworkOverlay.Styles.Length, "all overlay styles are visible as tiles");
        var nextStyle = styleTiles.Children.OfType<System.Windows.Controls.Button>().Single(tile => (string)tile.Tag == "Hacker");
        nextStyle.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
        Require(S.NetworkOverlay.Style == "Hacker" && S.Theme == "zxc", "overlay tile changes only the overlay appearance");
        S.NetworkOverlay.Style = "Network Studio";
        S.TextFont = ""; S.TextScale = 1; S.Theme = "Network Studio"; S.Tab = 13; ApplyTheme(); BuildTab();
    }

    static void Require(bool condition, string check)
    {
        if (!condition) throw new InvalidOperationException(check);
        Console.WriteLine("PASS " + check);
    }

    static bool WaitFor(Func<bool> condition)
    {
        var stop = Stopwatch.StartNew();
        while (!condition() && stop.Elapsed < TimeSpan.FromSeconds(6))
        {
            Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.Background);
            Thread.Sleep(20);
        }
        return condition();
    }

    static void SaveRender(FrameworkElement visual, string folder, string file, int dpi)
    {
        visual.UpdateLayout();
        var pixels = new RenderTargetBitmap((int)Math.Ceiling(visual.ActualWidth * dpi / 96),
            (int)Math.Ceiling(visual.ActualHeight * dpi / 96), dpi, dpi, PixelFormats.Pbgra32);
        pixels.Render(visual);
        var png = new PngBitmapEncoder();
        png.Frames.Add(BitmapFrame.Create(pixels));
        using var destination = File.Create(Path.Combine(folder, file + ".png"));
        png.Save(destination);
    }
}

static class MonitoringUiChecks
{
    public static int Run(string directory)
    {
        directory = Path.GetFullPath(directory);
        Directory.CreateDirectory(directory);
        Settings.DirectoryOverride = Path.Combine(directory, "config");
        new Settings { LangPicked = true, Lang = "en", BindVk = 0, Theme = "Network Studio", Bg = false, Tab = 13 }.Save();
        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        var window = new Win { ShowActivated = false };
        try
        {
            try { window.CheckMonitoringUi(directory); }
            finally { window.Close(); }
            var reopened = new Win { ShowActivated = false };
            try { reopened.CheckRestoredOverlay(); }
            finally { reopened.Close(); }
        }
        finally { app.Shutdown(); }
        return 0;
    }
}
