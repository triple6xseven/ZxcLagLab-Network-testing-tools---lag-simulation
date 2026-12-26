using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

partial class Win
{
    const int OverlayHotkeyTag = -2;
    void ToggleNetworkOverlay()
    {
        if (networkOverlay != null)
        {
            networkOverlay.Close();
            return;
        }
        var opened = new NetworkOverlay(S.NetworkOverlay, () => { UpdateOverlayPlacementControls(); SaveUiOptions(); },
            RefreshOverlay, L.I == 1, Flip, () => StopScenario(true), ChooseMonitorProcess);
        networkOverlay = opened;
        S.NetworkOverlay.WasOpen = true;
        opened.Closed += (_, _) =>
        {
            if (networkOverlay == opened) networkOverlay = null;
            if (!closingMonitoring) { S.NetworkOverlay.WasOpen = false; SaveUiOptions(); }
            SyncMonitoring();
            UpdateShellState();
        };
        opened.Show();
        SyncMonitoring();
        UpdateShellState();
        SaveUiOptions();
    }

    void CardOverlayShortcut()
    {
        var card = Card(UI("Оверлей", "Overlay"));
        Actions(card, (UI("Настройки оверлея →", "Overlay settings →"), OpenOverlaySettings));
    }

    void OpenOverlaySettings()
    {
        if (S.Tab != 7) OpenGuidePage(7);
        if (overlaySettingsExpander == null) return;
        overlaySettingsExpander.IsExpanded = true;
        overlaySettingsExpander.BringIntoView();
    }

    void BuildOverlaySettings(StackPanel panel)
    {
        var p = panel;
        var settings = S.NetworkOverlay;
        overlayHelp = Tx("", 11, false, "Sub");
        p.Children.Add(overlayHelp);
        Actions(p, (UI("Показать / скрыть", "Show / hide"), ToggleNetworkOverlay),
            (UI("Сбросить размеры и положение", "Reset size and position"), () =>
            {
                var defaults = new NetworkOverlayPreferences();
                settings.Left = settings.Top = null;
                settings.Width = defaults.Width;
                settings.Height = defaults.Height;
                if (networkOverlay != null)
                {
                    networkOverlay.Close();
                    ToggleNetworkOverlay();
                }
                SaveUiOptions();
            }));

        Button shortcut = null;
        shortcut = Btn("", () => BeginCap(shortcut, bind =>
        {
            if (Owner(bind, S.OverlayBind, false) is { } owner) { Say(string.Format(L.T("msg.bindused"), owner), true); return; }
            S.OverlayBind = bind;
            SyncHotkeys(); Dirty(); Refresh();
        }));
        shortcut.MouseRightButtonUp += (_, e) => { e.Handled = true; S.OverlayBind = new Bind(); SyncHotkeys(); Dirty(); Refresh(); };
        shortcut.ToolTip = UI("Нажмите, чтобы назначить клавишу показа и скрытия. Правый клик очищает бинд.",
            "Click to set a show/hide shortcut. Right-click to clear it.");
        void RefreshShortcut() => shortcut.Content = cap && capBtn == shortcut ? L.T("bind.press") :
            UI("Показать / скрыть · ", "Show / hide · ") + (S.OverlayBind is { Empty: false } bind
                ? BindText(bind) + (IsLoaded && !Hotkey.IsRegistered(OverlayHotkeyTag) ? UI(" · недоступен", " · unavailable") : "")
                : UI("назначить бинд", "set shortcut"));
        p.Children.Add(shortcut);
        refresh.Add(RefreshShortcut);
        RefreshShortcut();

        Sw Option(string text, bool selected, Action<bool> set)
        {
            return Toggle(p, text, selected, value =>
            {
                set(value);
                networkOverlay?.ApplyPreferences();
                SyncMonitoring();
                SaveUiOptions();
            });
        }
        var dimControls = new WrapPanel();
        var dim = Option(UI("Автопрозрачность оверлея", "Dim overlay when idle"), settings.AutoDim, v =>
        {
            settings.AutoDim = v;
            dimControls.IsEnabled = v;
        });
        dim.ToolTip = UI("При наведении возвращается обычная непрозрачность. Графики продолжают обновляться.", "Hover to restore normal opacity. Charts keep updating.");
        var dimHint = Tx(UI("В простое оверлей становится прозрачнее. Наведите мышь, чтобы вернуть обычную непрозрачность.",
            "The overlay becomes more transparent when idle. Hover to restore normal opacity."), 11, false, "Sub");
        p.Children.Add(dimHint);
        dimControls.IsEnabled = settings.AutoDim;
        p.Children.Add(dimControls);
        Number(CompactField(dimControls, 190), UI("Задержка, с", "Delay, s"), settings.IdleSeconds, 1, 60, v =>
        {
            settings.AutoDimSeconds = v;
            networkOverlay?.ApplyPreferences();
            SaveUiOptions();
        });
        Number(CompactField(dimControls, 240), UI("В простое, % от обычной", "Idle opacity, % of normal"), settings.IdlePercent, 10, 100, v =>
        {
            settings.AutoDimPercent = v;
            networkOverlay?.ApplyPreferences();
            SaveUiOptions();
        });
        Option(UI("Состояние движка и заданная задержка", "Engine state and configured delay"), settings.Engine, v => settings.Engine = v);
        Option(UI("ICMP RTT до цели", "Target ICMP RTT"), settings.Ping, v => settings.Ping = v);
        Option(UI("Графики RTT, jitter и потерь проб", "RTT, jitter and probe loss charts"), settings.Charts, v => settings.Charts = v);
        Option(UI("Скорость сетевого интерфейса", "Interface traffic rates"), settings.Rates, v => settings.Rates = v);
        Option(UI("Счётчики движка", "Engine counters"), settings.Counters, v => settings.Counters = v);
        Option(UI("Наблюдение за процессом · CPU, память, I/O и сеть", "Process monitoring · CPU, memory, I/O and network"), settings.Process, v => settings.Process = v);
        Option(UI("Кнопки эффектов и полного стопа", "Effects and Stop all controls"), settings.Controls, v => settings.Controls = v);
        Option(UI("Время, выбранный поток и события", "Clock, selected flow and events"), settings.Activity, v => settings.Activity = v);
        Option(UI("Домены из наблюдавшихся UDP DNS-запросов", "Domains from observed UDP DNS queries"), settings.Dns, v => settings.Dns = v);
        p.Children.Add(Tx(UI("Виджеты, положение и видимость сохраняются автоматически.", "Widgets, position and visibility are saved automatically."), 11, false, "Sub"));
        var intervals = new WrapPanel();
        p.Children.Add(intervals);
        Number(CompactField(intervals, 195), UI("Интервал графика RTT, с", "RTT chart window, s"), settings.RttWindow, 10, 120, v => { settings.RttWindow = v; SyncMonitoring(); SaveUiOptions(); });
        Number(CompactField(intervals, 195), UI("Интервал графика потерь, с", "Loss chart window, s"), settings.LossWindow, 10, 120, v => { settings.LossWindow = v; SyncMonitoring(); SaveUiOptions(); });
        var selection = new Flow { MinW = 255, Gap = 10, Anim = false };
        p.Children.Add(selection);
        foreach (var group in SystemMonitor.Groups) {
            var graph = new StackPanel();
            selection.Children.Add(WorkspacePanel(graph));
            Toggle(graph, GroupLabel(group), settings.Graphs.HasFlag(group), v => {
                if (v) settings.Graphs |= group; else settings.Graphs &= ~group;
                SyncMonitoring(); SaveUiOptions();
            });
            Number(graph, UI("Интервал графика, с", "Chart window, s"), settings.GraphWindows.GetValueOrDefault(group, 60), 10, 120, v => {
                settings.GraphWindows[group] = v; SyncMonitoring(); SaveUiOptions();
            });
        }

        p.Children.Add(Tx(UI("Цель ICMP", "ICMP target"), 12, true));
        var servers = S.Pings.ToArray();
        var targets = overlayTargets = new ComboBox { ItemsSource = servers.Select(x => $"{x.Name} · {x.Host}").ToArray(),
            HorizontalAlignment = HorizontalAlignment.Left, MinWidth = 185, MaxWidth = 340, Margin = new Thickness(0, 4, 0, 4) };
        targets.SelectedIndex = Array.FindIndex(servers, x => string.Equals(x.Host, settings.Target, StringComparison.OrdinalIgnoreCase));
        p.Children.Add(targets);
        var address = new TextBox { Text = settings.Target, Width = 200, Margin = new Thickness(0, 0, 6, 4) };
        void ApplyAddress()
        {
            string host = address.Text.Trim();
            if (!host.Equals("gateway", StringComparison.OrdinalIgnoreCase) && Uri.CheckHostName(host) == UriHostNameType.Unknown)
            {
                Say(UI("Укажите IP-адрес или имя узла для ICMP.", "Enter an IP address or hostname for ICMP."), true);
                return;
            }
            settings.Target = host;
            overlayProbe.Configure("", S.PingEvery);
            SyncMonitoring();
            SaveUiOptions();
        }
        targets.SelectionChanged += (_, _) =>
        {
            if (targets.SelectedIndex < 0) return;
            var chosen = servers[targets.SelectedIndex];
            address.Text = chosen.Host;
            ApplyAddress();
        };
        address.KeyDown += (_, e) => { if (e.Key == Key.Enter) ApplyAddress(); };
        var targetRow = new WrapPanel();
        targetRow.Children.Add(address);
        var apply = Btn(UI("Установить адрес", "Set address"), ApplyAddress);
        apply.Margin = new Thickness(0, 0, 0, 4);
        targetRow.Children.Add(apply);
        p.Children.Add(targetRow);
        p.Children.Add(Tx(UI("Можно выбрать цель из раздела «Пинг» или ввести адрес. Результат измеряется в обе стороны суммарно.",
            "Use a target from Ping or enter an address. Each sample measures the complete round trip."), 11, false, "Sub"));
        Option(UI("Поверх окон", "Always on top"), settings.Topmost, v => settings.Topmost = v);
        overlayLockSwitch = Option(UI("Закрепить положение и размер", "Lock position and size"), settings.Locked, v => settings.Locked = v);
        Option(UI("Пропускать клики", "Pass clicks through"), settings.ClickThrough, v => settings.ClickThrough = v);
        p.Children.Add(Tx(UI("Для выхода из пропускания кликов выключите этот переключатель или закройте оверлей кнопкой в главном окне.",
            "To restore interaction, turn this switch off or close the overlay from the main window."), 11, false, "Sub"));
        var sizeOptions = new WrapPanel { Margin = new Thickness(0, 6, 0, 0) };
        p.Children.Add(sizeOptions);
        void Numeric(string label, double value, double min, double max, Action<double> set)
        {
            var item = new StackPanel { Width = 125, Margin = new Thickness(0, 0, 10, 0) };
            Number(item, label, value, min, max, v =>
            {
                set(v / 100);
                networkOverlay?.ApplyPreferences();
                SaveUiOptions();
            });
            sizeOptions.Children.Add(item);
        }
        Numeric(UI("Масштаб, %", "Scale, %"), settings.Scale * 100, 75, 160, v => settings.Scale = v);
        var opacityField = new StackPanel { Width = 180 };
        overlayOpacityLabel = Tx("", 12, false, "Sub");
        opacityField.Children.Add(overlayOpacityLabel);
        overlayOpacitySlider = new Sld(25, 100, settings.Opacity * 100);
        opacityField.Children.Add(overlayOpacitySlider);
        overlayOpacitySlider.Changed += value =>
        {
            settings.Opacity = value / 100;
            networkOverlay?.ApplyPreferences();
            UpdateOverlayPlacementControls();
            SaveUiOptions();
        };
        sizeOptions.Children.Add(opacityField);
        UpdateOverlayPlacementControls();
    }

    void UpdateOverlayPlacementControls()
    {
        var settings = S.NetworkOverlay;
        if (overlayLockSwitch != null && overlayLockSwitch.On != settings.Locked) overlayLockSwitch.Put(settings.Locked);
        if (overlayOpacitySlider == null) return;
        double opacity = Math.Round((double.IsFinite(settings.Opacity) ? Math.Clamp(settings.Opacity, .25, 1) : .94) * 100);
        if (overlayOpacitySlider.Val != opacity) overlayOpacitySlider.Put(opacity);
        string label = UI("Непрозрачность", "Opacity") + $" · {opacity:0}%";
        if (overlayOpacityLabel.Text != label) overlayOpacityLabel.Text = label;
    }

    string OverlayMonitorState(MonitorGroups group, MonitorState state)
    {
        string status = MonitorStateLabel(state);
        if (state != MonitorState.Disabled) return status;
        string hint = S.Monitoring.Enabled
            ? UI($"Включите сбор для «{GroupLabel(group)}» в разделе «{MachinePageName}».",
                $"Enable collection for {GroupLabel(group)} in {MachinePageName}.")
            : UI($"Включите «Мониторинг включён» в разделе «{MachinePageName}».",
                $"Turn on system monitoring in {MachinePageName}.");
        return status + "\n" + hint;
    }

    void RefreshOverlay()
    {
        bool shown = networkOverlay?.IsVisible == true;
        var settings = S.NetworkOverlay;
        UpdateOverlayPlacementControls();
        if (overlayHelp != null)
        {
            overlayHelp.Text = shown
                ? settings.ClickThrough ? UI("Оверлей открыт · пропускает клики", "Overlay open · clicks pass through") : UI("Оверлей открыт", "Overlay open")
                : UI("Оверлей закрыт. Откройте его здесь или кнопкой в шапке.", "Overlay closed. Open it here or from the toolbar.");
        }
        if (!shown) return;
        var text = new StringBuilder();
        if (ShowCursorOverlayStatus) text.AppendLine(CursorLockStatus);
        networkOverlay.SetControls(E.On ? UI("■ Эффекты", "■ Stop effects") : UI("▶ Эффекты", "▶ Enable effects"), !busy);
        if (settings.Engine)
        {
            text.AppendLine(E.On ? UI("Движок · эффекты включены", "Engine · effects active") : UI("Движок · эффекты выключены", "Engine · effects off"));
            string Delay(bool on, double milliseconds) => on ? $"{milliseconds:0.#} ms" : UI("выкл.", "off");
            var outbound = S.SplitDirections ? S.Outbound : null;
            text.AppendLine(UI("Базовая настройка задержки", "Base delay setting") +
                $" · ↓ {Delay(S.DelayOn, S.Delay)}   ↑ {Delay(outbound?.DelayOn ?? S.DelayOn, outbound?.Delay ?? S.Delay)}");
        }
        MetricTrace[] traces = null;
        MetricTrace loss = null;
        if (settings.Ping)
        {
            var probe = overlayProbe.Read();
            var last = probe.LastSample;
            string reading = last?.Status switch
            {
                "Success" => Metric(last.Rtt, "ms"),
                "NoReply" => UI("нет ответа", "no reply"),
                "Error" => UI("ошибка пробы", "probe error"),
                "NoTarget" => UI("шлюз не найден", "gateway unavailable"),
                _ => UI("ожидание", "waiting")
            };
            if (last?.Status is "Success" or "NoReply" &&
                DateTimeOffset.UtcNow - last.Time > TimeSpan.FromSeconds(Math.Max(5, 3 * S.PingEvery / 1000.0)))
                reading = UI("данные устарели", "sample is stale");
            string resolved = string.IsNullOrEmpty(probe.ResolvedTarget) || probe.Target == probe.ResolvedTarget ? "" : $" → {probe.ResolvedTarget}";
            text.AppendLine($"ICMP RTT · {settings.Target}{resolved} · {reading}");
            var recent = probe with { Samples = probe.Samples.Where(sample => sample.Time >= DateTimeOffset.UtcNow.AddSeconds(-60)).ToArray() };
            text.AppendLine($"Jitter {Metric(recent.MeanJitter, "ms")} · {UI("без ответа", "loss")} {Metric(recent.LossPercent, "%")} · 60 s");
            if (settings.Charts)
            {
                var jumps = new List<(DateTimeOffset, double?)>();
                var losses = new List<(DateTimeOffset, double?)>();
                double? previous = null;
                var rolling = new Queue<bool>();
                foreach (var sample in probe.Samples)
                {
                    jumps.Add((sample.Time, previous is double a && sample.Rtt is double b ? Math.Abs(a - b) : null));
                    previous = sample.Rtt;
                    if (sample.Status is "Success" or "NoReply")
                    {
                        rolling.Enqueue(sample.Status == "NoReply");
                        if (rolling.Count > 20) rolling.Dequeue();
                        losses.Add((sample.Time, 100.0 * rolling.Count(failed => failed) / rolling.Count));
                    }
                    else losses.Add((sample.Time, null));
                }
                traces = new[] { new MetricTrace("RTT", "Accent", probe.Samples.Select(s => (s.Time, s.Rtt)).ToArray()),
                    new MetricTrace(UI("Δ RTT", "Δ RTT"), "Accent2", jumps) };
                loss = new(UI("Потери · до 20 проб", "Loss · up to 20 probes"), "Bad", losses);
            }
        }
        if (settings.Rates)
        {
            var network = machineMonitor.Get(MonitorGroups.Network);
            bool fresh = network.State == MonitorState.Available && DateTimeOffset.UtcNow - network.Timestamp < TimeSpan.FromSeconds(5);
            text.AppendLine(fresh ? $"{network.DeviceName} · ↓ {Rate(network.NetworkReceiveBytesPerSecond)}  ↑ {Rate(network.NetworkSendBytesPerSecond)}"
                : UI("Интерфейс", "Interface") + " · " + (network.State == MonitorState.Available ? MissingMetric : OverlayMonitorState(MonitorGroups.Network, network.State)));
        }
        if (settings.Counters)
        {
            text.AppendLine(UI("Трафик движка · текущий / последний запуск", "Engine IP traffic · current / last run"));
            text.AppendLine(UI("Захвачено", "Captured") + $" {E.Seen:N0} · " + UI("отправлено", "reinjected") + $" {E.Reinjected:N0} · " + UI("очередь", "queued") + $" {E.Qn:N0}");
        }
        bool showProcess = settings.Process || settings.Graphs.HasFlag(MonitorGroups.Process);
        string processStatus = "";
        if (showProcess)
        {
            var process = machineMonitor.Get(MonitorGroups.Process);
            processStatus = process.State == MonitorState.Disabled ? OverlayMonitorState(MonitorGroups.Process, process.State) :
                monitorProcessId <= 0 ? UI("Выберите процесс, чтобы начать наблюдение.", "Choose a process to start monitoring.") :
                process.State == MonitorState.Available && DateTimeOffset.UtcNow - process.Timestamp < TimeSpan.FromSeconds(5)
                    ? settings.Process ? MonitorValue(MonitorGroups.Process, process) + "\n" + CapturedProcessText(monitorProcessId)
                        : $"{process.DeviceName} · PID {monitorProcessId}"
                    : $"PID {monitorProcessId} · " + (process.State == MonitorState.Available ? MissingMetric : MonitorStateLabel(process.State));
        }
        networkOverlay.SetProcessWidget(showProcess, processStatus);
        if (settings.Activity)
        {
            text.AppendLine($"{DateTime.Now:HH:mm:ss} · " + (traffic.Capturing ? UI("пассивный захват включён", "passive capture active") : UI("пассивный захват выключен", "passive capture off")));
            if (selectedFlow?.RemotePort > 0)
                text.AppendLine(UI("Выбранный поток", "Selected flow") + $" · {selectedFlow}");
            if (S.FeedSteps || S.FeedPackets)
                foreach (var entry in feed.Items.Take(3)) text.AppendLine("• " + entry.text);
        }
        if (settings.Dns)
        {
            text.AppendLine(UI("Наблюдавшиеся DNS-запросы", "Observed DNS queries"));
            var queries = traffic.RecentDnsQuestions();
            if (queries.Length == 0) text.AppendLine(MissingMetric);
            foreach (var query in queries)
                text.AppendLine($"{query.time.ToLocalTime():HH:mm:ss}  {query.host}");
        }
        foreach (var group in SystemMonitor.Groups)
        {
            if (!settings.Graphs.HasFlag(group)) { networkOverlay.HideMetric(group); continue; }
            var value = machineMonitor.Get(group);
            bool fresh = value.State == MonitorState.Available && DateTimeOffset.UtcNow - value.Timestamp < TimeSpan.FromSeconds(5);
            var graph = networkOverlay.SetMetric(group, GroupLabel(group), fresh ? MonitorValue(group, value) :
                value.State == MonitorState.Available ? MissingMetric : OverlayMonitorState(group, value.State), settings.GraphWindows.GetValueOrDefault(group, 60));
            if (networkOverlay.ChartInView(graph)) SetMetricChart(group, graph, value);
        }
        networkOverlay.Render(text.Length > 0 ? text.ToString().TrimEnd() : UI("Выберите показатели в настройках оверлея.", "Pick metrics in overlay settings."),
            traces, loss, MissingMetric);
    }
}
