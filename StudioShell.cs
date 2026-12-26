using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;

partial class Win
{
    readonly Grid shell = new(), pageBody = new();
    readonly List<(int tab, Button button, TextBlock label)> navigation = new();
    StackPanel brandBlock, navigationMenu;
    ColumnDefinition navigationColumn;
    TextBlock pageTitle, pageSubtitle, connectionState, shellTheme, shellVersion, captureIndicator, sidebarOverlayLabel, shellRunTarget;
    Button recentPageButton, sidebarOverlayButton, sidebarOverlaySettings;
    TextBlock sidebarOverlaySettingsLabel;
    TextBlock driverConsentLabel;
    Sw driverConsentSwitch;
    TextBlock recentPageHint;
    StackPanel fantasyHud;
    ProgressBar fantasyQueue, fantasyMemory;
    TextBlock fantasyStats;
    readonly List<TextBlock> navigationCaptions = new();
    readonly List<int> visitedPages = new();
    int pageIndex = -1, recentPageIndex = -1;

    void RecordPageVisit()
    {
        if (pageIndex >= 0 && visitedPages[pageIndex] == S.Tab) return;
        visitedPages.RemoveRange(pageIndex + 1, visitedPages.Count - pageIndex - 1);
        recentPageIndex = pageIndex;
        visitedPages.Add(S.Tab);
        pageIndex++;
    }

    void NavigatePageHistory(bool forward)
    {
        NavigateToVisit(pageIndex + (forward ? 1 : -1));
    }

    void NavigateToVisit(int index)
    {
        if (index < 0 || index >= visitedPages.Count || index == pageIndex) return;
        recentPageIndex = pageIndex;
        pageIndex = index;
        S.Tab = visitedPages[index];
        BuildTab();
        Dirty();
    }

    string MouseNavigationHint => UI("Боковые кнопки · назад и вперёд\nКлик колёсиком · два последних раздела",
        "Side buttons · back and forward\nWheel click · last two pages");
    readonly string[] pageNames = { "Обзор", "Пресеты", "Пинг", "Настройки", "Журнал", "Сценарии", "Измерения", "Оформление", "Параметры сети", "Соединения", "Пакеты", "Правила трафика", "Редактор потока" };
    readonly string[] pageNamesEn = { "Dashboard", "Presets", "Ping", "Settings", "Event log", "Scenarios", "Statistics", "Appearance", "Network settings", "Connections", "Packets", "Traffic rules", "Stream Editor" };
    string PageLabel(int tab) => tab == 13 ? MachinePageName : UI(pageNames[tab], pageNamesEn[tab]);
    void BuildShell()
    {
        if(pageBody.Parent is Panel previous) previous.Children.Remove(pageBody);
        pageBody.Children.Clear(); shell.Children.Clear(); shell.ColumnDefinitions.Clear();
        navigation.Clear(); navigationCaptions.Clear();
        navigationColumn = new ColumnDefinition { Width = new GridLength(204) }; shell.ColumnDefinitions.Add(navigationColumn); shell.ColumnDefinitions.Add(new ColumnDefinition());
        var rail = new Grid { Margin = new Thickness(0), }; rail.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); rail.RowDefinitions.Add(new RowDefinition()); rail.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        var brand = brandBlock = new StackPanel { Margin = new Thickness(18, 24, 14, 26) };
        var brandLine = new DockPanel();
        var mark = new Image { Source = Icon, Width = 34, Height = 34, Margin = new Thickness(0, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center };
        brandLine.Children.Add(mark);
        title = Tx("LagLab", 23, true); title.TextWrapping = TextWrapping.NoWrap; brandLine.Children.Add(title); brand.Children.Add(brandLine);
        var tagline = Tx("NETWORK TEST STUDIO", 9, true, "Sub"); tagline.Margin = new Thickness(0, 10, 0, 0); brand.Children.Add(tagline); navigationCaptions.Add(tagline); rail.Children.Add(brand);
        var menu = navigationMenu = new StackPanel { Margin = new Thickness(10, 0, 10, 8) };
        var menuScroll = new ScrollViewer { Content = menu, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
        Grid.SetRow(menuScroll, 1);
        rail.Children.Add(menuScroll);
        int[] order = { 0, 9, 10, 13, 2, 5, 1, 11, 8, 12, 6, 4, 7, 3 };
        string[] glyphs = { "\uE80F", "\uE968", "\uE8F1", "\uE9D9", "\uE968", "\uE768", "\uE8F1", "\uE71C", "\uE713", "\uE943", "\uE9D9", "\uE9D5", "\uE790", "\uE713" };
        const string ns = "xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'";
        var navTemplate = (ControlTemplate)XamlReader.Parse("<ControlTemplate " + ns + " TargetType='Button'><Border x:Name='face' CornerRadius='7' Background='{TemplateBinding Background}' Padding='{TemplateBinding Padding}'><ContentPresenter/></Border><ControlTemplate.Triggers><Trigger Property='IsMouseOver' Value='True'><Setter TargetName='face' Property='BorderBrush' Value='{DynamicResource PanelOutline}'/><Setter TargetName='face' Property='BorderThickness' Value='1'/></Trigger></ControlTemplate.Triggers></ControlTemplate>");
        for (int n = 0; n < order.Length; n++) {
            int tab = order[n]; var line = new Grid(); line.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(28) }); line.ColumnDefinitions.Add(new ColumnDefinition());
            var icon = Tx(glyphs[n], 17); icon.FontFamily = new FontFamily("Segoe Fluent Icons"); line.Children.Add(icon);
            var label = Tx(PageLabel(tab), 13); Grid.SetColumn(label, 1); line.Children.Add(label);
            if (tab == 9) {
                captureIndicator = Tx("●", 10, false, "Good");
                captureIndicator.HorizontalAlignment = HorizontalAlignment.Right;
                captureIndicator.VerticalAlignment = VerticalAlignment.Top;
                Grid.SetColumnSpan(captureIndicator, 2);
                line.Children.Add(captureIndicator);
            }
            var b = new Button { Content = line, Template = navTemplate, Padding = new Thickness(12, 8, 9, 8), Margin = new Thickness(0, 0, 0, 3), Cursor = Cursors.Hand, HorizontalContentAlignment = HorizontalAlignment.Stretch };
            System.Windows.Automation.AutomationProperties.SetName(b, label.Text);
            b.Click += (_, _) => { if (S.Tab == tab) return; S.Tab = tab; BuildTab(); Dirty(); };
            navigation.Add((tab, b, label)); menu.Children.Add(b);
            if (tab == 4) { var divider = new Border { Height = 1, Margin = new Thickness(10, 15, 10, 15) }; divider.SetResourceReference(Border.BackgroundProperty, "PanelOutline"); menu.Children.Add(divider); }
        }
        var overlayLine = new Grid();
        overlayLine.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(28) });
        overlayLine.ColumnDefinitions.Add(new ColumnDefinition());
        overlayLine.Children.Add(Tx("▣", 17));
        sidebarOverlayLabel = Tx("", 13);
        Grid.SetColumn(sidebarOverlayLabel, 1);
        overlayLine.Children.Add(sidebarOverlayLabel);
        sidebarOverlayButton = new Button { Content = overlayLine, Template = navTemplate, Cursor = Cursors.Hand,
            Padding = new Thickness(12, 8, 9, 8), Margin = new Thickness(0, 6, 0, 2), Background = Brushes.Transparent };
        sidebarOverlayButton.Click += (_, _) => ToggleNetworkOverlay();
        menu.Children.Add(sidebarOverlayButton);
        var gearLine = new Grid();
        gearLine.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(28) });
        gearLine.ColumnDefinitions.Add(new ColumnDefinition());
        gearLine.Children.Add(Tx("⚙", 17));
        sidebarOverlaySettingsLabel = Tx(UI("Настройки оверлея", "Overlay settings"), 13);
        Grid.SetColumn(sidebarOverlaySettingsLabel, 1);
        gearLine.Children.Add(sidebarOverlaySettingsLabel);
        sidebarOverlaySettings = new Button { Content = gearLine, Template = navTemplate, Cursor = Cursors.Hand,
            Padding = new Thickness(12, 8, 9, 8), ToolTip = sidebarOverlaySettingsLabel.Text, Background = Brushes.Transparent };
        System.Windows.Automation.AutomationProperties.SetName(sidebarOverlaySettings, sidebarOverlaySettingsLabel.Text);
        sidebarOverlaySettings.Click += (_, _) => OpenOverlaySettings();
        menu.Children.Add(sidebarOverlaySettings);
        var driverRow = new DockPanel { Margin = new Thickness(8, 9, 7, 4),
            ToolTip = UI("Разрешить загрузку WinDivert при запуске захвата или эффектов. Выбор сохраняется в настройках.",
                "Allow WinDivert loading when capture or effects start. This choice is saved in settings.") };
        driverConsentSwitch = new Sw(S.AllowWinDivertLoad);
        driverConsentSwitch.ToolTip = driverRow.ToolTip;
        System.Windows.Automation.AutomationProperties.SetName(driverConsentSwitch, driverRow.ToolTip.ToString());
        driverConsentSwitch.Changed += SetDriverLoadConsent;
        DockPanel.SetDock(driverConsentSwitch, Dock.Right);
        driverRow.Children.Add(driverConsentSwitch);
        driverConsentLabel = Tx(UI("Загрузка WinDivert", "Load WinDivert"), 11);
        driverConsentLabel.Margin = new Thickness(0, 0, 4, 0);
        driverRow.Children.Add(driverConsentLabel);
        menu.Children.Add(driverRow);
        var foot = new StackPanel { Margin = new Thickness(20, 15, 12, 20) }; Grid.SetRow(foot, 2);
        recentPageButton = Btn("⇄", UseRecentPageButton);
        recentPageButton.Width = 32; recentPageButton.Padding = new Thickness(0, 3, 0, 3);
        recentPageButton.HorizontalAlignment = HorizontalAlignment.Left;
        System.Windows.Automation.AutomationProperties.SetName(recentPageButton, UI("Предыдущий раздел", "Previous page"));
        foot.Children.Add(recentPageButton);
        recentPageHint = Tx("", 10, false, "Sub");
        recentPageHint.Margin = new Thickness(0, 4, 0, 4);
        recentPageHint.Visibility = Visibility.Collapsed;
        foot.Children.Add(recentPageHint);
        shellTheme = Tx(S.Theme, 11, false, "Sub"); shellTheme.Margin = new Thickness(0, 8, 0, 0); foot.Children.Add(shellTheme); shellVersion=Tx(Engine.Version,10,false,"Sub");foot.Children.Add(shellVersion); rail.Children.Add(foot);
        var sidebar = new Border { Child = rail, BorderThickness = new Thickness(0, 0, 1, 0) }; sidebar.SetResourceReference(Border.BackgroundProperty, "Sidebar"); sidebar.SetResourceReference(Border.BorderBrushProperty, "PanelOutline"); shell.Children.Add(sidebar);
        var main = new Grid(); main.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); main.RowDefinitions.Add(new RowDefinition()); Grid.SetColumn(main, 1); shell.Children.Add(main);
        var head = new StackPanel { Margin = new Thickness(24, 20, 24, 0) };
        var command = new DockPanel();
        var buttons = new StackPanel { Orientation = Orientation.Horizontal }; DockPanel.SetDock(buttons, Dock.Right);
        var stop = Btn(UI("■ Стоп всё", "■ Stop all"), () => StopScenario(true));
        stop.ToolTip = UI("Остановить эффекты, сценарий, захват и локальный прокси · Ctrl+Shift+Esc", "Stop effects, scenario, capture and local proxy · Ctrl+Shift+Esc");
        stop.Height = 38; stop.Margin = new Thickness(0, 0, 8, 0); stop.SetResourceReference(Control.BackgroundProperty, "Track"); stop.SetResourceReference(Control.ForegroundProperty, "Bad"); buttons.Children.Add(stop);
        big = Btn("", Flip); big.MinWidth = 178; big.Height = 38; big.FontWeight = FontWeights.SemiBold; buttons.Children.Add(big);
        var commands = new StackPanel();
        DockPanel.SetDock(commands, Dock.Right);
        commands.Children.Add(buttons);
        connectionState = Tx("", 11, true, "Sub");
        connectionState.HorizontalAlignment = HorizontalAlignment.Right;
        connectionState.Margin = new Thickness(0, 4, 0, 0);
        commands.Children.Add(connectionState);
        command.Children.Add(commands);
        var labels = new StackPanel { Margin = new Thickness(0, 0, 12, 0) }; pageTitle = Tx("", 25, true); pageSubtitle = Tx("", 11.5, false, "Sub"); labels.Children.Add(pageTitle); labels.Children.Add(pageSubtitle); command.Children.Add(labels); head.Children.Add(command);
        shellRunTarget = Tx("", 11, false, "Sub");
        shellRunTarget.TextWrapping = TextWrapping.Wrap;
        shellRunTarget.Margin = new Thickness(0, 6, 0, 0);
        head.Children.Add(shellRunTarget);
        status = Tx("", 12, true, "Good"); status.Visibility=Visibility.Collapsed; status.Margin = new Thickness(0, 8, 0, 0); head.Children.Add(status);
        var metrics = new DockPanel { Margin = new Thickness(0, 7, 0, 8) };
        spark = new Spark { Width = 170, Height = 24, Smooth = S.SmoothCharts, Margin = new Thickness(16, 0, 0, 0) }; DockPanel.SetDock(spark, Dock.Right); metrics.Children.Add(spark);
        stats = Tx("", 11, false, "Sub"); metrics.Children.Add(stats); head.Children.Add(metrics);
        stats.Text=string.Format(L.T("stats"),E.Seen,E.Hit,E.Dropped,E.Duped,E.Qn);
        fantasyHud = new StackPanel { Margin = new Thickness(0, 0, 0, 8), MaxWidth = 385, HorizontalAlignment = HorizontalAlignment.Left, Visibility = Visibility.Collapsed };
        fantasyStats = Tx("", 11, true, "Accent2"); fantasyHud.Children.Add(fantasyStats);
        ProgressBar Meter(string brush)
        {
            var meter = new ProgressBar { Height = 5, Maximum = 100, Margin = new Thickness(0, 3, 0, 0), MinWidth = 230 };
            meter.SetResourceReference(Control.ForegroundProperty, brush);
            meter.SetResourceReference(Control.BackgroundProperty, "Track");
            fantasyHud.Children.Add(meter); return meter;
        }
        fantasyQueue = Meter("Accent"); fantasyMemory = Meter("Bad"); head.Children.Add(fantasyHud);
        eq = new EqBars { Height = 3, Visibility = S.EqBars ? Visibility.Visible : Visibility.Collapsed }; head.Children.Add(eq); main.Children.Add(head);
        col.Children.Clear(); col.Children.Add(flow); pageBody.Children.Add(sv); Grid.SetRow(pageBody, 1); main.Children.Add(pageBody);
        shell.SizeChanged -= ShellResized; shell.SizeChanged += ShellResized; ShellResized(null, null);
    }
    void ShellResized(object sender, SizeChangedEventArgs e)
    {
        if (navigationColumn == null) return;
        double extra = Math.Max(0, (double)GetValue(InterfaceTextScaleProperty) - 1) * 100;
        bool compact = shell.ActualWidth > 0 && shell.ActualWidth < 1100 + extra;
        double width = compact ? 72 : 204 + extra;
        if(brandBlock!=null)brandBlock.Margin=compact?new Thickness(12,24,4,26):new Thickness(18,24,14,26);
        if (navigationMenu != null) navigationMenu.Margin = compact ? new Thickness(6, 0, 4, 8) : new Thickness(10, 0, 10, 8);
        if (navigationColumn.Width.Value != width) navigationColumn.Width = new GridLength(width);
        foreach (var n in navigation)
        {
            n.label.Visibility = compact ? Visibility.Collapsed : Visibility.Visible;
            n.button.ToolTip = compact ? PageLabel(n.tab) : null;
            n.button.Padding = compact ? new Thickness(10, 8, 2, 8) : new Thickness(12, 8, 9, 8);
        }
        foreach (var t in navigationCaptions) t.Visibility = compact ? Visibility.Collapsed : Visibility.Visible;
        if (sidebarOverlayLabel != null)
        {
            sidebarOverlayLabel.Visibility = compact ? Visibility.Collapsed : Visibility.Visible;
            sidebarOverlayButton.Padding = compact ? new Thickness(10, 8, 2, 8) : new Thickness(12, 8, 9, 8);
            sidebarOverlaySettingsLabel.Visibility = sidebarOverlayLabel.Visibility;
            sidebarOverlaySettings.Padding = sidebarOverlayButton.Padding;
        }
        if (shellTheme != null) shellTheme.Visibility = compact ? Visibility.Collapsed : Visibility.Visible;
        if (title != null) title.Visibility = compact ? Visibility.Collapsed : Visibility.Visible;
        if (driverConsentLabel != null) driverConsentLabel.Visibility = compact ? Visibility.Collapsed : Visibility.Visible;
        if(shellVersion!=null)shellVersion.Visibility=compact?Visibility.Collapsed:Visibility.Visible;
        UpdateWorkspaceColumns();
    }
    void UpdateNavigation()
    {
        int tab = Math.Clamp(S.Tab, 0, 13);
        if (pageTitle != null) pageTitle.Text = PageLabel(tab);
        if (pageSubtitle != null) pageSubtitle.Text = tab switch { 13 => UI("Показатели Windows и сетевой оверлей", "Windows counters and network overlay"), 5 => UI("Собери, повтори и передай сетевой тест", "Build, reproduce and share a network test"), 7 => UI("Твоя среда. Твой характер. Все темы — с общими возможностями.", "Your workspace. Your character. Every theme supports the same tools."), 0 => UI("Управление сетью и текущим тестом", "Network effects and your current test"), 6 => UI("Измерения с единицами и прозрачной методикой", "Measurements with units and explicit definitions"), _ => UI("Рабочее пространство zxc LagLab", "zxc LagLab workspace") };
        foreach (var n in navigation) { n.button.SetResourceReference(Control.BackgroundProperty, n.tab == tab ? "NavSelected" : "TransparentBrush"); n.label.FontWeight = n.tab == tab ? FontWeights.SemiBold : FontWeights.Normal; }
        if (recentPageButton != null)
        {
            bool canSwitch = recentPageIndex >= 0;
            if (canSwitch) recentPageHint.Visibility = Visibility.Collapsed;
            recentPageButton.ToolTip = canSwitch
                ? PageLabel(visitedPages[recentPageIndex]) + "\n\n" + MouseNavigationHint
                : MouseNavigationHint;
        }
        if(eq!=null)eq.Visibility=S.EqBars&&tab==0?Visibility.Visible:Visibility.Collapsed;
        if(spark!=null)spark.Visibility=tab==0?Visibility.Visible:Visibility.Collapsed;
        UpdateShellState();
    }
    void UseRecentPageButton()
    {
        if (recentPageIndex >= 0) { NavigateToVisit(recentPageIndex); return; }
        string hint = UI("Откройте другой раздел. ⇄ вернёт вас сюда.", "Open another page. ⇄ will bring you back here.");
        if (navigationColumn.Width.Value <= 72) { Say(hint, false); return; }
        recentPageHint.Text = hint;
        recentPageHint.Visibility = Visibility.Visible;
    }
    void UpdateShellState()
    {
        if (sidebarOverlayButton != null)
        {
            bool visible = networkOverlay != null;
            string label = visible ? UI("Оверлей · вкл", "Overlay · on") : UI("Оверлей · выкл", "Overlay · off");
            if (sidebarOverlayLabel.Text != label)
            {
                sidebarOverlayLabel.Text = label;
                System.Windows.Automation.AutomationProperties.SetName(sidebarOverlayButton, label);
                sidebarOverlayButton.ToolTip = visible ? UI("Скрыть оверлей", "Hide overlay") : UI("Показать оверлей", "Show overlay");
            }
        }
        if (captureIndicator != null) {
            captureIndicator.Visibility = traffic.Capturing ? Visibility.Visible : Visibility.Collapsed;
            captureIndicator.ToolTip ??= UI("Пассивный захват активен. Захват можно остановить кнопкой «Стоп всё».", "Passive capture active. Use Stop all to stop it.");
        }
        UpdateShellRunTarget();
        if (connectionState != null)
        {
            string label = streamProxy.Running ? UI("● Локальный прокси запущен", "● Local proxy active")
                : E.On ? UI("● Эффекты включены", "● Effects active") : UI("○ Эффекты выключены", "○ Effects off");
            if (connectionState.Text != label)
            {
                connectionState.Text = label;
                connectionState.SetResourceReference(TextBlock.ForegroundProperty, streamProxy.Running ? "Accent2" : E.On ? "Good" : "Sub");
            }
        }
        if (shellTheme != null) shellTheme.Text = S.Theme;
        if (fantasyHud != null) {
            bool fantasy = S.Theme == "Dark Fantasy";
            fantasyHud.Visibility = fantasy ? Visibility.Visible : Visibility.Collapsed;
            if (fantasy) {
                fantasyQueue.Value = 100.0 * E.Qn / Math.Max(1, S.QueuePackets);
                fantasyMemory.Value = 100.0 * E.QueueBytes / (Math.Max(1, S.QueueMegabytes) * 1048576.0);
                fantasyStats.Text = UI("◆ Очередь · ", "◆ Queue · ") + $"{E.Qn:N0} / {S.QueuePackets:N0}   ·   {E.QueueBytes / 1048576.0:0.0} / {S.QueueMegabytes} MiB";
            }
        }
    }
}
