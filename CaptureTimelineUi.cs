using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;

partial class Win
{
    readonly object captureMarksLock = new();
    readonly Queue<EffectMark> captureMarks = new();
    Button packetTrace;

    void RecordCaptureEffectMark(string message)
    {
        bool enabled = message.StartsWith("engine.start ", StringComparison.Ordinal);
        if (!enabled && message != "engine.stop") return;
        lock (captureMarksLock)
        {
            captureMarks.Enqueue(new(DateTime.UtcNow, enabled));
            while (captureMarks.Count > 128) captureMarks.Dequeue();
        }
    }

    EffectMark[] CaptureEffectMarks()
    {
        lock (captureMarksLock) return captureMarks.ToArray();
    }

    void ClearCaptureMarks()
    {
        lock (captureMarksLock) captureMarks.Clear();
    }

    void OpenCaptureTimeline(FlowKey flow)
    {
        var packets = flow == null ? packetTable.Items.OfType<PacketSample>().ToArray() :
            displayedPackets.Where(packet => CaptureTimeline.Matches(flow, packet.Flow)).ToArray();
        var marks = CaptureEffectMarks();
        if (packets.Length > 0)
        {
            DateTime first = packets.Min(p => p.Time);
            DateTime last = packets.Max(p => p.Time);
            marks = marks.Where(m => m.Time >= first && m.Time <= last)
                .Concat(marks.Where(m => m.Time < first).TakeLast(1))
                .Concat(marks.Where(m => m.Time > last).Take(1)).ToArray();
        }
        var items = CaptureTimeline.Build(packets, marks, flow);
        bool initialSyn = packets.OrderBy(p => p.Time).ThenBy(p => p.Id).FirstOrDefault() is { } firstPacket
            && (firstPacket.Header.Flags & 0x12) == 0x02;
        var panel = new DockPanel { Margin = new Thickness(16) };
        var title = flow?.ToString() ?? UI("События захвата", "Capture events");
        var header = new StackPanel();
        DockPanel.SetDock(header, Dock.Top);
        panel.Children.Add(header);
        header.Children.Add(Tx(title, 15, true));
        header.Children.Add(Tx(
            UI("Снимок сохранённой истории. Метки ON/OFF показывают состояние движка в целом.",
                "Retained capture snapshot. ON/OFF marks show global engine state."), 12, false, "Sub"));
        if (flow?.Protocol == 6)
            header.Children.Add(Tx(initialSyn
                ? UI("Первый видимый пакет — SYN. Повторы определяются по диапазону SEQ в том же направлении.",
                    "The first visible packet is SYN. Repeats are inferred from the same SEQ range and direction.")
                : UI("Начальный SYN не виден. История может начинаться посреди соединения. Повторы приблизительные.",
                    "Initial SYN is missing. This may be a partial connection. Repeat detection is approximate."),
                12, false, "Sub"));
        if (flow != null && packets.Length > 0)
        {
            var end = items[^1].Time;
            var start = items[0].Time > end.AddSeconds(-120) ? items[0].Time : end.AddSeconds(-120);
            var points = new List<RatePoint>();
            var recent = items.Where(i => i.Packet != null && i.Time >= start).ToArray();
            int count = Math.Max(1, (int)Math.Ceiling((end - start).TotalSeconds));
            var incoming = new long[count];
            var outgoing = new long[count];
            foreach (var item in recent)
            {
                int bin = Math.Min(count - 1, (int)(item.Time - start).TotalSeconds);
                if (item.TowardRemote) outgoing[bin] += item.Packet.Length;
                else incoming[bin] += item.Packet.Length;
            }
            points.Add(new(start, 0, 0));
            for (int i = 0; i < count; i++) points.Add(new(start.AddSeconds(i + 1), outgoing[i], incoming[i]));
            header.Children.Add(new FlowRateChart {
                Height = 110, Res = ResourceBrush, English = L.I == 1, Points = points.ToArray(), Marks = marks,
                Caption = UI("Сохранённые пакеты · КиБ за интервал 1 с", "Retained packets · KiB per 1 s bin")
            });
        }
        Actions(header, (UI("Сохранить PCAPNG", "Save PCAPNG"), () => SaveCaptureFile(packets)));
        var rows = items.Select(item => new {
            Time = item.Time.ToString("yyyy-MM-dd HH:mm:ss.fff", CultureInfo.InvariantCulture),
            Event = item.Mark != null ? (item.Mark.Enabled ? "ZXC MODE ON" : "ZXC MODE OFF") :
                item.Repeated ? UI("Возможный повтор TCP", "Possible TCP retransmission") : item.Packet.Protocol,
            Direction = item.Packet == null ? "" : flow == null ? (item.Packet.Address.Out ? "→" : "←") :
                item.TowardRemote ? UI("К удалённой стороне", "Toward remote") : UI("К локальной стороне", "Toward local"),
            Gap = item.GapMs?.ToString("0.###", CultureInfo.InvariantCulture) ?? "",
            Sequence = item.Packet?.Header.Protocol == 6 ? item.Packet.Header.Sequence.ToString() : "",
            Size = item.Packet?.Length.ToString() ?? "",
            Item = item
        }).ToArray();
        var table = TrafficTable(("UTC", "Time"), (UI("Событие", "Event"), "Event"),
            (UI("Направление", "Direction"), "Direction"), (UI("Пауза, мс", "Gap, ms"), "Gap"),
            ("SEQ", "Sequence"), (UI("Размер, Б", "Size, B"), "Size"));
        table.Columns[0].Width = 195;
        table.Columns[1].Width = 175;
        table.Columns[2].Width = 155;
        table.ItemsSource = rows;
        table.SelectedItem = selectedPacket == null ? null : rows.FirstOrDefault(row => row.Item.Packet?.Id == selectedPacket.Id);
        var detail = Tx("", 12, false, "Sub");
        DockPanel.SetDock(detail, Dock.Bottom);
        panel.Children.Add(detail);
        void UpdateDetails()
        {
            var row = rows.FirstOrDefault(r => ReferenceEquals(r, table.SelectedItem));
            var packet = row?.Item.Packet;
            detail.Text = packet == null ? "" :
                $"#{packet.Id}  {packet.Source}:{packet.SourcePort} → {packet.Destination}:{packet.DestinationPort}  ·  " +
                (packet.Header.Protocol == 6 ? $"ACK {packet.Header.Ack} · flags 0x{packet.Header.Flags:X2}" : packet.Protocol);
        }
        table.SelectionChanged += (_, _) => UpdateDetails();
        UpdateDetails();
        panel.Children.Add(table);
        var dialog = new Window { Title = title, Tag = "capture-timeline", Owner = this, Content = panel, Width = 940, Height = 600,
            MinWidth = 520, MinHeight = 320, WindowStartupLocation = WindowStartupLocation.CenterOwner };
        dialog.Resources.MergedDictionaries.Add(Resources);
        dialog.SetResourceReference(BackgroundProperty, "Bg");
        dialog.ShowDialog();
    }

    void SaveCaptureFile(PacketSample[] packets, System.Windows.Window owner = null)
    {
        if (packets.Length == 0)
        {
            Say(UI("Нет пакетов для экспорта.", "No packets to export."), true);
            return;
        }
        var dialog = new SaveFileDialog { Filter = "PCAPNG (*.pcapng)|*.pcapng", DefaultExt = ".pcapng",
            FileName = $"laglab-{DateTime.UtcNow:yyyyMMdd-HHmmss}Z.pcapng" };
        if (dialog.ShowDialog(owner ?? this) != true) return;
        try
        {
            using var output = File.Create(dialog.FileName);
            PcapNg.Write(output, packets);
            Say(UI("Захват сохранён.", "Capture saved."), false);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { Say(error.Message, true); }
    }
}
