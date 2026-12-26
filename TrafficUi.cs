using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Controls.Primitives;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Win32;

partial class Win
{
    readonly TrafficStudio traffic = new(false);
    readonly ProcessIconCache trafficIcons = new();
    readonly LocalStreamProxy streamProxy = new();
    Grid trafficSurface;
    DataGrid connectionTable, packetTable;
    TextBlock trafficStatus, connectionDetails, proxyStatus, packetScope, unknownTraffic;
    TextBox trafficSearch, packetHex, packetDecode;
    TextBlock packetEditHint;
    ComboBox connectionProtocol, connectionKind;
    Button connectionPackets, connectionRule, connectionMonitor, connectionProxy, packetRule, packetEdit, packetExport;
    TextBlock connectionActionHint;
    FlowKey proxySourceFlow;
    Button captureStart, captureStop, clearPacketFlow, narrowPacketFlow;
    TextBlock captureError;
    bool pickingRuleFlow;
    FlowView[] displayedFlows = Array.Empty<FlowView>();
    PacketSample[] displayedPackets = Array.Empty<PacketSample>();
    FlowView[] lastConnectionSnapshot;
    long renderedPacketId = -1;
    long displayedPacketVersion = -1;
    bool replacingPacketRows;
    FlowKey chartKey;
    string rememberedConnectionSearch = "";
    int rememberedProtocol, rememberedKind;
    FlowRateChart flowRateChart;
    readonly List<(TextBlock text,RuleCounters counts)> ruleCounterText=new();
    bool pauseTrafficDisplay;
    void SetDriverLoadConsent(bool allow)
    {
        S.AllowWinDivertLoad = allow;
        E.AllowDriverLoad = allow;
        S.Save();
    }
    Expander captureOptions;
    const string DefaultCaptureFilter = "tcp or udp";
    string captureFilterDraft = DefaultCaptureFilter;
    FlowKey selectedFlow;
    PacketSample selectedPacket;
    int studioTick;
    long lastTrafficInteraction;
    void ExitTrafficWorkspace()
    {
        captureStart = captureStop = clearPacketFlow = narrowPacketFlow = null;
        captureError = null;
        if (S.Tab != 9) pickingRuleFlow = false;
        if(trafficSurface!=null)pageBody.Children.Remove(trafficSurface);
        trafficSurface = null; connectionTable = null; packetTable = null; trafficStatus = null; connectionDetails = null;
        packetHex = null; proxyStatus = null; trafficSearch = null; flowRateChart = null; connectionProtocol = null;
        connectionKind = null; unknownTraffic = null; packetScope = null; connectionPackets = null; connectionRule = null;
        connectionMonitor = null; packetRule = null; packetEdit = null; packetExport = null; renderedPacketId = -1;
        lastConnectionSnapshot = null; displayedPacketVersion = -1; chartKey = null; ruleCounterText.Clear();
    }
    void TrafficTick()
    {
        UpdateShellState();
        StoreCompletedScenario();
        foreach(var row in ruleCounterText)row.text.Text=row.counts.Summary;
        if(proxyStatus!=null)proxyStatus.Text=streamProxy.Status+"\n"+string.Join("\n",streamProxy.History.TakeLast(8).Select(x=>$"{x.Started:T} · {x.Result} · {x.InputBytes} → {x.OutputBytes} bytes · edits {x.Replacements}"));
        if (++studioTick % 4 != 0 || trafficSurface == null || SmoothWheel.Busy) return;
        if (System.Diagnostics.Stopwatch.GetElapsedTime(lastTrafficInteraction).TotalMilliseconds < 500) return;
        UpdateTrafficTables();
    }
    DataGrid TrafficTable(params (string title,string property)[] columns)
    {
        var table = new DataGrid {
            AutoGenerateColumns = false, IsReadOnly = true, SelectionMode = DataGridSelectionMode.Single,
            SelectionUnit = DataGridSelectionUnit.FullRow, CanUserAddRows = false, CanUserDeleteRows = false,
            EnableRowVirtualization = true, EnableColumnVirtualization = true, HeadersVisibility = DataGridHeadersVisibility.Column,
            MinRowHeight = 29, FontSize = 12, GridLinesVisibility = DataGridGridLinesVisibility.Horizontal,
            BorderThickness = new Thickness(0), MinColumnWidth = 44, MaxColumnWidth = 650,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Auto, VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
        };
        TrackTextSize(table, Control.FontSizeProperty, 12);
        VirtualizingPanel.SetVirtualizationMode(table, VirtualizationMode.Recycling);
        table.PreviewMouseWheel += (_, _) => lastTrafficInteraction = System.Diagnostics.Stopwatch.GetTimestamp();
        table.PreviewMouseLeftButtonDown += (_, _) => lastTrafficInteraction = System.Diagnostics.Stopwatch.GetTimestamp();
        table.SetResourceReference(Control.BackgroundProperty,"Card");table.SetResourceReference(Control.ForegroundProperty,"Text");table.SetResourceReference(DataGrid.RowBackgroundProperty,"Card");table.SetResourceReference(DataGrid.HorizontalGridLinesBrushProperty,"PanelOutline");
        var cell = new Style(typeof(DataGridCell));
        cell.Setters.Add(new Setter(Control.ForegroundProperty, new DynamicResourceExtension("Text")));
        cell.Setters.Add(new Setter(Control.BackgroundProperty, Brushes.Transparent));
        cell.Setters.Add(new Setter(Control.BorderThicknessProperty, new Thickness(0)));
        var selected = new Trigger { Property = DataGridCell.IsSelectedProperty, Value = true };
        selected.Setters.Add(new Setter(Control.BackgroundProperty, new DynamicResourceExtension("Track")));
        cell.Triggers.Add(selected);
        table.CellStyle = cell;
        var header = new Style(typeof(DataGridColumnHeader));
        header.Setters.Add(new Setter(Control.BackgroundProperty, new DynamicResourceExtension("Track")));
        header.Setters.Add(new Setter(Control.ForegroundProperty, new DynamicResourceExtension("Text")));
        header.Setters.Add(new Setter(Control.PaddingProperty, new Thickness(7, 5, 7, 5)));
        header.Setters.Add(new Setter(Control.TemplateProperty, TrafficColumnHeaderTemplate()));
        table.ColumnHeaderStyle = header;
        var text = new Style(typeof(TextBlock));
        text.Setters.Add(new Setter(TextBlock.TextTrimmingProperty, TextTrimming.CharacterEllipsis));
        text.Setters.Add(new Setter(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center));
        text.Setters.Add(new Setter(FrameworkElement.MarginProperty, new Thickness(7, 0, 5, 0)));
        text.Setters.Add(new Setter(FrameworkElement.ToolTipProperty, new Binding("Text") { RelativeSource = RelativeSource.Self }));
        foreach (var (title, property) in columns) table.Columns.Add(new DataGridTextColumn {
            Header = title, Binding = new Binding(property), ElementStyle = text, SortMemberPath = property,
            Width = new DataGridLength(property is "Local" or "Remote" or "Source" or "Destination" ? 164 : 112),
        });
        return table;
    }

    static ControlTemplate TrafficColumnHeaderTemplate() => (ControlTemplate)XamlReader.Parse("""
        <ControlTemplate xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
                         xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" TargetType="DataGridColumnHeader">
          <Grid Background="{TemplateBinding Background}">
            <DockPanel Margin="{TemplateBinding Padding}">
              <TextBlock x:Name="direction" DockPanel.Dock="Right" Margin="4,0,0,0"
                         Foreground="{DynamicResource Accent}" FontWeight="Bold" Visibility="Collapsed"/>
              <ContentPresenter VerticalAlignment="Center" />
            </DockPanel>
            <Thumb x:Name="PART_LeftHeaderGripper" Width="6" HorizontalAlignment="Left" Cursor="SizeWE">
              <Thumb.Template><ControlTemplate TargetType="Thumb"><Border Background="Transparent"/></ControlTemplate></Thumb.Template>
            </Thumb>
            <Thumb x:Name="PART_RightHeaderGripper" Width="6" HorizontalAlignment="Right" Cursor="SizeWE">
              <Thumb.Template><ControlTemplate TargetType="Thumb"><Border Background="Transparent"/></ControlTemplate></Thumb.Template>
            </Thumb>
          </Grid>
          <ControlTemplate.Triggers>
            <Trigger Property="SortDirection" Value="Ascending">
              <Setter TargetName="direction" Property="Visibility" Value="Visible"/>
              <Setter TargetName="direction" Property="Text" Value="↑"/>
            </Trigger>
            <Trigger Property="SortDirection" Value="Descending">
              <Setter TargetName="direction" Property="Visibility" Value="Visible"/>
              <Setter TargetName="direction" Property="Text" Value="↓"/>
            </Trigger>
          </ControlTemplate.Triggers>
        </ControlTemplate>
        """);

    Grid TrafficSplit(UIElement upper, UIElement lower, double ratio, Action<double> save)
    {
        var grid = new Grid { Margin = new Thickness(0, 8, 0, 0) };
        ratio = double.IsFinite(ratio) ? Math.Clamp(ratio, .2, .75) : .35;
        var top = new RowDefinition { Height = new GridLength(1 - ratio, GridUnitType.Star), MinHeight = 105 };
        var bottom = new RowDefinition { Height = new GridLength(ratio, GridUnitType.Star), MinHeight = 102 };
        grid.RowDefinitions.Add(top);
        grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(13) });
        grid.RowDefinitions.Add(bottom);
        grid.Children.Add(upper);
        var splitter = new GridSplitter {
            HorizontalAlignment = HorizontalAlignment.Stretch, VerticalAlignment = VerticalAlignment.Stretch,
            ResizeDirection = GridResizeDirection.Rows, ResizeBehavior = GridResizeBehavior.PreviousAndNext,
            ShowsPreview = false, ToolTip = UI("Перетащите разделитель вверх или вниз", "Drag the divider up or down"),
            Cursor = System.Windows.Input.Cursors.SizeNS,
        };
        splitter.SetResourceReference(Control.BackgroundProperty, "Track");
        var grip = Tx("━━━━", 10, false, "Sub");
        grip.HorizontalAlignment = HorizontalAlignment.Center; grip.VerticalAlignment = VerticalAlignment.Center;
        grip.IsHitTestVisible = false;
        splitter.DragCompleted += (_, _) => {
            double height = top.ActualHeight + bottom.ActualHeight;
            if (height > 0) save(Math.Clamp(bottom.ActualHeight / height, .2, .75));
        };
        Grid.SetRow(splitter, 1);
        grid.Children.Add(splitter);
        Grid.SetRow(grip, 1); grid.Children.Add(grip);
        Grid.SetRow(lower, 2);
        grid.Children.Add(lower);
        Grid.SetRow(grid, 1);
        trafficSurface.Children.Add(grid);
        return grid;
    }

    TrafficLayoutPreferences TrafficLayout => S.TrafficLayout ??= new();
    void RememberColumnSizes(DataGrid table, string tableName)
    {
        RememberTrafficSorting(table, tableName);
        TrafficLayout.ColumnWidths ??= new();
        string Key(DataGridColumn column) => tableName + "." + column.SortMemberPath;
        foreach (var column in table.Columns)
            if (TrafficLayout.ColumnWidths.TryGetValue(Key(column), out double width) && double.IsFinite(width))
                column.Width = Math.Clamp(width, table.MinColumnWidth, table.MaxColumnWidth);
        table.AddHandler(UIElement.PreviewMouseLeftButtonUpEvent, new System.Windows.Input.MouseButtonEventHandler((_, e) => {
            if (e.OriginalSource is not DependencyObject hit) return;
            bool resizing = false;
            for (var node = hit; node != null && node != table && node is Visual; node = VisualTreeHelper.GetParent(node)) {
                if (node is Thumb) resizing = true;
                if (node is DataGridColumnHeader) {
                    if (!resizing) return;
                    foreach (var column in table.Columns) TrafficLayout.ColumnWidths[Key(column)] = column.ActualWidth;
                    Dirty();
                    return;
                }
            }
        }), true);
    }

    void RememberTrafficSorting(DataGrid grid, string name)
    {
        grid.Tag = name;
        TrafficLayout.Sorting ??= new();
        grid.Sorting += (_, _) => Dispatcher.BeginInvoke(DispatcherPriority.DataBind, () =>
        {
            TrafficLayout.Sorting[name] = grid.Items.SortDescriptions.Select(sort =>
                new TrafficSort(sort.PropertyName, sort.Direction == ListSortDirection.Descending)).ToArray();
            Dirty();
        });
        if (grid.ItemsSource != null) ApplyTrafficSort(grid, SavedTrafficSort(grid));
    }

    SortDescription[] SavedTrafficSort(DataGrid grid)
    {
        if (grid.Tag is not string name || TrafficLayout.Sorting?.GetValueOrDefault(name) is not { } saved)
            return Array.Empty<SortDescription>();
        var columns = grid.Columns.Select(column => column.SortMemberPath).ToHashSet();
        return saved.Where(sort => sort != null && columns.Contains(sort.Column)).DistinctBy(sort => sort.Column)
            .Select(sort => new SortDescription(sort.Column, sort.Descending ? ListSortDirection.Descending : ListSortDirection.Ascending)).ToArray();
    }

    static void ApplyTrafficSort(DataGrid grid, SortDescription[] sort)
    {
        if (sort.Length == 0) return;
        var view = CollectionViewSource.GetDefaultView(grid.ItemsSource);
        using (view.DeferRefresh()) foreach (var column in sort) view.SortDescriptions.Add(column);
        foreach (var column in grid.Columns)
        {
            int index = Array.FindIndex(sort, saved => saved.PropertyName == column.SortMemberPath);
            column.SortDirection = index >= 0 ? sort[index].Direction : null;
        }
    }

    void ResetTrafficLayout()
    {
        S.TrafficLayout = new();
        Dirty();
        if (S.Tab is 9 or 10) BuildTab();
    }
    StackPanel StudioToolbar()
    {
        sv.Visibility=Visibility.Collapsed;trafficSurface=new Grid{Margin=new Thickness(22,10,22,18)};trafficSurface.RowDefinitions.Add(new RowDefinition{Height=GridLength.Auto});trafficSurface.RowDefinitions.Add(new RowDefinition());pageBody.Children.Add(trafficSurface);
        var commands=new StackPanel();trafficSurface.Children.Add(commands);return commands;
    }
    void CaptureControls(StackPanel parent)
    {
        const string localFilter = "loopback and (tcp or udp)";
        var options = new StackPanel { Margin = new Thickness(4, 6, 4, 8), MaxWidth = 640, HorizontalAlignment = HorizontalAlignment.Left };
        options.Children.Add(Tx(UI("Готовые фильтры захвата", "Capture filter presets"), 12, true));
        bool hasFlow = S.Tab == 10 && selectedFlow?.RemotePort > 0;
        var filter = new TextBox {
            Text = traffic.Capturing ? traffic.CaptureFilter : captureFilterDraft,
            Margin = new Thickness(0, 4, 0, 6), MinWidth = 215, TextWrapping = TextWrapping.Wrap,
        };
        var presets = Actions(options,
            (UI("Локальные TCP и UDP", "Local TCP and UDP"), () => filter.Text = localFilter),
            ("TCP", () => filter.Text = "tcp"),
            ("UDP", () => filter.Text = "udp"),
            ("ICMP / ICMPv6", () => filter.Text = "icmp or icmpv6"));
        if (hasFlow)
        {
            string exact = selectedFlow.Filter;
            presets.Children.Add(Btn(UI("Выбранный поток", "Selected flow"), () => filter.Text = exact));
        }
        presets.Children.Add(Btn(UI("Любые TCP и UDP", "All TCP and UDP"), () => filter.Text = DefaultCaptureFilter));
        options.Children.Add(Tx(UI("Выбранный фильтр WinDivert · можно редактировать", "WinDivert filter · editable"), 11, false, "Sub"));
        options.Children.Add(filter);
        var help = Tx(UI("Протоколы: tcp, udp, icmp. Направления: inbound, outbound, loopback. Условия объединяются через and, or, not.\nПорт назначения: tcp.DstPort == 443. Адрес: ip.DstAddr == 127.0.0.1. Указывайте IP и порты цифрами. Имена программ и домены сюда не вводятся.",
            "Use tcp, udp or icmp for protocols and inbound, outbound or loopback for scope. Combine conditions with and, or or not.\nDestination port: tcp.DstPort == 443. Address: ip.DstAddr == 127.0.0.1. Use numeric IPs and ports. App and domain names are unsupported."), 11, false, "Sub");
        options.Children.Add(help);
        var validation = Tx("", 11, false, "Sub");
        Actions(options, (UI("Проверить синтаксис", "Check syntax"), () =>
        {
            bool valid = DriverChecks.Compile(filter.Text.Trim(), out string diagnostic);
            validation.Text = valid ? UI("Фильтр корректен. Захват можно запустить отдельно.", "Filter is valid. Start capture separately.") : diagnostic;
            validation.SetResourceReference(TextBlock.ForegroundProperty, valid ? "Good" : "Bad");
        }));
        options.Children.Add(validation);
        filter.TextChanged += (_, _) => { captureFilterDraft = filter.Text; validation.Text = ""; };
        options.Children.Add(Tx(UI("Согласие на загрузку WinDivert находится в боковом меню под настройками оверлея.",
            "WinDivert loading consent is in the sidebar below Overlay settings."), 11, false, "Sub"));
        var expanded = captureOptions = new Expander {
            Header = UI("Параметры захвата", "Capture options"), Content = options,
            Margin = new Thickness(0, 2, 0, 2), MinWidth = 215, MaxWidth = 645, HorizontalAlignment = HorizontalAlignment.Left,
        };
        Button pause = null;
        var bar = Actions(parent,
            (UI("Начать пассивный захват", "Start passive capture"), () => {
                captureError.Text = "";
                if (E.On) { captureError.Text = UI("Сначала остановите эффекты.", "Stop effects before starting passive capture."); return; }
                try { captureError.Text = traffic.StartCapture(filter.Text, S.AllowWinDivertLoad) ?? ""; }
                catch (Exception error) { captureError.Text = error.Message; }
                UpdateTrafficTables();
            }),
            (UI("Остановить захват", "Stop capture"), () => { captureError.Text = ""; traffic.StopCapture(); UpdateTrafficTables(); }),
            (pauseTrafficDisplay ? UI("Продолжить", "Resume display") : UI("Пауза", "Pause display"), () => {
                pauseTrafficDisplay = !pauseTrafficDisplay;
                pause.Content = pauseTrafficDisplay ? UI("Продолжить", "Resume display") : UI("Пауза", "Pause display");
                UpdateTrafficTables();
            }),
            (UI("Сбросить раскладку", "Reset layout"), ResetTrafficLayout));
        pause = (Button)bar.Children[2];
        captureStart = (Button)bar.Children[0];
        captureStop = (Button)bar.Children[1];
        pause.ToolTip = UI("Останавливает обновление таблицы. Сбор пакетов продолжается.", "Freezes the displayed rows while collection continues.");
        parent.Children.Add(expanded);
        trafficStatus = Tx("", 11, false, "Sub");
        parent.Children.Add(trafficStatus);
        captureError = Tx("", 11, true, "Bad"); parent.Children.Add(captureError);
    }
    void BuildConnections()
    {
        rememberedConnectionSearch = TrafficLayout.ConnectionSearch ?? "";
        rememberedProtocol = Math.Clamp(TrafficLayout.ConnectionProtocol, 0, 2);
        rememberedKind = Math.Clamp(TrafficLayout.ConnectionKind, 0, 4);
        var top = StudioToolbar();
        if (pickingRuleFlow) {
            top.Children.Add(Tx(UI("Создание правила · выберите соединение с удалённым адресом и портом. Под таблицей нажмите «Создать правило» или «Открыть правило».",
                "Flow rule setup · select a connection with a remote address and port, then choose Create flow rule or Open flow rule below the table."), 13, true, "Accent2"));
            Actions(top, (UI("← К правилам", "← Back to rules"), () => { S.Tab = 11; BuildTab(); }));
        }
        CaptureControls(top);
        Actions(top,
            (UI("Сбросить статистику", "Clear statistics"), () => {
                traffic.ClearConnectionStatistics();
                displayedFlows = traffic.Snapshot();
                UpdateTrafficTables(true);
            }),
            (UI("Экспорт таблицы CSV", "Export table CSV"), ExportConnectionTable));
        var filters = new WrapPanel { Margin = new Thickness(0, 6, 0, 0) };
        trafficSearch = new TextBox {
            Width = 240, Text = rememberedConnectionSearch,
            ToolTip = UI("Имя процесса, PID, адрес, порт или состояние", "Process name, PID, address, port or state"),
        };
        void Filter(string label, FrameworkElement editor)
        {
            var field = new StackPanel { Margin = new Thickness(0, 0, 8, 5) };
            var hint = Tx(label, 11, false, "Sub");
            hint.Margin = new Thickness(0, 0, 0, 3);
            field.Children.Add(hint);
            field.Children.Add(editor);
            filters.Children.Add(field);
        }
        Filter(UI("Поиск", "Search"), trafficSearch);
        connectionProtocol = new ComboBox { MinWidth = 94, ItemsSource = new[] { UI("Все", "All"), "TCP", "UDP" }, SelectedIndex = rememberedProtocol };
        Filter(UI("Протокол", "Protocol"), connectionProtocol);
        connectionKind = new ComboBox {
            MinWidth = 146,
            ItemsSource = new[] { UI("Все", "All"), UI("Указан удалённый адрес", "Known remote endpoint"),
                UI("Прослушивание TCP", "TCP listeners"), UI("UDP без удалённого адреса", "UDP endpoints"), UI("Процесс не определён", "Unassigned process") },
            SelectedIndex = rememberedKind,
        };
        Filter(UI("Тип соединения", "Connection type"), connectionKind);
        top.Children.Add(filters);
        unknownTraffic = Tx("", 11, false, "Sub");
        unknownTraffic.ToolTip = ProcessTrafficSourceNote();
        top.Children.Add(unknownTraffic);

        connectionTable = TrafficTable((UI("Процесс", "Process"), "Process"), ("PID", "Pid"), (UI("Протокол", "Protocol"), "Protocol"),
            (UI("Локальный адрес", "Local endpoint"), "Local"), (UI("Удалённый адрес", "Remote endpoint"), "Remote"),
            (UI("Состояние", "State"), "State"), (UI("Исход., КиБ/с", "Out, KiB/s"), "Upload"), (UI("Вход., КиБ/с", "In, KiB/s"), "Download"),
            (UI("Байты IP", "IP bytes"), "Bytes"), (UI("Пакеты", "Packets"), "Packets"));
        connectionTable.Columns.RemoveAt(0);
        connectionTable.Columns.Insert(0, ProcessColumn());
        connectionTable.FrozenColumnCount = 1;
        string[] sort = { "Process", "PidNumber", "Protocol", "Local", "Remote", "State", "UploadRate", "DownloadRate", "ByteCount", "PacketCount" };
        double[] widths = { 157, 59, 71, 148, 148, 112, 91, 91, 100, 72 };
        for (int i = 0; i < connectionTable.Columns.Count; i++) {
            connectionTable.Columns[i].Width = widths[i];
            connectionTable.Columns[i].SortMemberPath = sort[i];
        }
        RememberColumnSizes(connectionTable, "connections");

        var details = new DockPanel { LastChildFill = true, Margin = new Thickness(0, 7, 0, 0) };
        var detailTop = new StackPanel();
        DockPanel.SetDock(detailTop, Dock.Top);
        details.Children.Add(detailTop);
        connectionDetails = Tx("", 12, false, "Sub");
        connectionDetails.MaxHeight = 68;
        detailTop.Children.Add(connectionDetails);
        var actions = Actions(detailTop,
            (UI("Пакеты потока", "Flow packets"), () => {
                if (connectionTable.SelectedItem is ConnectionDisplay row) { selectedFlow = row.Flow.Key; selectedPacket = null; S.Tab = 10; BuildTab(); }
            }),
            (UI("Правило для потока", "Flow rule"), () => {
                if (connectionTable.SelectedItem is ConnectionDisplay row && row.Flow.EditableFlow) AddFlowRule(row.Flow.Key);
            }),
            (UI("Показатели процесса", "Process metrics"), () => {
                if (connectionTable.SelectedItem is ConnectionDisplay row && row.Flow.Pid > 0) OpenProcessMonitor(row.Flow.Pid);
            }),
            (UI("Настроить локальный TCP-прокси", "Set up local TCP proxy"), () => {
                proxySourceFlow = (connectionTable.SelectedItem as ConnectionDisplay)?.Flow.Key;
                OpenGuidePage(12);
            }));
        connectionPackets = (Button)actions.Children[0];
        connectionRule = (Button)actions.Children[1];
        connectionMonitor = (Button)actions.Children[2];
        connectionProxy = (Button)actions.Children[3];
        connectionActionHint = Tx("", 11, false, "Sub");
        connectionActionHint.TextWrapping = TextWrapping.Wrap;
        detailTop.Children.Add(connectionActionHint);
        flowRateChart = new FlowRateChart { Res = ResourceBrush, English = L.I == 1 };
        details.Children.Add(flowRateChart);
        TrafficSplit(connectionTable, details, TrafficLayout.ConnectionDetailsRatio, ratio => { TrafficLayout.ConnectionDetailsRatio = ratio; Dirty(); });
        connectionTable.SelectionChanged += (_, _) => UpdateConnectionDetails(connectionTable.SelectedItem as ConnectionDisplay);
        connectionTable.MouseDoubleClick += (_, e) => {
            var node = e.OriginalSource as DependencyObject;
            while (node is Visual && node is not DataGridRow) node = VisualTreeHelper.GetParent(node);
            if (node is not DataGridRow { Item: ConnectionDisplay row }) return;
            if (pickingRuleFlow && row.Flow.EditableFlow) AddFlowRule(row.Flow.Key);
            else if (!pickingRuleFlow) details.BringIntoView();
        };
        trafficSearch.TextChanged += (_, _) => { TrafficLayout.ConnectionSearch = rememberedConnectionSearch = trafficSearch.Text; UpdateTrafficTables(true); Dirty(); };
        connectionProtocol.SelectionChanged += (_, _) => { TrafficLayout.ConnectionProtocol = rememberedProtocol = connectionProtocol.SelectedIndex; UpdateTrafficTables(true); Dirty(); };
        connectionKind.SelectionChanged += (_, _) => { TrafficLayout.ConnectionKind = rememberedKind = connectionKind.SelectedIndex; UpdateTrafficTables(true); Dirty(); };
        UpdateTrafficTables(true);
    }

    string ProcessTrafficSourceNote() => UI(
        "Для части сетевого трафика не удаётся установить процесс. Такой трафик отображается отдельно как «Не определён». " +
        "Владелец берётся из снимков IP Helper: точное совпадение конечных точек TCP или единственный подходящий UDP-сокет. " +
        "Это оценка по наблюдавшимся IP-пакетам, включая заголовки и повторы. Сумма обоих направлений loopback может включать две стороны одного пакета.",
        "Some traffic cannot be assigned to a process. It appears separately as Unassigned. " +
        "IP Helper snapshots match an exact TCP endpoint or a unique UDP bind. This is estimated attribution of observed IP packets, including headers and retransmissions. " +
        "Loopback counts both endpoint directions, so adding both directions can count one packet twice.");

    DataGridTemplateColumn ProcessColumn()
    {
        var panel = new FrameworkElementFactory(typeof(StackPanel));
        panel.SetValue(StackPanel.OrientationProperty, Orientation.Horizontal);
        panel.SetValue(FrameworkElement.MarginProperty, new Thickness(7, 0, 5, 0));
        panel.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
        var icon = new FrameworkElementFactory(typeof(Image));
        icon.SetBinding(Image.SourceProperty, new Binding("Icon"));
        icon.SetValue(FrameworkElement.WidthProperty, 16d);
        icon.SetValue(FrameworkElement.HeightProperty, 16d);
        icon.SetValue(FrameworkElement.MarginProperty, new Thickness(0, 0, 6, 0));
        var label = new FrameworkElementFactory(typeof(TextBlock));
        label.SetBinding(TextBlock.TextProperty, new Binding("Process"));
        label.SetBinding(FrameworkElement.ToolTipProperty, new Binding("Process"));
        label.SetValue(TextBlock.TextTrimmingProperty, TextTrimming.CharacterEllipsis);
        panel.AppendChild(icon);
        panel.AppendChild(label);
        return new DataGridTemplateColumn { Header = UI("Процесс", "Process"), CellTemplate = new DataTemplate { VisualTree = panel }, SortMemberPath = "Process" };
    }

    void UpdateConnectionDetails(ConnectionDisplay row)
    {
        if (connectionDetails == null) return;
        var current = row?.Flow;
        bool exact = current?.EditableFlow == true;
        bool hasRule = exact && S.TrafficRules.Any(r => r.Flow.Matches(current.Key));
        connectionPackets.IsEnabled = exact;
        connectionRule.IsEnabled = exact && (hasRule || !E.On);
        connectionRule.Content = hasRule ? UI("Открыть правило", "Open flow rule") : UI("Создать правило", "Create flow rule");
        connectionMonitor.IsEnabled = current?.Pid > 0;
        var hints = new List<string>();
        if (current == null)
            hints.Add(UI("Выберите соединение для действий с потоком.", "Select a connection for flow actions."));
        else {
            if (!exact) hints.Add(UI("Для пакетов потока и правила нужен удалённый адрес и порт.", "Flow packets and rules require a remote address and port."));
            else if (!hasRule && E.On) hints.Add(UI("Чтобы добавить новую цель, остановите движок.", "Stop the engine to add a new flow target."));
            else if (!current.Measured) hints.Add(UI("Пакеты появятся после захвата этого потока.", "Flow packets appear once captured."));
            if (current.Pid <= 0) hints.Add(UI("Показатели недоступны: процесс не определён.", "Metrics unavailable: the process is unknown."));
        }
        hints.Add(UI("Для прокси клиент должен подключиться к новому локальному порту.", "The proxy requires the client to connect to a new local port."));
        var actionHint = string.Join(" ", hints);
        if (connectionActionHint.Text != actionHint) connectionActionHint.Text = actionHint;
        if (current == null) {
            connectionDetails.Text = UI("Выберите строку для подробностей и графика I/O по потоку.", "Select a connection for details and captured traffic history.");
            if (!pauseTrafficDisplay) { flowRateChart.Points = Array.Empty<RatePoint>(); chartKey = null; }
        } else {
            selectedFlow = current.Key;
            string owner = current.Pid > 0
                ? (current.Key.Protocol == 6 ? UI("TCP, точные конечные точки", "TCP endpoint match") : UI("UDP, снимок привязок", "UDP bind estimate"))
                : UI("Процесс не определён", "Process unassigned");
            string totals = current.Measured
                ? $"{UI("Исход.", "Out")} {current.UploadBytes:N0} B  ·  {UI("Вход.", "In")} {current.DownloadBytes:N0} B  ·  {current.Packets:N0} {UI("пакетов", "packets")}"
                : UI("Пакеты не наблюдались", "No observed packets");
            connectionDetails.Text = $"{row.Process}  ·  {row.Protocol}  ·  {row.Local} ↔ {row.Remote}  ·  {row.State}\n" +
                $"{owner}  ·  {UI("наблюдение", "observed for")} {current.ObservedSeconds:0} {UI("с", "s")}\n{totals}";
            if (!pauseTrafficDisplay) {
                if (chartKey != current.Key || !current.Measured) flowRateChart.Points = Array.Empty<RatePoint>();
                chartKey = current.Key;
                if (current.Measured && traffic.TryHistory(current.Key, out var points)) flowRateChart.Points = points;
            } else if (chartKey != current.Key) flowRateChart.Points = Array.Empty<RatePoint>();
        }
        connectionDetails.ToolTip = connectionDetails.Text + "\n" + ProcessTrafficSourceNote();
        flowRateChart.Marks = CaptureEffectMarks();
        flowRateChart.InvalidateVisual();
    }

    void UpdateTrafficTables(bool rebuild = false)
    {
        UpdateShellState();
        if (captureStart != null) {
            captureStart.IsEnabled = !traffic.Capturing && !E.On;
            captureStop.IsEnabled = traffic.Capturing;
            if (!traffic.Capturing && traffic.Status.StartsWith("Capture receive failed", StringComparison.Ordinal))
                captureError.Text = traffic.Status;
        }
        if (trafficStatus != null) {
            string mode = E.On ? UI("Эффекты включены · наблюдение пакетов движка", "Effects active · engine packet observation")
                : traffic.Capturing ? UI("Пассивный захват включён", "Passive capture active")
                : UI("Таблицы Windows · захват остановлен", "Windows endpoint inventory · capture stopped");
            if (pauseTrafficDisplay) mode += UI(" · таблица на паузе", " · display paused");
            if (traffic.InventoryError is { } sourceError) mode += UI(" · Ошибка таблиц Windows", " · Windows inventory error");
            trafficStatus.Text = $"{mode}  |  {UI("Наблюдалось IP-пакетов", "Observed IP packets")} {traffic.CapturePackets:N0}  ·  {traffic.CaptureBytes:N0} B";
            if (traffic.Capturing)
                trafficStatus.Text += "\n" + UI("Фильтр запущенного захвата · ", "Active capture filter · ") + traffic.CaptureFilter;
            string retention = $"{UI("Пропуски буфера", "Inspection buffer drops")} {traffic.BufferDrops:N0}  ·  " +
                $"{UI("Вытеснено из истории", "Evicted samples")} {traffic.EvictedPackets:N0}  ·  " +
                $"{UI("Заголовки не разобраны", "Unparsed headers")} {traffic.ParseRejected:N0}  ·  {traffic.RetainedBytes / 1048576.0:0.00} MiB";
            trafficStatus.ToolTip = retention + "\n" + (traffic.InventoryError ?? traffic.Status);
        }
        if (unknownTraffic != null) {
            var item = traffic.ProcessTraffic(0);
            string label = UI("Не определён", "Unassigned");
            unknownTraffic.Text = item.Measured ? $"{label}  ·  {item.Packets:N0} {UI("IP-пакетов", "IP packets")}  ·  " +
                $"{UI("исход.", "out")} {item.UploadBytes:N0} B  /  {UI("вход.", "in")} {item.DownloadBytes:N0} B  ⓘ" : $"{label}  ·  {UI("нет наблюдавшихся пакетов", "no observed packets")}  ⓘ";
        }
        if (connectionTable != null) {
            if (!pauseTrafficDisplay) displayedFlows = traffic.Snapshot();
            if (!ReferenceEquals(displayedFlows, lastConnectionSnapshot) || rebuild) {
                lastConnectionSnapshot = displayedFlows;
                string search = rememberedConnectionSearch.Trim();
                var rows = displayedFlows.Where(f => (rememberedProtocol == 0 || (rememberedProtocol == 1 ? f.Key.Protocol == 6 : f.Key.Protocol == 17)) &&
                        (rememberedKind switch { 1 => f.Key.RemotePort > 0, 2 => f.State == "Listen", 3 => f.Key.Protocol == 17 && f.Key.RemotePort == 0, 4 => f.Pid <= 0, _ => true }))
                    .Select(f => new ConnectionDisplay(f, L.I == 1, trafficIcons)).Where(p => p.Matches(search))
                    .OrderByDescending(p => p.PidNumber > 0)
                    .ThenByDescending(p => p.Flow.State == "Established").ThenBy(p => p.Process).ToArray();
                FlowKey keep = (connectionTable.SelectedItem as ConnectionDisplay)?.Flow.Key ?? selectedFlow;
                if (connectionTable.ItemsSource is ConnectionDisplay[] current && SameConnectionRows(current, rows))
                {
                    bool changed = false;
                    for (int i = 0; i < rows.Length; i++) changed |= current[i].UpdateCounters(rows[i].Flow);
                    if (changed && connectionTable.Items.SortDescriptions.Any(sort =>
                        sort.PropertyName is "UploadRate" or "DownloadRate" or "ByteCount" or "PacketCount"))
                        connectionTable.Items.Refresh();
                }
                else ReplaceTrafficRows(connectionTable, rows, rows.FirstOrDefault(r => r.Flow.Key == keep));
                UpdateConnectionDetails(connectionTable.SelectedItem as ConnectionDisplay);
            }
        }
        if (packetTable != null && (rebuild || !pauseTrafficDisplay && displayedPacketVersion != traffic.PacketVersion)) {
            if (!pauseTrafficDisplay) {
                displayedPacketVersion = traffic.PacketVersion;
                displayedPackets = traffic.Packets();
                Array.Reverse(displayedPackets);
            }
            long? id = selectedPacket?.Id;
            var rows = selectedFlow == null ? displayedPackets : displayedPackets.Where(p => selectedFlow.Matches(p.Flow)).ToArray();
            replacingPacketRows = true;
            try { ReplaceTrafficRows(packetTable, rows, rows.FirstOrDefault(p => p.Id == id)); }
            finally { replacingPacketRows = false; }
            UpdatePacketDetails(packetTable.SelectedItem as PacketSample);
        }
    }

    internal static bool SameConnectionRows(ConnectionDisplay[] current, ConnectionDisplay[] next)
    {
        if (current.Length != next.Length) return false;
        for (int i = 0; i < current.Length; i++)
            if (!current[i].SameEndpoint(next[i])) return false;
        return true;
    }

    void ReplaceTrafficRows(DataGrid grid, System.Collections.IEnumerable items, object selected)
    {
        var existingView = CollectionViewSource.GetDefaultView(grid.ItemsSource);
        SortDescription[] sort = existingView?.SortDescriptions.ToArray() ?? SavedTrafficSort(grid);
        var scroll = FindTrafficScrollViewer(grid);
        double vertical = scroll?.VerticalOffset ?? 0;
        double horizontal = scroll?.HorizontalOffset ?? 0;
        grid.ItemsSource = items;
        ApplyTrafficSort(grid, sort);
        grid.SelectedItem = selected;
        scroll?.ScrollToVerticalOffset(vertical);
        scroll?.ScrollToHorizontalOffset(horizontal);
    }

    static ScrollViewer FindTrafficScrollViewer(DependencyObject element)
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(element); i++) {
            var child = VisualTreeHelper.GetChild(element, i);
            if (child is ScrollViewer found) return found;
            if (FindTrafficScrollViewer(child) is { } nested) return nested;
        }
        return null;
    }

    void BuildPackets()
    {
        if (selectedFlow?.RemotePort == 0) selectedFlow = null;
        var top = StudioToolbar();
        CaptureControls(top);
        packetScope = Tx("", 12, true);
        void DescribeScope() => packetScope.Text = selectedFlow?.ToString() ?? UI("Все наблюдавшиеся пакеты", "All observed packets");
        DescribeScope();
        packetScope.Margin = new Thickness(0, 5, 0, 0);
        top.Children.Add(packetScope);
        var scopeActions = Actions(top,
            (UI("Показать весь захват", "Show entire capture"), () => { selectedFlow = null; selectedPacket = null; DescribeScope(); UpdateTrafficTables(true); }),
            (UI("Только поток выбранного пакета", "Selected packet's flow only"), () => { if (selectedPacket?.Flow == null) return; selectedFlow = selectedPacket.Flow; DescribeScope(); UpdateTrafficTables(true); }));
        clearPacketFlow = (Button)scopeActions.Children[0];
        narrowPacketFlow = (Button)scopeActions.Children[1];
        Actions(top,
            (UI("Очистить историю пакетов", "Clear packet history"), () => {
                traffic.ClearPacketHistory();
                ClearCaptureMarks();
                displayedPackets = Array.Empty<PacketSample>();
                selectedPacket = null;
                UpdateTrafficTables(true);
            }),
            (UI("Экспорт таблицы CSV", "Export table CSV"), ExportPacketTable),
            (UI("Сохранить PCAPNG", "Save PCAPNG"), () => SaveCaptureFile(packetTable.Items.OfType<PacketSample>().ToArray())));
        top.Children.Add(Tx(UI("Отправитель и получатель взяты из заголовка пакета. Порты есть у TCP и UDP.", "Sender and receiver come from the packet headers. TCP and UDP have ports."), 11, false, "Sub"));
        packetTable = TrafficTable(("ID", "Id"), (UI("Дата и время UTC", "Date and time UTC"), "Time"), (UI("Протокол", "Protocol"), "ProtocolDisplay"),
            (UI("IP отправителя", "Sender IP"), "Source"), (UI("Порт отправителя", "Source port"), "SourcePort"),
            (UI("IP получателя", "Receiver IP"), "Destination"), (UI("Порт получателя", "Destination port"), "DestinationPort"), (UI("Размер, Б", "Size, B"), "Length"));
        packetTable.Columns[2].SortMemberPath = "Protocol";
        packetTable.Columns[7].Header = new TextBlock { Text = UI("Размер, Б", "Size, B"),
            ToolTip = UI("Полный размер IP-пакета: IP- и транспортный заголовки плюс данные. Канальный заголовок не входит.", "Full IP packet size: IP and transport headers plus data. Link-layer header excluded.") };
        double[] widths = { 64, 210, 98, 160, 150, 160, 150, 92 };
        for (int i = 0; i < packetTable.Columns.Count; i++) packetTable.Columns[i].Width = widths[i];
        ((DataGridTextColumn)packetTable.Columns[1]).Binding = new Binding("Time") { StringFormat = "yyyy-MM-dd HH:mm:ss.fff" };
        RememberColumnSizes(packetTable, "packet-endpoints-dated");
        var details = new DockPanel { LastChildFill = true, Margin = new Thickness(0, 6, 0, 0) };
        var detailActions = new StackPanel();
        DockPanel.SetDock(detailActions, Dock.Top);
        details.Children.Add(detailActions);
        var actions = Actions(detailActions,
            (UI("Правило из пакета", "Rule from packet"), () => { if (selectedPacket?.Flow is { } flow) AddFlowRule(flow); }),
            (UI("Редактировать копию", "Edit copy"), EditPacket),
            (UI("Экспорт байтов", "Export bytes"), () => {
                if (selectedPacket is not { } sample) return;
                var dialog = new SaveFileDialog { Filter = UI("Двоичный IP-пакет", "Raw IP packet") + "|*.bin", FileName = "packet-" + sample.Id + ".bin" };
                if (dialog.ShowDialog(this) != true) return;
                try { File.WriteAllBytes(dialog.FileName, sample.Data); }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException) { Say(error.Message, true); }
            }));
        packetRule = (Button)actions.Children[0];
        packetEdit = (Button)actions.Children[1];
        packetExport = (Button)actions.Children[2];
        packetTrace = Btn(UI("Проследить поток", "Follow flow"), () => {
            if (selectedPacket?.Flow is { } flow) OpenCaptureTimeline(flow);
        });
        actions.Children.Add(packetTrace);
        Actions(detailActions, (UI("События захвата", "Capture events"), () => OpenCaptureTimeline(null)));
        packetEditHint = Tx("", 11, false, "Sub");
        detailActions.Children.Add(packetEditHint);
        var inspector = new Grid();
        inspector.ColumnDefinitions.Add(new ColumnDefinition());
        inspector.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(8) });
        inspector.ColumnDefinitions.Add(new ColumnDefinition());
        packetDecode = new TextBox { IsReadOnly = true, AcceptsReturn = true, TextWrapping = TextWrapping.Wrap,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        packetHex = new TextBox { IsReadOnly = true, AcceptsReturn = true, FontFamily = new FontFamily("Consolas"), FontSize = 11,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Auto, TextWrapping = TextWrapping.NoWrap };
        inspector.Children.Add(packetDecode);
        Grid.SetColumn(packetHex, 2);
        inspector.Children.Add(packetHex);
        details.Children.Add(inspector);
        TrackTextSize(packetHex, Control.FontSizeProperty, 11);
        TrafficSplit(packetTable, details, TrafficLayout.PacketDetailsRatio, ratio => { TrafficLayout.PacketDetailsRatio = ratio; Dirty(); });
        packetTable.SelectionChanged += (_, _) => { if (!replacingPacketRows) UpdatePacketDetails(packetTable.SelectedItem as PacketSample); };
        UpdateTrafficTables(true);
    }

    void UpdatePacketDetails(PacketSample sample)
    {
        selectedPacket = sample;
        if (clearPacketFlow != null) clearPacketFlow.Visibility = selectedFlow == null ? Visibility.Collapsed : Visibility.Visible;
        if (narrowPacketFlow != null) narrowPacketFlow.IsEnabled = sample?.Flow != null && selectedFlow == null;
        packetRule.IsEnabled = sample?.Flow != null;
        packetTrace.IsEnabled = sample?.Flow != null;
        packetExport.IsEnabled = sample != null;
        string reason = PacketEditReason(sample);
        packetEdit.IsEnabled = sample != null && reason == "";
        packetEditHint.Text = reason;
        packetEditHint.Visibility = reason.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
        packetEdit.ToolTip = reason.Length != 0 ? reason : sample?.Header.Protocol == 6
            ? UI("Открыть черновик TCP. Доступен экспорт копии.", "Open a TCP draft for offline export.")
            : UI("Открыть поля и данные UDP-копии.", "Open the fields and data of a UDP copy.");
        ToolTipService.SetShowOnDisabled(packetEdit, true);
        long id = sample?.Id ?? 0;
        if (id == renderedPacketId) return;
        renderedPacketId = id;
        if (sample == null) {
            packetDecode.Text = UI("Начните захват или выберите наблюдавшийся пакет.", "Start capture or select an observed packet.");
            packetHex.Clear();
            return;
        }
        var header = sample.Header;
        string transport = header.Protocol == 6 ? $" · seq {header.Sequence} · ack {header.Ack} · flags 0x{header.Flags:X2}" : "";
        string dataSize = UI("Данные приложения", "Application data") + $": {header.Length - header.PayloadOffset} B";
        string ports = sample.Flow == null ? "" : $" · {UI("порты", "ports")} {sample.SourcePort} → {sample.DestinationPort}";
        packetDecode.Text = $"IPv{header.Version} · {sample.Protocol} · {(header.Version == 4 ? "TTL" : "Hop Limit")} {header.HopLimit}{transport}\n" +
            $"{sample.Source} → {sample.Destination}{ports} · {sample.Length:N0} B · {dataSize}\n\n" + PacketInspection.Decode(sample, L.I == 1);
        packetHex.Text = PacketCodec.HexAscii(sample.Data);
    }
    string PacketEditReason(PacketSample sample)
    {
        if (sample == null) return "";
        if (sample.Flow == null || PacketInspection.IsDnsPort(sample.Header))
            return UI("Для этого протокола доступны просмотр и экспорт.", "This protocol supports inspection and export.");
        if (sample.Header.Length != sample.Data.Length)
            return UI("Длина захваченных байтов не совпадает с длиной IP-пакета.", "The captured length differs from the IP packet length.");
        if (sample.Header.Protocol == 6 && !PacketCodec.CanEditTcp(sample.Header, sample.Data.Length))
            return sample.Header.Version == 4 ? UI("В пакете есть опции IPv4. TCP-копия с такими опциями недоступна.", "This TCP packet has IPv4 options. Copy editing is unavailable.")
                : UI("В пакете есть расширения IPv6. TCP-копия с такими расширениями недоступна.", "This TCP packet has IPv6 extension headers. Copy editing is unavailable.");
        return "";
    }
    void EditPacket()
    {
        var sample=selectedPacket;if(sample==null)return;
        if (PacketEditReason(sample) is { Length: > 0 } reason) { Say(reason, true); return; }
        if (sample.Header.Protocol == 6) { EditTcpPacketCopy(sample); return; }
        var content = new StackPanel { Margin = new Thickness(18) };
        var dialog = CreatePacketEditorWindow(UI("Редактор UDP-копии", "UDP copy editor"), content, 680, 590);
        int source=sample.Header.SourcePort,destination=sample.Header.DestinationPort,ttl=sample.Header.HopLimit;byte[] edited=null;
        content.Children.Add(Tx(UI("Изменения применяются к копии с той же длиной данных. Сохранение пишет копию в файл. Отправка доступна только между локальными loopback-адресами.", "Edits apply to a copy of the same payload length. Saving writes the copy to a file. Sending is available only between loopback addresses."),13));
        Number(content,UI("Порт источника", "Source port"),source,1,65535,v=>source=(int)v);Number(content,UI("Порт назначения", "Destination port"),destination,1,65535,v=>destination=(int)v);Number(content,"TTL / hop limit",ttl,1,255,v=>ttl=(int)v);
        var hex=new TextBox{Text=Convert.ToHexString(sample.Data.AsSpan(sample.Header.PayloadOffset)),AcceptsReturn=true,TextWrapping=TextWrapping.Wrap,Height=100,MaxLength=140000};content.Children.Add(hex);var result=Tx("",12,false,"Sub");content.Children.Add(result);
        byte[] Validate(){byte[] payload=Convert.FromHexString(string.Concat(hex.Text.Where(c=>!char.IsWhiteSpace(c))));edited=PacketCodec.EditUdp(sample.Data,source,destination,ttl,payload);return edited;}
        Actions(content,("Validate / recalculate checksums",()=>{try{Validate();result.Text="Valid UDP draft · IPv4/IPv6 and UDP checksums recalculated";}catch(Exception e){result.Text=e.Message;}}),
            ("Save edited copy",()=>{try{var bytes=Validate();var save=new SaveFileDialog{Filter="Raw IP packet|*.bin"};if(save.ShowDialog()==true)File.WriteAllBytes(save.FileName,bytes);}catch(Exception e){result.Text=e.Message;}}),
            ("Send one edited UDP packet — LOOPBACK ONLY",()=>{try{byte[] bytes=Validate();if(!IPAddress.IsLoopback(IPAddress.Parse(sample.Header.Source))||!IPAddress.IsLoopback(IPAddress.Parse(sample.Header.Destination)))throw new InvalidOperationException("Replay is restricted to loopback source AND destination.");var address=sample.Address;if(!N.WinDivertHelperCalcChecksums(bytes,(uint)bytes.Length,ref address,0))throw new InvalidOperationException("Native checksum validation failed");var h=N.WinDivertOpen("false",0,0,0x8|0x10);if(h==new IntPtr(-1))throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());try{if(!N.WinDivertSend(h,bytes,(uint)bytes.Length,out var sent,ref address)||sent!=bytes.Length)throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());result.Text="One UDP packet reinjected on loopback.";}finally{N.WinDivertClose(h);}}catch(Exception e){result.Text=e.Message;}}));dialog.ShowDialog();
    }
    void AddFlowRule(FlowKey flow)
    {
        selectedFlow = flow;
        if (!S.TrafficRules.Any(r => r.Flow.Matches(flow))) {
            if (E.On) { Say(UI("Остановите эффекты перед добавлением потока.", "Stop effects before adding a target flow."), true); return; }
            try {
                var revised = S.TrafficRules.Append(new TrafficRule { Name = flow.ToString(), Flow = flow }).ToList();
                E.SetTrafficRules(S.UseLocalTestScope ? Array.Empty<TrafficRule>() : revised);
                S.TrafficRules = revised;
                Dirty();
            } catch (Exception error) { Say(error.Message, true); return; }
        }
        S.Tab = 11;
        BuildTab();
    }
    void BuildTrafficRules()
    {
        var card = Card(UI("Правила для соединений", "Connection rules"));
        card.Children.Add(Tx(UI("Правило применяется к конкретным адресам и портам. Воздействие начинается после запуска эффектов.",
            "Each rule targets specific endpoints. Effects apply after you start the engine."), 12, false, "Sub"));
        Actions(card,
            (UI("＋ Правило для соединения", "＋ New rule for a connection"), () => { pickingRuleFlow = true; S.Tab = 9; BuildTab(); }),
            (UI("Импорт", "Import"), ImportTrafficRules),
            (UI("Экспорт", "Export"), ExportTrafficRules));
        if (S.UseLocalTestScope && S.TrafficRules.Count > 0)
        {
            card.Children.Add(Tx(UI("Выбран локальный тест. Сохранённые правила пока вне охвата.",
                "Local test is selected. Saved rules are currently out of scope."), 12));
            var restore = Btn(UI("Вернуть охват по правилам", "Use saved flow rules"), () =>
            {
                if (E.On || busy || startingScenario || stoppingAll) return;
                E.SetTrafficRules(S.TrafficRules);
                S.UseLocalTestScope = false;
                Dirty();
                BuildTab();
            });
            restore.IsEnabled = !E.On && !busy && !startingScenario && !stoppingAll;
            card.Children.Add(restore);
        }

        if (S.TrafficRules.Count == 0) {
            card.Children.Add(Tx(UI("Правил пока нет. Выберите строку в «Соединениях» и нажмите «Правило для потока».",
                "No rules yet. Select a row in Connections and choose Flow rule."), 13));
            return;
        }

        var layout = new Grid { Margin = new Thickness(0, 6, 0, 0) };
        layout.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(225) });
        layout.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(12) });
        layout.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        card.Children.Add(layout);
        var list = new ListBox { MaxHeight = 365, HorizontalContentAlignment = HorizontalAlignment.Stretch };
        var editor = new StackPanel { MinWidth = 230 };
        layout.Children.Add(list);
        layout.Children.Add(editor);
        Grid.SetColumn(editor, 2);
        layout.SizeChanged += (_, e) => {
            // Keep the editor usable in the narrow window and at higher UI scale.
            bool compact = e.NewSize.Width < 690;
            layout.ColumnDefinitions[0].Width = compact ? new GridLength(0) : new GridLength(225);
            layout.ColumnDefinitions[1].Width = compact ? new GridLength(0) : new GridLength(12);
            Grid.SetColumnSpan(list, compact ? 3 : 1);
            Grid.SetRow(editor, compact ? 1 : 0);
            Grid.SetColumn(editor, compact ? 0 : 2);
            Grid.SetColumnSpan(editor, compact ? 3 : 1);
            editor.Margin = new Thickness(0, compact ? 12 : 0, 0, 0);
            list.MaxHeight = compact ? 123 : 365;
        };
        foreach (var candidate in S.TrafficRules) {
            var label = Tx(candidate.Name, 12);
            label.ToolTip = candidate.Flow.ToString();
            list.Items.Add(new ListBoxItem { Content = label, Tag = candidate });
        }
        void RenderRule()
        {
            editor.Children.Clear();
            ruleCounterText.Clear();
            if ((list.SelectedItem as ListBoxItem)?.Tag is not TrafficRule rule) return;
            selectedFlow = rule.Flow;
            void Commit() { E.SetTrafficRules(S.UseLocalTestScope ? Array.Empty<TrafficRule>() : S.TrafficRules); Dirty(); }
            editor.Children.Add(Tx(rule.Name, 16, true));
            editor.Children.Add(Tx(rule.Flow.ToString(), 11, false, "Sub"));
            Toggle(editor, UI("Правило включено", "Rule enabled"), rule.Enabled, v => { rule.Enabled = v; Commit(); });
            Toggle(editor, UI("Использовать текущие эффекты или сценарий", "Follow current effects or scenario"), rule.FollowScenario, v => { rule.FollowScenario = v; Commit(); });
            Actions(editor,
                (UI("Открыть пакеты", "Open packets"), () => { S.Tab = 10; BuildTab(); }),
                (UI("Добавить шаг сценария", "Add scenario step"), () => {
                    var clip = new ScenarioClip { Name = rule.Name, Start = editing.Length, Duration = 5, Effects = rule.Effects.Copy() };
                    Edit(() => editing.Clips.Add(clip));
                    rule.FollowScenario = true;
                    Commit();
                    Say(UI("Шаг добавлен. Поток будет использовать параметры сценария.", "Step added. This flow will follow the scenario."), false);
                    S.Tab = 5;
                    BuildTab();
                }));
            if (E.RuleStatistics.FirstOrDefault(s => s.Id == rule.Id) is { } counters) {
                var status = Tx(counters.Summary, 11, false, "Sub");
                ruleCounterText.Add((status, counters));
                editor.Children.Add(status);
            }
            EditTrafficDirections(editor, rule.Effects, () => { }, Commit);
        }
        list.SelectionChanged += (_, _) => RenderRule();
        list.SelectedIndex = Math.Max(0, S.TrafficRules.FindIndex(r => selectedFlow != null && r.Flow.Matches(selectedFlow)));
    }

    void ExportTrafficRules()
    {
        var dialog = new SaveFileDialog { Filter = UI("Правила трафика JSON", "Traffic rules JSON") + "|*.zxcrules" };
        if (dialog.ShowDialog(this) != true) return;
        try { File.WriteAllText(dialog.FileName, JsonSerializer.Serialize(S.TrafficRules, ModelJson.Options)); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Say(e.Message, true); }
    }

    void ImportTrafficRules()
    {
        if (E.On) { Say(UI("Сначала остановите движок эффектов.", "Stop the impairment engine first."), true); return; }
        var dialog = new OpenFileDialog { Filter = UI("Правила трафика JSON", "Traffic rules JSON") + "|*.zxcrules" };
        if (dialog.ShowDialog(this) != true) return;
        try {
            if (new FileInfo(dialog.FileName).Length > 8 * 1024 * 1024) throw new ArgumentException(UI("Файл правил слишком велик.", "Rule file exceeds the size limit."));
            var rules = JsonSerializer.Deserialize<List<TrafficRule>>(File.ReadAllText(dialog.FileName), ModelJson.Options) ?? new();
            foreach (var rule in rules)
                if (rule?.Flow == null || !DriverChecks.Compile(rule.Flow.Filter, out _)) throw new ArgumentException(UI("Недопустимый фильтр.", "Invalid flow filter."));
            if (S.TrafficRules.Count > 0 && MessageBox.Show(this,
                UI("Заменить текущие правила импортированными?", "Replace current rules with the imported rules?"),
                UI("Импорт правил", "Import rules"), MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes) return;
            E.SetTrafficRules(S.UseLocalTestScope ? Array.Empty<TrafficRule>() : rules);
            S.TrafficRules = rules;
            Dirty();
            BuildTab();
        } catch (Exception e) { Say(e.Message, true); }
    }
    void BuildStreamEditor()
    {
        var card = Card(UI("Локальный TCP-прокси", "Local TCP proxy"));
        var editor = new StackPanel { MaxWidth = 700, HorizontalAlignment = HorizontalAlignment.Left };
        card.Children.Add(editor);
        editor.Children.Add(Tx(UI("Клиент подключается к входному порту на 127.0.0.1. Прокси заменяет байты запроса и передаёт его на порт локального сервера. Ответы проходят без изменений. Используйте тестовый протокол без шифрования.",
            "Connect the client to the listening port on 127.0.0.1. The proxy replaces request bytes and forwards them to the local server port. Replies pass through unchanged. Use a plaintext test protocol."), 13, false, "Sub"));
        var source = proxySourceFlow;
        proxySourceFlow = null;
        int listen = 18080, upstream = 18081;
        if (source != null)
        {
            editor.Children.Add(Tx(UI("Выбранное соединение: ", "Selected connection: ") + source, 12, false, "Sub"));
            if (source.Protocol == 6 && source.RemoteAddress == "127.0.0.1" && source.RemotePort > 0)
            {
                upstream = source.RemotePort;
                if (upstream == listen) listen++;
            }
        }
        var ports = new WrapPanel { Margin = new Thickness(0, 8, 0, 0) }; editor.Children.Add(ports);
        Number(CompactField(ports, 158), UI("Входной порт", "Listening port"), listen, 1024, 65535, v => listen = (int)v);
        Number(CompactField(ports, 158), UI("Порт локального сервера", "Local server port"), upstream, 1, 65535, v => upstream = (int)v);
        var bytes = new WrapPanel(); editor.Children.Add(bytes);
        TextBox Hex(string label)
        {
            var field = CompactField(bytes, 258);
            field.Children.Add(Tx(label, 12, false, "Sub"));
            var box = new TextBox { MinHeight = 34, MaxHeight = 110, TextWrapping = TextWrapping.Wrap, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, FontFamily = new FontFamily("Consolas") };
            field.Children.Add(box);
            return box;
        }
        var find = Hex(UI("Найти байты (hex)", "Find bytes (hex)"));
        var replace = Hex(UI("Заменить на (hex, пусто = удалить)", "Replace with (hex, empty = delete)"));
        byte[] Parse(TextBox box) => Convert.FromHexString(string.Concat(box.Text.Where(c => !char.IsWhiteSpace(c))));
        Actions(editor,
            (UI("Запустить прокси", "Start proxy"), () =>
            {
                try { streamProxy.Start(listen, upstream, Parse(find), Parse(replace)); }
                catch (Exception error) { Say(error.Message, true); }
            }),
            (UI("Остановить прокси", "Stop proxy"), async () => await streamProxy.StopAsync()),
            (UI("Открыть соединения →", "Open connections →"), () => { S.Tab = 9; BuildTab(); Dirty(); }));
        editor.Children.Add(Tx(UI("Сеансы прокси", "Proxy sessions"), 14, true));
        proxyStatus = Tx(streamProxy.Status, 12, false, "Sub"); editor.Children.Add(proxyStatus);
    }
}
