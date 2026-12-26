using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

record ComparisonRecovery(double Network, double Playable);

record ComparisonEvent(double Time, DateTime Utc, string Name)
{
    public override string ToString() => $"{Time:0.00} s  ·  {Name}";
}

partial class Win
{
    void ShowComparison()
    {
        StoreCompletedScenario();
        CreateComparisonWindow().ShowDialog();
    }

    bool HasComparisonArchive(ScenarioHistoryEntry run) => System.IO.File.Exists(ComparisonPath(run.StartedUtc));

    Window CreateComparisonWindow(Window owner = null, ScenarioHistoryEntry first = null, ScenarioHistoryEntry second = null)
    {
        var content = new StackPanel { Margin = new Thickness(20) };
        var title = UI("Сравнить два прогона", "Compare two runs");
        var window = CreatePacketEditorWindow(title, content, 1100, 790);
        if (owner != null) window.Owner = owner;
        content.Children.Add(Tx(title, 22, true));
        var runs = S.RunHistory.AsEnumerable().Reverse().Where(HasComparisonArchive).ToArray();
        if (runs.Length < 2)
        {
            content.Children.Add(Tx(UI("Завершите два сценария, чтобы сравнить их. Старые записи истории содержат только сводку.", "Finish two scenarios to compare them. Older history entries only contain summaries."), 13));
            return window;
        }
        var selectors = ComparisonPair(content);
        var baseline = Picker(selectors.Left, UI("Базовый", "Baseline"), first == null ? 1 : Array.IndexOf(runs, first));
        var followup = Picker(selectors.Right, UI("Повторный", "Follow-up"), second == null ? 0 : Array.IndexOf(runs, second));
        var result = new StackPanel { Margin = new Thickness(0, 12, 0, 0) };
        content.Children.Add(result);
        var loaded = new Dictionary<DateTime, ComparisonRun>();
        ComparisonRun Read(int index)
        {
            if (index < 0 || index >= runs.Length) return null;
            var entry = runs[index];
            if (!loaded.TryGetValue(entry.StartedUtc, out var run))
            {
                if (loaded.Count >= 2) loaded.Clear();
                loaded[entry.StartedUtc] = run = LoadComparison(entry);
            }
            return run;
        }
        void Refresh()
        {
            result.Children.Clear();
            var a = Read(baseline.SelectedIndex);
            var b = Read(followup.SelectedIndex);
            if (a == null || b == null || a.Summary.StartedUtc == b.Summary.StartedUtc)
            {
                result.Children.Add(Tx(UI("Выберите два разных доступных прогона.", "Choose two different available runs."), 13));
                return;
            }
            RenderComparison(result, a, b);
        }
        baseline.SelectionChanged += (_, _) => Refresh();
        followup.SelectionChanged += (_, _) => Refresh();
        Refresh();
        return window;

        ComboBox Picker(StackPanel parent, string name, int index)
        {
            parent.Children.Add(Tx(name, 13, true));
            var picker = new ComboBox { ItemsSource = runs.Select(r => $"{r.StartedUtc.ToLocalTime():yyyy-MM-dd HH:mm:ss.fff} · {r.Name} · {r.Result}").ToArray(),
                SelectedIndex = index, MinHeight = 32 };
            parent.Children.Add(picker);
            return picker;
        }
    }

    void RenderComparison(StackPanel result, ComparisonRun a, ComparisonRun b)
    {
        var names = new Dictionary<string, string> {
            ["target"] = UI("цель и параметры сети", "target and network settings"),
            ["scenario"] = UI("сценарий", "scenario"), ["phases"] = UI("фазы и эффекты", "phases and effects"),
            ["rules"] = UI("условные правила", "conditional rules"), ["execution"] = UI("seed и режим запуска", "seed and execution mode"),
            ["probes"] = UI("конфигурация замеров", "measurement settings")
        };
        var differences = ComparisonRun.Differences(a, b);
        result.Children.Add(Tx(differences.Length == 0 ? UI("Условия совпадают", "Test conditions match")
            : UI("Различаются", "Changed") + " · " + string.Join(", ", differences.Select(d => names[d])), 14, true));
        double end = Math.Max(.1, Math.Max(a.Summary.Duration, b.Summary.Duration));
        var controls = new WrapPanel { Margin = new Thickness(0, 8, 0, 8) };
        result.Children.Add(controls);
        var layout = new ComboBox { ItemsSource = new[] { UI("Наложить", "Overlay"), UI("Рядом", "Side by side") },
            SelectedIndex = 0, MinWidth = 130, Margin = new Thickness(0, 0, 8, 0) };
        controls.Children.Add(layout);
        var phases = a.Report.Scenario.Clips.OrderBy(c => c.Start).ToArray();
        var interval = new ComboBox { ItemsSource = new[] { UI("Весь прогон", "Entire run"), UI("Свой интервал", "Custom interval") }
            .Concat(phases.Select(p => $"{p.Name} · {p.Start:0.##}–{p.End:0.##} s")).ToArray(),
            SelectedIndex = 0, MinWidth = 170, Margin = new Thickness(0, 0, 8, 0) };
        controls.Children.Add(interval);
        var from = new TextBox { Width = 70, Text = "0", ToolTip = UI("Секунда начала", "Start second"), Margin = new Thickness(0, 0, 6, 0) };
        var to = new TextBox { Width = 70, Text = end.ToString("0.###"), ToolTip = UI("Секунда конца", "End second") };
        controls.Children.Add(from);
        controls.Children.Add(to);
        var status = Tx("", 12, false, "Sub");
        result.Children.Add(status);
        var plots = new StackPanel();
        result.Children.Add(plots);
        var metrics = new List<(string Name, string Unit, (double Time, double? Value)[] A, (double Time, double? Value)[] B, bool Fast, bool Comparable, bool Points)>();
        var recovery = new StackPanel { Margin = new Thickness(0, 6, 0, 8) };
        var recoverySides = ComparisonPair(recovery);
        var recoveryA = RecoveryFields(recoverySides.Left, "A", a);
        var recoveryB = RecoveryFields(recoverySides.Right, "B", b);
        recovery.Children.Add(Tx(UI("Укажите время от начала прогона. Время восстановления считается по вашим отметкам.", "Enter seconds since run start. Recovery time is calculated from your marks."), 12));
        var recoveryStatus = Tx("", 12, false, "Sub");
        recovery.Children.Add(recoveryStatus);
        Actions(recovery, (UI("Сохранить метки", "Save marks"), () =>
        {
            if (!ReadRecovery(recoveryA, a, out var marksA) || !ReadRecovery(recoveryB, b, out var marksB))
            {
                recoveryStatus.Text = UI("Укажите обе секунды в пределах прогона, в порядке событий.", "Enter both times within the run, in event order.");
                return;
            }
            Save(a, marksA);
            Save(b, marksB);
            Dirty();
            recoveryStatus.Text = UI("Метки сохранены.", "Marks saved.");
            RefreshPlots();
        }));
        result.Children.Add(new Expander { Header = UI("Метки восстановления игры", "Game recovery marks"), Content = recovery });

        (TextBox Network, TextBox Playable) RecoveryFields(StackPanel panel, string label, ComparisonRun run)
        {
            S.ComparisonRecoveryMarks.TryGetValue(run.Summary.StartedUtc.Ticks, out var value);
            panel.Children.Add(Tx(label, 13, true));
            panel.Children.Add(Tx(UI("Сеть вернулась, с", "Network restored, s"), 12));
            var network = new TextBox { Text = value?.Network.ToString("0.###") ?? "" };
            panel.Children.Add(network);
            panel.Children.Add(Tx(UI("Управление вернулось, с", "Control restored, s"), 12));
            var playable = new TextBox { Text = value?.Playable.ToString("0.###") ?? "" };
            panel.Children.Add(playable);
            return (network, playable);
        }

        static bool ReadRecovery((TextBox Network, TextBox Playable) fields, ComparisonRun run, out ComparisonRecovery marks)
        {
            marks = null;
            if (string.IsNullOrWhiteSpace(fields.Network.Text) && string.IsNullOrWhiteSpace(fields.Playable.Text)) return true;
            if (!double.TryParse(fields.Network.Text, out double network) || !double.TryParse(fields.Playable.Text, out double playable) ||
                !double.IsFinite(network) || !double.IsFinite(playable) || network < 0 || playable < network ||
                playable > Math.Ceiling(run.Summary.Duration * 1000) / 1000) return false;
            marks = new(network, playable);
            return true;
        }

        void Save(ComparisonRun run, ComparisonRecovery marks)
        {
            long key = run.Summary.StartedUtc.Ticks;
            if (marks == null) S.ComparisonRecoveryMarks.Remove(key);
            else S.ComparisonRecoveryMarks[key] = marks;
        }

        var details = new StackPanel();
        var sides = ComparisonPair(details);
        RenderRunSide(sides.Left, a);
        RenderRunSide(sides.Right, b);
        var events = ComparisonPair(details);
        RenderComparisonEvents(events.Left, a, UI("События базового прогона", "Baseline events"));
        RenderComparisonEvents(events.Right, b, UI("События повторного прогона", "Follow-up events"));
        result.Children.Add(new Expander { Header = UI("Условия, точные параметры и события", "Conditions, exact parameters and events"), Content = details });

        var aHost = a.Report.ProbeHost;
        var bHost = b.Report.ProbeHost;
        string host = string.Equals(aHost, bHost, StringComparison.OrdinalIgnoreCase) ? aHost : $"A: {aHost} / B: {bHost}";
        bool sameProbe = string.Equals(aHost, bHost, StringComparison.OrdinalIgnoreCase) &&
            a.Report.Feedback == b.Report.Feedback;
        bool sameFlow = a.Flow != null && a.Flow == b.Flow;

        Add($"ICMP RTT · {host}", "ms", a.Report.Probes.Select(p => (p.Time, p.Rtt >= 0 ? (double?)p.Rtt : null)),
            b.Report.Probes.Select(p => (p.Time, p.Rtt >= 0 ? (double?)p.Rtt : null)), comparable: sameProbe);
        Add(UI("Джиттер ICMP · скользящий", "ICMP jitter · rolling") + $" · {host}", "ms",
            Jitter(a), Jitter(b), comparable: sameProbe);
        Add(UI("Потери ICMP · по ответам в интервале", "ICMP loss · replies in selected interval"), "%",
            a.Report.Probes.Select(p => (p.Time, (double?)(p.Rtt < 0 ? 100 : 0))),
            b.Report.Probes.Select(p => (p.Time, (double?)(p.Rtt < 0 ? 100 : 0))), comparable: sameProbe, points: true);
        Add(UI("Удержание пакетов в LagLab", "Packet residence in LagLab"), "ms", Hold(a), Hold(b), true);
        Add(UI("Очередь LagLab", "LagLab queue"), UI("пак.", "packets"),
            a.Report.Samples.Select(s => (s.Time, (double?)s.QueuePackets)), b.Report.Samples.Select(s => (s.Time, (double?)s.QueuePackets)), true);
        if (a.Rates.Length > 0 || b.Rates.Length > 0)
        {
            Add(UI("Поток · исходящие", "Flow · outbound"), "KiB/s", Rates(a, true), Rates(b, true), comparable: sameFlow);
            Add(UI("Поток · входящие", "Flow · inbound"), "KiB/s", Rates(a, false), Rates(b, false), comparable: sameFlow);
        }

        void Add(string name, string unit, IEnumerable<(double, double?)> left, IEnumerable<(double, double?)> right,
            bool fast = false, bool comparable = true, bool points = false) =>
            metrics.Add((name, unit, left.ToArray(), right.ToArray(), fast, comparable, points));

        void RefreshPlots()
        {
            bool custom = interval.SelectedIndex == 1;
            from.Visibility = to.Visibility = custom ? Visibility.Visible : Visibility.Collapsed;
            double low = 0, high = end;
            if (custom && (!double.TryParse(from.Text, NumberStyles.Float, CultureInfo.CurrentCulture, out low) ||
                !double.TryParse(to.Text, NumberStyles.Float, CultureInfo.CurrentCulture, out high) ||
                !double.IsFinite(low) || !double.IsFinite(high) || low < 0 || high > Math.Ceiling(end * 1000) / 1000 || high <= low))
            {
                status.Text = UI("Укажите корректное начало и конец интервала в секундах.", "Enter valid interval start and end times in seconds.");
                plots.Children.Clear();
                return;
            }
            if (interval.SelectedIndex >= 2)
            {
                var phase = phases[interval.SelectedIndex - 2];
                low = Math.Min(end, phase.Start);
                high = Math.Min(end, phase.End);
            }
            plots.Children.Clear();
            status.Text = UI("Общее время от старта · A — сплошная, B — пунктир · выделите интервал на графике", "Shared time since start · A solid, B dashed · drag on a chart to select an interval");
            if (high <= low)
            {
                status.Text = UI("Ни один прогон не дошёл до этой фазы.", "Neither run reached this phase.");
                return;
            }
            var table = TrafficTable((UI("Среднее за интервал", "Interval mean"), "Name"), ("A", "Baseline"), ("B", "Followup"), ("Δ B − A", "Delta"));
            table.ItemsSource = metrics.Select(m => Summary(m.Name, m.Unit, m.A, m.B, m.Comparable, m.Points))
                .Append(Summary(UI("Восстановление игры · по меткам", "Game recovery · manual marks"), "s",
                    Recovery(a), Recovery(b), true, false)).ToArray();
            table.MaxHeight = 175;
            table.Columns[0].Width = new DataGridLength(345);
            table.Columns[1].Width = new DataGridLength(165);
            table.Columns[2].Width = new DataGridLength(165);
            table.Columns[3].Width = new DataGridLength(195);
            plots.Children.Add(table);

            foreach (var m in metrics.Where(m => !m.Points))
            {
                var left = Slice(m.A);
                var right = Slice(m.B);
                plots.Children.Add(Tx($"{m.Name} · {m.Unit}", 13));
                double maximum = Math.Max(1, left.Concat(right).Select(p => p.Value ?? 0).DefaultIfEmpty().Max());
                if (layout.SelectedIndex == 1)
                {
                    var pair = ComparisonPair(plots);
                    pair.Left.Children.Add(Tx("A", 12));
                    pair.Right.Children.Add(Tx("B", 12));
                    pair.Left.Children.Add(NewChart(left, [], maximum, m.Fast, m.Comparable));
                    pair.Right.Children.Add(NewChart([], right, maximum, m.Fast, m.Comparable));
                }
                else plots.Children.Add(NewChart(left, right, maximum, m.Fast, m.Comparable));
            }

            (double Time, double? Value)[] Recovery(ComparisonRun run)
            {
                if (!S.ComparisonRecoveryMarks.TryGetValue(run.Summary.StartedUtc.Ticks, out var marks) ||
                    marks.Network < low || marks.Playable > high) return [];
                return [(marks.Playable, marks.Playable - marks.Network)];
            }

            (double Time, double? Value)[] Slice((double Time, double? Value)[] values) =>
                values.Where(p => p.Time >= low && p.Time <= high).ToArray();

            ComparisonMetric Summary(string name, string unit, (double Time, double? Value)[] left,
                (double Time, double? Value)[] right, bool comparable, bool points)
            {
                var av = Slice(left).Where(p => p.Value.HasValue).ToArray();
                var bv = Slice(right).Where(p => p.Value.HasValue).ToArray();
                double? x = av.Select(p => p.Value).Average(), y = bv.Select(p => p.Value).Average();
                string missing = UI("Нет данных", "No data");
                string delta = x.HasValue && y.HasValue ? comparable ? ComparisonDelta(x.Value, y.Value,
                    points ? UI("п.п.", "pp") : unit, points) : UI("Разные источники", "Different sources") : missing;
                return new(name, Describe(x, av.Length), Describe(y, bv.Length), delta);
                string Describe(double? value, int count) => value.HasValue ? $"{value:0.###} {unit} · n={count}" : missing;
            }

            ComparisonChart NewChart((double Time, double? Value)[] left, (double Time, double? Value)[] right,
                double maximum, bool fast, bool comparable) =>
                new(left, right, low, high, maximum, ResourceBrush("Track"), ResourceBrush("Accent"),
                    ResourceBrush("Text"), FontFamily, fast, comparable) { Height = 120, Margin = new Thickness(0, 0, 0, 8),
                    RangeSelected = (lower, upper) =>
                    {
                        from.Text = lower.ToString("0.###");
                        to.Text = upper.ToString("0.###");
                        interval.SelectedIndex = 1;
                        RefreshPlots();
                    } };
        }

        layout.SelectionChanged += (_, _) => RefreshPlots();
        interval.SelectionChanged += (_, _) => RefreshPlots();
        from.TextChanged += (_, _) => RefreshPlots();
        to.TextChanged += (_, _) => RefreshPlots();
        RefreshPlots();

        static IEnumerable<(double, double?)> Jitter(ComparisonRun run)
        {
            int lastPair = -20;
            var probes = run.Report.Probes;
            for (int i = 0; i < probes.Count; i++)
            {
                var probe = probes[i];
                if (i > 0 && probe.Rtt >= 0 && probes[i - 1].Rtt >= 0) lastPair = i;
                yield return (probe.Time, probe.Rtt >= 0 && i - lastPair < 19 ? (double?)probe.Jitter : null);
            }
        }

        static IEnumerable<(double, double?)> Hold(ComparisonRun run) =>
            run.Report.Samples.Select(s => (s.Time, s.Sent > 0 ? (double?)s.ActualHoldMs : null));
        static IEnumerable<(double, double?)> Rates(ComparisonRun run, bool outbound) => run.Rates
            .Select(p => (ScenarioTime(run.Report, p.Time), p.Available ? (double?)(outbound ? p.Up : p.Down) / 1024 : null));
    }

    internal static string ComparisonDelta(double a, double b, string unit, bool percentagePoints)
    {
        double delta = b - a;
        string amount = delta != 0 && Math.Abs(delta) < .001 ? delta.ToString("+0.###E+0;-0.###E+0") : delta.ToString("+0.###;-0.###;0");
        string result = $"{amount} {unit}";
        return percentagePoints || a == 0 ? result : $"{result} ({delta / a * 100:+0.##;-0.##;0}%)";
    }

    record ComparisonMetric(string Name, string Baseline, string Followup, string Delta);

    static double ScenarioTime(RunReport report, DateTime utc)
    {
        double elapsed = (utc - report.StartedUtc).TotalSeconds;
        DateTime? pause = null;
        foreach (var e in report.Events)
        {
            if (e.Utc > utc) break;
            if (e.Message.StartsWith("run.pause ", StringComparison.Ordinal)) pause = e.Utc;
            if (e.Message == "run.resume" && pause.HasValue)
            {
                elapsed -= (e.Utc - pause.Value).TotalSeconds;
                pause = null;
            }
        }
        return Math.Max(0, elapsed - (pause.HasValue ? (utc - pause.Value).TotalSeconds : 0));
    }

    void RenderRunSide(StackPanel panel, ComparisonRun run)
    {
        var report = run.Report;
        var scenario = report.Scenario;
        var target = report.TargetConfig;
        panel.Children.Add(Tx($"{scenario.Name} · {run.Summary.Result} · {run.Summary.Duration:0.##} s · seed {report.Seed}", 13, true));
        if (report.Samples.LastOrDefault() is RunSample final)
            panel.Children.Add(Tx(UI("За весь прогон", "Whole run") + $" · " +
                UI("захвачено", "captured") + $" {final.Seen:N0} · " + UI("отправлено", "reinjected") + $" {final.Sent:N0} · " +
                UI("потери", "drops") + $" {final.DroppedTotal:N0} · " + UI("ошибки отправки", "send failures") + $" {final.SendErrors:N0}", 12));
        var rules = target.FlowRules.Where(r => r.Enabled).Select(r => r.Name + " · " + r.Flow).ToArray();
        var scope = rules.Length > 0 ? UI("Правила", "Rules") + " · " + string.Join(", ", rules)
            : target.All ? UI("Широкий охват · весь трафик", "Broad scope · all traffic") : report.Target;
        var description = Tx($"{scope}\nICMP · {report.ProbeHost} · {scenario.Stop} · {UI("Повторы", "Loops")} {scenario.Loops}", 12);
        description.TextWrapping = TextWrapping.Wrap;
        panel.Children.Add(description);
        if (run.Flow != null) panel.Children.Add(Tx(run.Flow.ToString(), 12));
        panel.Children.Add(Tx(UI("План фаз · первый цикл", "Planned phases · first cycle"), 12, true));
        var phases = new ListBox { MaxHeight = 78, ItemsSource = scenario.Clips.OrderBy(c => c.Start).Select(c => c.ToString()).ToArray() };
        panel.Children.Add(phases);
        var config = JsonSerializer.Serialize(new { Target = target, Scenario = scenario }, new JsonSerializerOptions(ModelJson.Options) { WriteIndented = true });
        panel.Children.Add(new Expander { Header = UI("Точные параметры теста", "Exact test parameters"),
            Content = new TextBox { IsReadOnly = true, Text = config, MaxHeight = 210, VerticalScrollBarVisibility = ScrollBarVisibility.Auto } });
    }

    void RenderComparisonEvents(StackPanel panel, ComparisonRun run, string title)
    {
        panel.Children.Add(Tx(title, 13, true));
        panel.Children.Add(Tx(run.Unavailable > 0 ? UI("Захват неполный · часть пакетов не сохранена или вытеснена", "Partial capture · some packets were not saved or were evicted")
            : run.Packets.Length > 0 ? UI("Сохранённые пакеты", "Saved packets") : UI("Захвата пакетов для этого прогона нет", "No packet capture for this run"), 12));
        var events = run.Report.Events.Where(e => e.Kind != "engine" || !e.Message.StartsWith("engine.", StringComparison.Ordinal))
            .Select(e => new ComparisonEvent(e.Time, e.Utc, e.Message))
            .Concat(run.Marks.Select(m => new ComparisonEvent(ScenarioTime(run.Report, m.Time), m.Time, m.Enabled ? "ON" : "OFF")))
            .OrderBy(e => e.Utc).ToArray();
        var list = new ListBox { ItemsSource = events, MaxHeight = 180, SelectedIndex = events.Length > 0 ? 0 : -1 };
        panel.Children.Add(list);
        Actions(panel, (UI("Пакеты вокруг события", "Packets around event"), () =>
        {
            if (list.SelectedItem is ComparisonEvent selected) OpenComparisonEvent(run, selected, Window.GetWindow(panel));
        }));
    }

    void OpenComparisonEvent(ComparisonRun run, ComparisonEvent selected, Window owner)
    {
        var window = CreateComparisonEventWindow(run, selected);
        window.Owner = owner ?? this;
        window.ShowDialog();
    }

    Window CreateComparisonEventWindow(ComparisonRun run, ComparisonEvent selected)
    {
        var packets = run.Around(selected.Utc);
        var marks = run.Marks.Where(m => Math.Abs((m.Time - selected.Utc).TotalSeconds) <= 2);
        var panel = new StackPanel { Margin = new Thickness(16) };
        panel.Children.Add(Tx(selected + " · ±2 s", 15, true));
        if (packets.Length == 0)
            panel.Children.Add(Tx(run.Unavailable > 0 ? UI("В этом интервале нет доступных пакетов. Захват неполный, и пакеты могли быть вытеснены.", "No packets available in this interval. The capture is incomplete and packets may have been evicted.")
                : run.Packets.Length == 0 ? UI("Для прогона не сохранено ни одного пакета.", "No packets were saved for this run.")
                : UI("В сохранённом захвате в этом интервале нет пакетов.", "No saved packets in this interval."), 13));
        var rows = CaptureTimeline.Build(packets, marks, run.Flow).Select(i =>
            $"{(i.Time - selected.Utc).TotalSeconds:+0.000;-0.000;0.000} s  ·  " + (i.Packet != null
                ? $"#{i.Packet.Id} · {i.Packet.Header.Source}:{i.Packet.Header.SourcePort} → {i.Packet.Header.Destination}:{i.Packet.Header.DestinationPort} · {i.Packet.Length} B"
                : i.Mark.Enabled ? "ON" : "OFF")).ToArray();
        panel.Children.Add(new ListBox { ItemsSource = rows, MaxHeight = 350 });
        if (packets.Length > 0) Actions(panel, (UI("Сохранить PCAPNG", "Save PCAPNG"), () => SaveCaptureFile(packets, Window.GetWindow(panel))));
        return CreatePacketEditorWindow(UI("Сохранённый захват", "Saved capture"), panel, 790, 500);
    }

    static (StackPanel Left, StackPanel Right) ComparisonPair(StackPanel parent)
    {
        var grid = new Grid { Margin = new Thickness(0, 6, 0, 8) };
        grid.ColumnDefinitions.Add(new());
        grid.ColumnDefinitions.Add(new());
        var left = new StackPanel { Margin = new Thickness(0, 0, 10, 0) };
        var right = new StackPanel { Margin = new Thickness(10, 0, 0, 0) };
        Grid.SetColumn(right, 1);
        grid.Children.Add(left);
        grid.Children.Add(right);
        parent.Children.Add(grid);
        return (left, right);
    }
}

sealed class ComparisonChart((double Time, double? Value)[] baseline, (double Time, double? Value)[] followup,
    double start, double end, double max, Brush background, Brush accent, Brush foreground, FontFamily font, bool continuous, bool comparable) : FrameworkElement
{
    public Action<double, double> RangeSelected { get; init; }
    Point? selection;
    Point pointer;

    protected override void OnMouseLeftButtonDown(System.Windows.Input.MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonDown(e);
        if (ActualWidth <= 62 || !CaptureMouse()) return;
        selection = pointer = e.GetPosition(this);
        e.Handled = true;
    }

    protected override void OnMouseLeftButtonUp(System.Windows.Input.MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonUp(e);
        if (selection is not Point first) return;
        var last = e.GetPosition(this);
        selection = null;
        ReleaseMouseCapture();
        InvalidateVisual();
        if (ActualWidth <= 62 || Math.Abs(first.X - last.X) < 6) return;
        double lower = At(Math.Min(first.X, last.X)), upper = At(Math.Max(first.X, last.X));
        if (upper - lower >= .002) RangeSelected?.Invoke(lower, upper);
    }

    protected override void OnLostMouseCapture(System.Windows.Input.MouseEventArgs e)
    {
        base.OnLostMouseCapture(e);
        selection = null;
        InvalidateVisual();
    }

    double At(double x) => start + Math.Clamp((x - 42) / (ActualWidth - 62), 0, 1) * (end - start);

    protected override void OnMouseMove(System.Windows.Input.MouseEventArgs e)
    {
        base.OnMouseMove(e);
        double width = ActualWidth - 62;
        if (width <= 0) return;
        pointer = e.GetPosition(this);
        if (selection.HasValue) InvalidateVisual();
        double time = At(pointer.X);
        double? a = Nearest(baseline), b = Nearest(followup);
        string value = $"{time:0.##} s · A {a?.ToString("0.##") ?? "—"} · B {b?.ToString("0.##") ?? "—"}";
        if (comparable && a.HasValue && b.HasValue) value += $" · Δ {b.Value-a.Value:+0.##;-0.##;0}";
        ToolTip = value;

        double? Nearest((double Time, double? Value)[] points)
        {
            int low = 0, high = points.Length;
            while (low < high)
            {
                int middle = (low + high) / 2;
                if (points[middle].Time < time) low = middle + 1;
                else high = middle;
            }
            int index = low;
            if (low > 0 && (low == points.Length || time - points[low - 1].Time <= points[low].Time - time)) index--;
            return index < points.Length && Math.Abs(points[index].Time - time) <= (continuous ? .4 : .75)
                ? points[index].Value : null;
        }
    }

    protected override void OnRender(DrawingContext dc)
    {
        double width = ActualWidth - 62, height = ActualHeight - 32;
        if (width < 20 || height < 20) return;

        dc.DrawRectangle(background, null, new Rect(RenderSize));
        var lines = new Pen(foreground, .35);
        for (int tick = 0; tick <= 4; tick++)
        {
            double x = 42 + width * tick / 4, y = 8 + height * tick / 4;
            dc.DrawLine(lines, new Point(x, 8), new Point(x, 8 + height));
            dc.DrawLine(lines, new Point(42, y), new Point(42 + width, y));
            Label($"{start + (end - start) * tick / 4:0.##} s", x, height + 10);
            if (tick % 2 == 0) Label($"{max * (4 - tick) / 4:0.##}", 4, y);
        }
        dc.PushClip(new RectangleGeometry(new Rect(40, 4, width + 4, height + 8)));
        Draw(baseline, accent, DashStyles.Solid);
        Draw(followup, foreground, DashStyles.Dash);
        if (selection is Point first)
        {
            double x = Math.Min(first.X, pointer.X);
            dc.PushOpacity(.25);
            dc.DrawRectangle(accent, null, new Rect(x, 8, Math.Abs(first.X - pointer.X), height));
            dc.Pop();
        }
        dc.Pop();

        void Label(string value, double x, double y) => dc.DrawText(new FormattedText(value, CultureInfo.CurrentCulture,
            FlowDirection.LeftToRight, new Typeface(font, FontStyles.Normal, FontWeights.Normal, FontStretches.Normal),
            10, foreground, VisualTreeHelper.GetDpi(this).PixelsPerDip), new Point(x, y));
        void Draw((double Time, double? Value)[] samples, Brush brush, DashStyle dash)
        {
            var pen = new Pen(brush, 1.6) { DashStyle = dash };
            Point? previous = null;
            double last = 0;
            foreach (var sample in samples)
            {
                if (!sample.Value.HasValue) { previous = null; continue; }
                var point = new Point(42 + width * (sample.Time - start) / (end - start), 8 + height * (1 - sample.Value.Value / max));
                if (previous.HasValue && (continuous ? sample.Time - last <= .75 : sample.Time - last <= 2.5))
                    dc.DrawLine(pen, previous.Value, point);
                dc.DrawEllipse(brush, null, point, 1.6, 1.6);
                previous = point;
                last = sample.Time;
            }
        }
    }
}
