using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Channels;
using System.Threading.Tasks;

record PacketSample(long Id, DateTime Time, byte[] Data, Addr Address, ParsedPacket Header, FlowKey Flow)
{
    public int Length => Data.Length;
    public string Protocol => PacketInspection.ProtocolName(Header.Protocol);
    public string ProtocolDisplay => (Header.Protocol switch { 6 => "⇄ ", 17 => "→ ", _ => "◇ " }) + Protocol;
    public string Source => Header.Source;
    public string Destination => Header.Destination;
    public int? SourcePort => Flow == null ? null : Header.SourcePort;
    public int? DestinationPort => Flow == null ? null : Header.DestinationPort;
}
record RatePoint(DateTime Time, long Up, long Down, bool Available = true);
record ProcessTrafficView(bool Measured, double UploadBps, double DownloadBps, long UploadBytes, long DownloadBytes,
    long Packets, DateTime? UpdatedUtc, bool RatesAvailable = false);
record FlowView(FlowKey Key, int Pid, string Process, string State, string Attribution, double ObservedSeconds, long Packets, long UploadBytes, long DownloadBytes, double UploadBps, double DownloadBps, bool Measured)
{
    public bool RatesAvailable { get; init; }
    public string Protocol => Key.Protocol == 6 ? "TCP" : "UDP";
    public string Local => ConnectionRow.FormatEndpoint(Key.LocalAddress, Key.LocalPort);
    public string Remote => Key.RemotePort == 0 ? "—" : ConnectionRow.FormatEndpoint(Key.RemoteAddress, Key.RemotePort);
    public string Upload => RatesAvailable ? $"{UploadBps / 1024:0.0} KiB/s" : "—";
    public string Download => RatesAvailable ? $"{DownloadBps / 1024:0.0} KiB/s" : "—";
    public bool EditableFlow => Key.RemotePort > 0 && Key.LocalAddress is not ("0.0.0.0" or "::");
}
sealed class TrafficStudio : IDisposable
{
    class FlowData
    {
        public DateTime First = DateTime.UtcNow, Last = DateTime.UtcNow;
        public long Packets, MirrorPackets, Up, Down, PreviousPackets, PreviousMirrorPackets, PreviousUp, PreviousDown;
        public int? LastOwner;
        public Queue<RatePoint> History = new();
    }
    sealed class ProcessData
    {
        public long Up, Down, Packets, IntervalUp, IntervalDown;
        public DateTime LastObserved;
    }
    record Raw(DateTime Time, long Stamp, byte[] Bytes, Addr Address);
    readonly Channel<Raw> input = Channel.CreateBounded<Raw>(new BoundedChannelOptions(256) { FullMode = BoundedChannelFullMode.Wait, SingleReader = true });
    readonly CancellationTokenSource lifetime = new();
    readonly SemaphoreSlim inventoryWake = new(0, 1);
    readonly object sync = new(), packetSync = new(), captureLock = new();
    readonly Dictionary<FlowKey, FlowData> flows = new();
    readonly Queue<PacketSample> packets = new();
    readonly Task consume, inventory;
    readonly Func<ConnectionRow[]> readInventory;
    FlowView[] latest = Array.Empty<FlowView>();
    Dictionary<int, ProcessTrafficView> processSnapshot = new();
    readonly Dictionary<int, ProcessData> processData = new();
    IntPtr captureHandle;
    Thread captureThread;
    volatile bool capturing;
    volatile bool inventoryDemand = true;
    volatile bool engineObserving;
    volatile string inventoryError;
    public string InventoryError => inventoryError;
    int observationEpoch;
    public bool ObservationActive => capturing || engineObserving;
    long pendingBytes, retainedBytes, packetId;
    long packetCutoff = -1, flowCutoff = -1;
    int pendingCount;
    public long CapturePackets, CaptureBytes, BufferDrops, EvictedPackets, ParseRejected;
    public string Status = "Observation only. Connection inventory active; packet capture stopped.";
    public bool Capturing => capturing;
    public string CaptureFilter { get; private set; } = "";
    public long PacketVersion => Interlocked.Read(ref packetId);
    public long RetainedBytes { get { lock (packetSync) return retainedBytes; } }
    public TrafficStudio(bool inventoryInitiallyEnabled = true, Func<ConnectionRow[]> inventorySource = null)
    {
        inventoryDemand = inventoryInitiallyEnabled;
        readInventory = inventorySource ?? ConnectionInventory.Read;
        consume = Task.Run(Consume);
        inventory = Task.Run(Inventory);
    }
    public void SetInventoryDemand(bool demand)
    {
        if (inventoryDemand == demand) return;
        inventoryDemand = demand;
        WakeInventory();
    }
    public void SetEngineObservation(bool active)
    {
        if (engineObserving == active) return;
        engineObserving = active;
        Interlocked.Increment(ref observationEpoch);
        WakeInventory();
    }
    bool ShouldPoll => inventoryDemand || capturing;
    void WakeInventory()
    {
        try { inventoryWake.Release(); }
        catch (SemaphoreFullException) { }
    }
    public void Record(byte[] bytes, int length, Addr address)
    {
        if (length <= 0 || length > 65535 || lifetime.IsCancellationRequested) return;
        long stamp = Stopwatch.GetTimestamp();
        Interlocked.Increment(ref CapturePackets); Interlocked.Add(ref CaptureBytes, length);
        if(Interlocked.Increment(ref pendingCount)>256){Interlocked.Decrement(ref pendingCount);Interlocked.Increment(ref BufferDrops);return;}
        if (Interlocked.Add(ref pendingBytes, length) > 8 * 1024 * 1024) { Interlocked.Decrement(ref pendingCount);Interlocked.Add(ref pendingBytes, -length); Interlocked.Increment(ref BufferDrops); return; }
        byte[] copy = bytes.AsSpan(0, length).ToArray();
        if (!input.Writer.TryWrite(new(DateTime.UtcNow, stamp, copy, address))) { Interlocked.Decrement(ref pendingCount);Interlocked.Add(ref pendingBytes, -length); Interlocked.Increment(ref BufferDrops); }
    }
    async Task Consume()
    {
        await foreach (var raw in input.Reader.ReadAllAsync()) {
            try {
                if (!PacketCodec.TryParse(raw.Bytes, out var header)) { Interlocked.Increment(ref ParseRejected); continue; }
                var key = header.Flow(raw.Address.Out);
                if (key != null) lock (sync) {
                    if (raw.Stamp > flowCutoff) {
                        if (!flows.TryGetValue(key, out var data)) {
                            if (flows.Count >= 8192) flows.Remove(flows.MinBy(p => p.Value.Last).Key);
                            flows[key] = data = new();
                        }
                        data.Last = raw.Time; data.Packets++; if (raw.Address.Out) data.Up += raw.Bytes.Length; else data.Down += raw.Bytes.Length;
                        if (key.Loopback && key.Reverse != key) {
                            var reverse = key.Reverse;
                            if (!flows.TryGetValue(reverse, out var other) && flows.Count < 8192) flows[reverse] = other = new();
                            if (other != null) {
                                other.Last = raw.Time; other.Packets++; other.MirrorPackets++;
                                if (raw.Address.Out) other.Down += raw.Bytes.Length; else other.Up += raw.Bytes.Length;
                            }
                        }
                    }
                }
                lock (packetSync) {
                    if (raw.Stamp <= packetCutoff) continue;
                    var sample = new PacketSample(Interlocked.Increment(ref packetId), raw.Time, raw.Bytes, raw.Address, header, key);
                    packets.Enqueue(sample); retainedBytes += raw.Bytes.Length;
                    while (packets.Count > 512 || retainedBytes > 16 * 1024 * 1024) { retainedBytes -= packets.Dequeue().Length; EvictedPackets++; }
                }
            } finally { Interlocked.Decrement(ref pendingCount);Interlocked.Add(ref pendingBytes, -raw.Bytes.Length); }
        }
    }
    async Task Inventory()
    {
        long lastSample = 0;
        int failures = 0, previousEpoch = -1;
        while (!lifetime.IsCancellationRequested) {
            if (!ShouldPoll) {
                lastSample = 0;
                previousEpoch = -1;
                try { await inventoryWake.WaitAsync(lifetime.Token); }
                catch (OperationCanceledException) { break; }
                continue;
            }
            try {
                var rows = readInventory();
                var now = DateTime.UtcNow;
                long stamp = Stopwatch.GetTimestamp();
                double interval = lastSample == 0 ? 0 : Stopwatch.GetElapsedTime(lastSample, stamp).TotalSeconds;
                int epoch = Volatile.Read(ref observationEpoch);
                bool usableInterval = ObservationActive && interval is >= .5 and <= 3 && epoch == previousEpoch;
                if (ShouldPoll) PublishInventory(rows, now, interval, usableInterval);
                lastSample = stamp;
                previousEpoch = epoch;
                failures = 0;
                inventoryError = null;
            } catch (Exception e) {
                failures = Math.Min(failures + 1, 5);
                inventoryError = e.Message;
                previousEpoch = -1;
            }
            int delay = failures == 0 ? 1000 : Math.Min(30000, 1000 << failures);
            try { await inventoryWake.WaitAsync(delay, lifetime.Token); }
            catch (OperationCanceledException) { break; }
        }
    }
    void PublishInventory(ConnectionRow[] rows, DateTime now, double interval, bool usableInterval)
    {
        var exact = rows.GroupBy(r => r.Key).ToDictionary(g => g.Key, g => g.ToArray());
        var endpoints = rows.GroupBy(r => (r.Key.Protocol, r.Key.LocalPort)).ToDictionary(g => g.Key, g => g.ToArray());
        var owners = new Dictionary<FlowKey, ConnectionRow>();
        ConnectionRow Owner(FlowKey flow)
        {
            if (owners.TryGetValue(flow, out var value)) return value;
            if (exact.TryGetValue(flow, out var same)) {
                string mode = flow.Protocol == 6 ? "Exact TCP endpoint owner" : "UDP bound endpoint owner";
                return owners[flow] = ConnectionInventory.Owner(flow, same, mode);
            }
            return owners[flow] = ConnectionInventory.Attribute(flow,
                endpoints.GetValueOrDefault((flow.Protocol, flow.LocalPort)) ?? Array.Empty<ConnectionRow>());
        }
        lock (sync) {
            foreach (var row in rows)
                if (!flows.ContainsKey(row.Key) && flows.Count < 8192) flows[row.Key] = new() { First = now, Last = now };
            foreach (var item in processData.Values) item.IntervalUp = item.IntervalDown = 0;
            var views = new List<FlowView>(flows.Count);
            foreach (var (key, flow) in flows.ToArray()) {
                bool present = exact.ContainsKey(key);
                bool measured = flow.Packets > 0;
                if (!present && (!measured || (now - flow.Last).TotalMinutes > 2)) { flows.Remove(key); continue; }
                var row = Owner(key);
                long up = flow.Up - flow.PreviousUp;
                long down = flow.Down - flow.PreviousDown;
                long count = flow.Packets - flow.PreviousPackets;
                int owner = flow.LastOwner == null || flow.LastOwner == row.Pid ? row.Pid : 0;
                if (count > 0) {
                    if (key.Loopback && Owner(key.Reverse).Pid == owner)
                        count -= flow.MirrorPackets - flow.PreviousMirrorPackets;
                    if (!processData.TryGetValue(owner, out var aggregate)) {
                        if (processData.Count >= 8192) {
                            var oldest = processData.Where(x => x.Key != 0).MinBy(x => x.Value.LastObserved);
                            processData.Remove(oldest.Key);
                        }
                        processData[owner] = aggregate = new();
                    }
                    aggregate.Up += up; aggregate.Down += down; aggregate.Packets += count;
                    aggregate.IntervalUp += up; aggregate.IntervalDown += down; aggregate.LastObserved = now;
                }
                flow.LastOwner = row.Pid;
                flow.PreviousUp = flow.Up; flow.PreviousDown = flow.Down;
                flow.PreviousPackets = flow.Packets; flow.PreviousMirrorPackets = flow.MirrorPackets;
                bool rates = measured && usableInterval;
                double speedUp = rates ? up / interval : 0;
                double speedDown = rates ? down / interval : 0;
                if (measured) {
                    flow.History.Enqueue(new(now, (long)speedUp, (long)speedDown, rates));
                    while (flow.History.Count > 120) flow.History.Dequeue();
                }
                string state = present ? row.State : "Observed";
                views.Add(new(key, row.Pid, row.Process, state, row.Attribution, (now - flow.First).TotalSeconds, flow.Packets,
                    flow.Up, flow.Down, speedUp, speedDown, measured) { RatesAvailable = rates });
            }
            var visiblePids = rows.Select(r => r.Pid).ToHashSet();
            foreach (var (pid, data) in processData.ToArray()) {
                if (pid != 0 && !visiblePids.Contains(pid) && (now - data.LastObserved).TotalMinutes > 2)
                    processData.Remove(pid);
            }
            Volatile.Write(ref processSnapshot, processData.ToDictionary(p => p.Key, p => new ProcessTrafficView(true,
                usableInterval ? p.Value.IntervalUp / interval : 0, usableInterval ? p.Value.IntervalDown / interval : 0,
                p.Value.Up, p.Value.Down, p.Value.Packets, now, usableInterval)));
            Volatile.Write(ref latest, views.ToArray());
        }
    }
    public FlowView[] Snapshot()
    {
        return Volatile.Read(ref latest);
    }
    public void ClearPacketHistory()
    {
        lock (packetSync)
        {
            packetCutoff = Stopwatch.GetTimestamp();
            packets.Clear();
            retainedBytes = 0;
            Interlocked.Increment(ref packetId);
        }
    }

    public void ClearConnectionStatistics()
    {
        lock (sync)
        {
            flowCutoff = Stopwatch.GetTimestamp();
            Interlocked.Increment(ref observationEpoch);
            flows.Clear();
            processData.Clear();
            Volatile.Write(ref processSnapshot, new Dictionary<int, ProcessTrafficView>());
            Volatile.Write(ref latest, latest.Where(row => row.State != "Observed").Select(row => row with {
                ObservedSeconds = 0, Packets = 0, UploadBytes = 0, DownloadBytes = 0,
                UploadBps = 0, DownloadBps = 0, Measured = false, RatesAvailable = false
            }).ToArray());
        }
        WakeInventory();
    }
    public ProcessTrafficView ProcessTraffic(int pid)
    {
        var current = Volatile.Read(ref processSnapshot).GetValueOrDefault(pid);
        if (current == null) return new(false, 0, 0, 0, 0, 0, null);
        if (!ObservationActive || current.UpdatedUtc is not { } updated || DateTime.UtcNow - updated > TimeSpan.FromSeconds(3))
            return current with { RatesAvailable = false };
        return current;
    }
    public PacketSample[] Packets(FlowKey flow = null)
    {
        PacketSample[] snapshot;
        lock (packetSync) snapshot = packets.ToArray();
        return flow == null ? snapshot : snapshot.Where(p => flow.Matches(p.Flow)).ToArray();
    }
    public (DateTime time, string host)[] RecentDnsQuestions()
    {
        var packets = Packets();
        var result = new List<(DateTime, string)>(3);
        var now = DateTime.UtcNow;
        for (int i = packets.Length - 1; i >= 0 && result.Count < 3; i--)
        {
            var item = packets[i];
            if (now - item.Time > TimeSpan.FromSeconds(60)) continue;
            if (item.Header.Protocol != 17 || item.Header.DestinationPort != 53) continue;
            var name = DnsQuestion.ReadHost(item.Data.AsSpan(item.Header.PayloadOffset, item.Header.Length - item.Header.PayloadOffset));
            if (name != null) result.Add((item.Time, name));
        }
        return result.ToArray();
    }
    public bool TryHistory(FlowKey key, out RatePoint[] points)
    {
        points = null;
        if (!Monitor.TryEnter(sync)) return false;
        try { points = flows.TryGetValue(key, out var flow) ? flow.History.ToArray() : Array.Empty<RatePoint>(); return true; }
        finally { Monitor.Exit(sync); }
    }
    public string StartCapture(string filter, bool allowDriverLoad = false)
    {
        lock (captureLock) {
            if (capturing) return null;
            if(captureHandle!=IntPtr.Zero)StopCapture();
            if (!DriverChecks.Compile(filter, out var error)) return error;
            // NO_INSTALL prevents silent driver installation. SNIFF + RECV_ONLY never blocks or modifies packets.
            captureHandle = N.WinDivertOpen(filter, 0, -1000, 0x1ul | 0x4ul | (allowDriverLoad?0ul:0x10ul));
            if (captureHandle == new IntPtr(-1)) { int code = Marshal.GetLastWin32Error(); captureHandle = IntPtr.Zero; return "Capture open failed: " + code + " — " + new System.ComponentModel.Win32Exception(code).Message; }
            CaptureFilter = filter;
            capturing = true; Status = "OBSERVING · passive capture · " + filter;
            Interlocked.Increment(ref observationEpoch);
            WakeInventory();
            captureThread = new Thread(() => {
                byte[] buffer = new byte[65535]; var address = new Addr();
                while (capturing) { if (N.WinDivertRecv(captureHandle, buffer, (uint)buffer.Length, out uint length, ref address)) Record(buffer, (int)length, address); else if (capturing) { Status = "Capture receive failed: " + Marshal.GetLastWin32Error(); break; } }
                capturing = false;
                Interlocked.Increment(ref observationEpoch);
                WakeInventory();
            }) { IsBackground = true, Name = "Studio passive capture" }; captureThread.Start(); return null;
        }
    }
    public void StopCapture()
    {
        lock (captureLock) {
            if (captureHandle == IntPtr.Zero) return; capturing = false;
            bool closed = !N.WinDivertShutdown(captureHandle, N.ShutdownReceive); if (closed) N.WinDivertClose(captureHandle);
            captureThread?.Join(); if (!closed) N.WinDivertClose(captureHandle); captureHandle = IntPtr.Zero; Status = "Packet capture stopped; connection inventory continues.";
        }
    }
    public void Dispose()
    {
        StopCapture();
        lifetime.Cancel();
        input.Writer.TryComplete();
        Task.WhenAll(consume, inventory).GetAwaiter().GetResult();
        inventoryWake.Dispose();
        lifetime.Dispose();
    }
}
