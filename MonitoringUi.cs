using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;

partial class Win
{
    readonly SystemMonitor machineMonitor = new();
    readonly OverlayProbe overlayProbe = new();
    readonly Dictionary<MonitorGroups, MonitorCard> monitorCards = new();
    readonly DispatcherTimer monitorRender = new(DispatcherPriority.Background) { Interval = TimeSpan.FromSeconds(1) };
    NetworkOverlay networkOverlay;
    Expander overlaySettingsExpander;
    ComboBox overlayTargets;
    TextBlock overlayHelp;
    TextBox monitorPidEditor;
    Sw overlayLockSwitch;
    Sld overlayOpacitySlider;
    TextBlock overlayOpacityLabel;
    bool processPickerOpening;
    int monitorProcessId;
    bool closingMonitoring;

    sealed class MonitorCard
    {
        public TextBlock Value, Source;
        public MonitoringChart Chart;
        public ComboBox Devices;
        public MonitorDevice[] LastDevices = Array.Empty<MonitorDevice>();
        public bool UpdatingDevices;
    }

    string MachinePageName => L.I == 2 ? "Пекарня" : UI("Мониторинг", "System monitor");

    void InitMonitoring()
    {
        S.Monitoring ??= new();
        S.NetworkOverlay ??= new();
        S.TrafficLayout ??= new();
        S.NetworkOverlay.Target ??= "gateway";
        S.NetworkOverlay.GraphWindows ??= new();
        monitorRender.Tick += (_, _) => { if (!SmoothWheel.Busy) RefreshMonitorCards(); };
        IsVisibleChanged += (_, _) => SyncMonitoring();
        StateChanged += (_, _) => SyncMonitoring();
    }

    void ClearMonitorPage()
    {
        monitorCards.Clear();
        overlayHelp = null;
        monitorPidEditor = null;
        overlayLockSwitch = null;
        overlayOpacitySlider = null;
        overlayOpacityLabel = null;
        overlaySettingsExpander = null;
        overlayTargets = null;
        monitorRender.Stop();
    }

    void SyncMonitoring()
    {
        if (closingMonitoring) return;
        bool mainVisible = IsVisible && WindowState != WindowState.Minimized;
        bool mainDemand = mainVisible && S.Tab == 13;
        bool overlayDemand = networkOverlay?.IsVisible == true;
        var groups = mainDemand ? MonitorGroups.All : MonitorGroups.None;
        if (overlayDemand && S.NetworkOverlay.Rates) groups |= MonitorGroups.Network;
        if (overlayDemand && S.NetworkOverlay.Process) groups |= MonitorGroups.Process;
        if (overlayDemand) groups |= S.NetworkOverlay.Graphs;
        groups = S.Monitoring.Enabled ? groups & S.Monitoring.Groups : MonitorGroups.None;
        machineMonitor.Configure(groups, S.Monitoring.DiskId, S.Monitoring.InterfaceId, monitorProcessId);
        traffic.SetInventoryDemand(runner.Running || mainVisible && (S.Tab is 9 or 10) || (groups & MonitorGroups.Process) != 0 && monitorProcessId > 0);
        overlayProbe.Configure(overlayDemand && S.NetworkOverlay.Ping ? S.NetworkOverlay.Target : "", S.PingEvery);
        if (mainDemand && monitorCards.Count > 0)
        {
            RefreshMonitorCards();
            if (S.Monitoring.Enabled && S.Monitoring.Groups != MonitorGroups.None) monitorRender.Start();
            else monitorRender.Stop();
        }
        else monitorRender.Stop();
        RefreshOverlay();
    }

    void SaveUiOptions()
    {
        if (closingMonitoring) return;
        saveT.Stop();
        saveT.Start();
    }

    void OpenProcessMonitor(int pid)
    {
        monitorProcessId = Math.Max(0, pid);
        S.Tab = 13;
        BuildTab();
        SaveUiOptions();
        monitorCards.GetValueOrDefault(MonitorGroups.Process)?.Value.BringIntoView();
    }

    void BuildMonitoringPage()
    {
        flow.MinW = Math.Min(flow.MinW, 360);
        var control = Card(UI("Сбор показателей", "Data collection"));
        Toggle(control, UI("Мониторинг включён", "Enable system monitoring"), S.Monitoring.Enabled, value =>
        {
            S.Monitoring.Enabled = value;
            SyncMonitoring();
            SaveUiOptions();
        });
        control.Children.Add(Tx(UI("Активные источники опрашиваются примерно раз в секунду, пока открыта эта страница или запрашивающий их оверлей.",
            "Active sources sample about once per second while this page or an overlay that needs them is visible."), 11, false, "Sub"));
        Actions(control, (UI("Справка о метриках", "Metric definitions"), ShowMonitoringHelp),
            (UI("Сброс размеров окна", "Reset window size"), ResetMainWindow));
        foreach (var group in SystemMonitor.Groups) AddMonitorCard(group);
        SyncMonitoring();
    }

    void ResetMainWindow()
    {
        WindowState = WindowState.Normal;
        var area = SystemParameters.WorkArea;
        var bounds = StudioBounds.Restore(area.Left + (area.Width - 1380) / 2, area.Top + (area.Height - 880) / 2,
            1380, 880, MinWidth, MinHeight, area);
        Width = bounds.Width;
        Height = bounds.Height;
        Left = bounds.Left;
        Top = bounds.Top;
        SaveBounds();
    }

    void AddMonitorCard(MonitorGroups group)
    {
        var content = Card(GroupLabel(group));
        Toggle(content, UI("Мониторинг", "Monitoring"), S.Monitoring.Groups.HasFlag(group), value =>
        {
            if (value) S.Monitoring.Groups |= group;
            else S.Monitoring.Groups &= ~group;
            SyncMonitoring();
            SaveUiOptions();
        });
        var card = monitorCards[group] = new MonitorCard();
        if (group is MonitorGroups.Disk or MonitorGroups.Network)
        {
            var device = new ComboBox { DisplayMemberPath = nameof(MonitorDevice.Name), Margin = new Thickness(0, 4, 0, 7),
                HorizontalAlignment = HorizontalAlignment.Left, MinWidth = 165, MaxWidth = 360 };
            card.Devices = device;
            device.SelectionChanged += (_, _) =>
            {
                if (card.UpdatingDevices || device.SelectedItem is not MonitorDevice selected) return;
                if (group == MonitorGroups.Disk) S.Monitoring.DiskId = selected.Id;
                else S.Monitoring.InterfaceId = selected.Id;
                SyncMonitoring();
                SaveUiOptions();
            };
            content.Children.Add(device);
        }
        if (group == MonitorGroups.Process)
        {
            var actions = new WrapPanel { Margin = new Thickness(0, 4, 0, 6) };
            var pid = monitorPidEditor = new TextBox { Width = 85, Margin = new Thickness(0, 0, 6, 0), Text = monitorProcessId > 0 ? monitorProcessId.ToString() : "",
                ToolTip = UI("PID выбранного процесса", "Selected process PID") };
            actions.Children.Add(pid);
            void Select()
            {
                if (!int.TryParse(pid.Text, out int id) || id < 1)
                {
                    Say(UI("Укажите положительный PID.", "Enter a positive process ID."), true);
                    return;
                }
                SetMonitorProcess(id);
            }
            pid.KeyDown += (_, e) => { if (e.Key == Key.Enter) Select(); };
            actions.Children.Add(Btn(UI("Наблюдать PID", "Monitor PID"), Select));
            var connections = Btn(UI("Выбрать процесс…", "Choose process…"), () => ChooseMonitorProcess(this));
            connections.Margin = new Thickness(6, 0, 0, 0);
            actions.Children.Add(connections);
            content.Children.Add(actions);
        }
        card.Value = Tx("", 15, true);
        card.Source = Tx("", 11, false, "Sub");
        card.Chart = new MonitoringChart { Height = 103, Margin = new Thickness(0, 9, 0, 5) };
        content.Children.Add(card.Value);
        content.Children.Add(card.Chart);
        content.Children.Add(card.Source);
        if (group == MonitorGroups.Process)
            content.Children.Add(Tx(AttributionHint, 11, false, "Sub"));
    }

    void SetMonitorProcess(int id)
    {
        monitorProcessId = id;
        if (monitorPidEditor?.IsLoaded == true) monitorPidEditor.Text = id.ToString();
        SyncMonitoring();
    }

    async void ChooseMonitorProcess(Window owner)
    {
        if (processPickerOpening) return;
        processPickerOpening = true;
        try
        {
            var processes = await System.Threading.Tasks.Task.Run(ReadMonitorProcessChoices).ConfigureAwait(false);
            await Dispatcher.InvokeAsync(() =>
            {
                if (!closingMonitoring && owner.IsVisible) ShowMonitorProcessPicker(owner, processes);
            });
        }
        catch (Exception error) when (error is InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            if (!Dispatcher.HasShutdownStarted)
                await Dispatcher.InvokeAsync(() =>
                {
                    if (!closingMonitoring) Say(UI("Не удалось открыть список процессов.", "Could not open the process list."), true);
                });
        }
        catch (OperationCanceledException) when (Dispatcher.HasShutdownStarted) { }
        finally
        {
            if (!Dispatcher.HasShutdownStarted) await Dispatcher.InvokeAsync(() => processPickerOpening = false);
        }
    }

    static (int pid, string name)[] ReadMonitorProcessChoices()
    {
        var items = new List<(int pid, string name)>();
        foreach (var process in System.Diagnostics.Process.GetProcesses())
            using (process) {
                try { if (process.Id > 0) items.Add((process.Id, process.ProcessName)); }
                catch (InvalidOperationException) { }
                catch (System.ComponentModel.Win32Exception) { }
            }
        return items.OrderBy(item => item.name, StringComparer.CurrentCultureIgnoreCase).ThenBy(item => item.pid).ToArray();
    }

    void ShowMonitorProcessPicker(Window owner, (int pid, string name)[] processes)
    {
        var panel = new DockPanel { Margin = new Thickness(16) };
        var dialog = new Window { Title = UI("Выбрать процесс для мониторинга", "Choose a process to monitor"), Owner = owner,
            Width = 440, Height = 495, MinWidth = 340, MinHeight = 300, WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Content = panel, ShowInTaskbar = false, Topmost = owner.Topmost };
        dialog.Resources.MergedDictionaries.Add(Resources);
        dialog.SetResourceReference(BackgroundProperty, "Bg");
        var query = new TextBox { ToolTip = UI("Имя процесса или PID", "Process name or PID"), Margin = new Thickness(0, 0, 0, 8) };
        DockPanel.SetDock(query, Dock.Top); panel.Children.Add(query);
        var list = new ListBox();
        var apply = Btn(UI("Наблюдать выбранный процесс", "Monitor selected process"), Select);
        DockPanel.SetDock(apply, Dock.Bottom); panel.Children.Add(apply);
        panel.Children.Add(list);
        void Filter()
        {
            list.ItemsSource = processes.Where(item => (item.name + " " + item.pid).Contains(query.Text.Trim(), StringComparison.OrdinalIgnoreCase))
                .Select(item => new ListBoxItem { Content = $"{item.name}  ·  PID {item.pid}", Tag = item.pid }).ToArray();
            list.SelectedIndex = list.Items.Count > 0 ? 0 : -1;
        }
        void Select()
        {
            if (list.SelectedItem is not ListBoxItem { Tag: int id }) return;
            SetMonitorProcess(id);
            dialog.DialogResult = true;
        }
        query.TextChanged += (_, _) => Filter();
        query.KeyDown += (_, e) => { if (e.Key == Key.Enter) Select(); };
        list.MouseDoubleClick += (_, _) => Select();
        list.SelectionChanged += (_, _) => apply.IsEnabled = list.SelectedIndex >= 0;
        Filter(); dialog.ShowDialog();
    }

    string AttributionHint => UI("Для части сетевого трафика не удаётся установить процесс. Такой трафик отображается отдельно как «Не определён».",
        "Some network traffic cannot be assigned to a process. It is reported separately as Unassigned.");

    void RefreshMonitorCards()
    {
        foreach (var (group, card) in monitorCards)
        {
            MonitorReading reading = machineMonitor.Get(group);
            bool stale = reading.State == MonitorState.Available && DateTimeOffset.UtcNow - reading.Timestamp > TimeSpan.FromSeconds(5);
            string value = reading.State == MonitorState.Available && !stale ? MonitorValue(group, reading) :
                stale ? UI("Данные устарели", "Sample is stale") : MonitorStateLabel(reading.State);
            if (card.Value.Text != value) card.Value.Text = value;
            string age = reading.State == MonitorState.Available ? $" · {reading.Timestamp.ToLocalTime():HH:mm:ss}" : "";
            string interval = reading.IntervalSeconds is double span ? $" · Δ {span:0.0} s" : "";
            string source = reading.Source + interval + age;
            card.Source.ToolTip = string.IsNullOrEmpty(reading.Detail) ? null : reading.Detail;
            if (group == MonitorGroups.Process && monitorProcessId == 0 && reading.State == MonitorState.NoData)
                source = UI("Выберите процесс в соединениях или укажите PID.", "Choose a process in Connections or enter a PID.");
            if (group == MonitorGroups.Process && monitorProcessId > 0 && reading.State is MonitorState.Available or MonitorState.WarmingUp)
                source += "\n" + CapturedProcessText(monitorProcessId);
            if (group == MonitorGroups.Temperature)
                source += "\n" + UI("Бета · GPU через установленный NVIDIA NVML. Температура пакета CPU недоступна.",
                    "Beta · GPU from installed NVIDIA NVML. CPU package temperature is unavailable.");
            if (card.Source.Text != source) card.Source.Text = source;
            if (ChartInViewport(card.Chart, sv)) SetMetricChart(group, card.Chart, reading);
            if (card.Devices != null) UpdateDevices(group, card);
        }
    }

    internal static bool ChartInViewport(FrameworkElement chart, ScrollViewer viewport)
    {
        if (chart.ActualHeight == 0 || !viewport.IsAncestorOf(chart)) return true;
        var bounds = chart.TransformToAncestor(viewport).TransformBounds(new Rect(chart.RenderSize));
        return bounds.Bottom >= 0 && bounds.Top <= viewport.ActualHeight;
    }

    void UpdateDevices(MonitorGroups group, MonitorCard card)
    {
        var list = machineMonitor.Devices(group);
        var id = group == MonitorGroups.Disk ? S.Monitoring.DiskId : S.Monitoring.InterfaceId;
        card.Devices.IsEnabled = list.Length > 0;
        if (card.LastDevices.SequenceEqual(list) && card.Devices.ItemsSource != null) return;
        card.LastDevices = list;
        var automatic = new MonitorDevice("", UI("Автовыбор", "Auto selection"));
        var current = list.FirstOrDefault(d => d.Id == id);
        if (current == null && !string.IsNullOrEmpty(id)) current = new(id, UI("Выбранное устройство недоступно", "Selected device unavailable"));
        var items = new[] { automatic }.Concat(list);
        if (current != null && !list.Contains(current)) items = items.Append(current);
        card.UpdatingDevices = true;
        card.Devices.ItemsSource = items.ToArray();
        card.Devices.SelectedItem = current ?? automatic;
        card.UpdatingDevices = false;
    }

    string GroupLabel(MonitorGroups group) => group switch
    {
        MonitorGroups.Cpu => UI("Процессор", "CPU"),
        MonitorGroups.Ram => UI("Оперативная память", "Physical memory"),
        MonitorGroups.Disk => UI("Физический диск", "Physical disk"),
        MonitorGroups.Network => UI("Сетевой интерфейс", "Network interface"),
        MonitorGroups.Temperature => UI("Температуры · Бета", "Temperatures · Beta"),
        _ => UI("Выбранный процесс", "Selected process")
    };

    string MonitorStateLabel(MonitorState state) => state switch
    {
        MonitorState.Disabled => UI("Отключено", "Disabled"),
        MonitorState.WarmingUp => UI("Ожидание отсчёта", "Waiting for sample"),
        MonitorState.Unsupported => UI("Не поддерживается", "Unsupported"),
        MonitorState.Error => UI("Ошибка источника", "Source error"),
        MonitorState.RetryLimit => UI("Опрос остановлен. Переключите источник для повтора.", "Polling stopped. Toggle the source to retry."),
        MonitorState.ProcessExited => UI("Процесс завершён", "Process exited"),
        _ => UI("Нет данных", "No data")
    };

    string MissingMetric => UI("Нет данных", "Unavailable");
    string Metric(double? value, string unit) => value is double n ? $"{n:0.0} {unit}" : MissingMetric;
    string Bytes(double? value) => value is double n ? $"{n / 1073741824:0.00} GiB" : MissingMetric;
    string Rate(double? value) => value is double n ? $"{n:0} B/s ({n / 1024:0.0} KiB/s)" : MissingMetric;

    string MonitorValue(MonitorGroups group, MonitorReading r) => group switch
    {
        MonitorGroups.Cpu => Metric(r.CpuPercent, "%"),
        MonitorGroups.Ram => $"{Bytes(r.MemoryUsedBytes)} {UI("занято", "used")} · {Bytes(r.MemoryAvailableBytes)} {UI("доступно", "available")}\n{UI("Всего", "Total")} {Bytes(r.MemoryTotalBytes)}",
        MonitorGroups.Disk => $"{r.DeviceName}\n{UI("Чтение", "Read")} {Rate(r.DiskReadBytesPerSecond)}\n{UI("Запись", "Write")} {Rate(r.DiskWriteBytesPerSecond)}\n{UI("Активность", "Activity")} {Metric(r.DiskActivePercent, "%")}",
        MonitorGroups.Network => $"{r.DeviceName}\n↓ {Rate(r.NetworkReceiveBytesPerSecond)}\n↑ {Rate(r.NetworkSendBytesPerSecond)}",
        MonitorGroups.Temperature => $"GPU · {r.DeviceName}\n{Metric(r.GpuTemperatureCelsius, "°C")}",
        _ => $"{r.DeviceName} · PID {monitorProcessId}\nCPU {Metric(r.CpuPercent, "%")} · {UI("рабочий набор", "working set")} {Bytes(r.MemoryUsedBytes)}\nI/O {UI("чтение", "read")} {Rate(r.ProcessReadBytesPerSecond)}\nI/O {UI("запись", "write")} {Rate(r.ProcessWriteBytesPerSecond)}\nI/O {UI("прочее", "other")} {Rate(r.ProcessOtherBytesPerSecond)}"
    };

    void SetMetricChart(MonitorGroups group, MonitoringChart chart, MonitorReading reading)
    {
        if (!chart.NeedsSystemSample(reading)) return;
        var history = machineMonitor.History(group);
        MetricTrace Trace(string name, string brush, Func<MonitorReading, double?> value) =>
            new(name, brush, history.Select(r => (r.Timestamp, value(r))).ToArray());
        var (traces, units, scale) = group switch
        {
            MonitorGroups.Cpu => (new[] { Trace("CPU", "Accent", r => r.CpuPercent) }, "%", (double?)100),
            MonitorGroups.Ram => (new[] { Trace(UI("Занято", "Used"), "Accent", r => r.MemoryUsedBytes / 1073741824), Trace(UI("Доступно", "Available"), "Accent2", r => r.MemoryAvailableBytes / 1073741824) }, "GiB", null),
            MonitorGroups.Disk => (new[] { Trace(UI("Чтение", "Read"), "Accent", r => r.DiskReadBytesPerSecond / 1024), Trace(UI("Запись", "Write"), "Accent2", r => r.DiskWriteBytesPerSecond / 1024) }, "KiB/s", null),
            MonitorGroups.Network => (new[] { Trace("↓", "Accent", r => r.NetworkReceiveBytesPerSecond / 1024), Trace("↑", "Accent2", r => r.NetworkSendBytesPerSecond / 1024) }, "KiB/s", null),
            MonitorGroups.Temperature => (new[] { Trace("GPU", "Accent", r => r.GpuTemperatureCelsius) }, "°C", null),
            _ => (new[] { Trace("CPU", "Accent", r => r.CpuPercent) }, "%", (double?)100)
        };
        chart.Update(traces, units, MissingMetric, scale);
    }

    string CapturedProcessText(int pid)
    {
        var p = traffic.ProcessTraffic(pid);
        return p.Measured ? UI("Захваченный IP-трафик PID", "Captured IP traffic for PID") +
            $" {pid} · ↓ {Rate(p.RatesAvailable ? p.DownloadBps : null)} · ↑ {Rate(p.RatesAvailable ? p.UploadBps : null)} · {p.Packets:N0} {UI("пакетов", "packets")}" :
            UI("Захваченный IP-трафик PID: нет данных", "Captured IP traffic for PID: unavailable");
    }

    void ShowMonitoringHelp()
    {
        var help = Tx(UI(
            "CPU: занятое время логических процессоров. RAM: физическая память. Диск: байты и время занятости выбранного физического диска.\n\nСетевой интерфейс: счётчики Windows за фактический интервал. Процесс: CPU как доля всей машины, рабочий набор и общий I/O Windows, включая операции вне диска.\n\nПроцессная сеть: IP-байты, наблюдавшиеся в захвате и сопоставленные с таблицами владельцев Windows. Это отдельный объём относительно счётчиков интерфейса. Loopback учитывается с точки зрения обоих концов, поэтому их нельзя складывать. ",
            "CPU is busy time across logical processors. RAM is physical memory. Disk is the selected physical disk's byte deltas and busy time.\n\nInterface rates use Windows counters over the actual sample interval. Process CPU is a share of total machine capacity, memory is the working set, and Windows process I/O includes operations outside the disk.\n\nProcess network rates cover captured IP bytes matched to Windows owner tables. They use a different scope than interface counters. Loopback appears at each endpoint and should not be summed. ") + AttributionHint +
            UI("\n\nRTT — круговой ICMP. Jitter — среднее абсолютное изменение между соседними успешными отсчётами. Потери — доля отправленных проб без успешного ответа. Ошибки определения цели исключаются.", "\n\nRTT is the ICMP round trip. Jitter is the mean absolute change between adjacent successful samples. Loss is the share of sent probes without a successful reply. Target resolution errors are excluded."), 14);
        help.Margin = new Thickness(22);
        new Window { Owner = this, Title = UI("Источники показателей", "Metric sources"), Width = 660, Height = 480, MinWidth = 350, MinHeight = 230,
            WindowStartupLocation = WindowStartupLocation.CenterOwner, Resources = Resources, Background = ResourceBrush("Bg"),
            Content = new ScrollViewer { Content = help, VerticalScrollBarVisibility = ScrollBarVisibility.Auto } }.ShowDialog();
    }

    void StopMonitoringUi()
    {
        closingMonitoring = true;
        monitorRender.Stop();
        networkOverlay?.Close();
        overlayProbe.Dispose();
        machineMonitor.Dispose();
    }
}
