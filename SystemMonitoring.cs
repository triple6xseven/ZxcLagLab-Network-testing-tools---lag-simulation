using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

[Flags]
enum MonitorGroups
{
    None = 0,
    Cpu = 1,
    Ram = 2,
    Disk = 4,
    Network = 8,
    Temperature = 16,
    Process = 32,
    All = Cpu | Ram | Disk | Network | Temperature | Process
}

enum MonitorState { Disabled, WarmingUp, Available, NoData, Unsupported, Error, RetryLimit, ProcessExited }

sealed record MonitorDevice(string Id, string Name)
{
    public override string ToString() => Name;
}

sealed record MonitorReading(MonitorGroups Group, MonitorState State, string Source = "", string Detail = "")
{
    public DateTimeOffset Timestamp { get; init; } = DateTimeOffset.UtcNow;
    public double? IntervalSeconds { get; init; }
    public string DeviceName { get; init; }
    public double? CpuPercent { get; init; }
    public double? MemoryUsedBytes { get; init; }
    public double? MemoryAvailableBytes { get; init; }
    public double? MemoryTotalBytes { get; init; }
    public double? DiskReadBytesPerSecond { get; init; }
    public double? DiskWriteBytesPerSecond { get; init; }
    public double? DiskActivePercent { get; init; }
    public double? NetworkReceiveBytesPerSecond { get; init; }
    public double? NetworkSendBytesPerSecond { get; init; }
    public double? ProcessReadBytesPerSecond { get; init; }
    public double? ProcessWriteBytesPerSecond { get; init; }
    public double? ProcessOtherBytesPerSecond { get; init; }
    public double? CpuTemperatureCelsius { get; init; }
    public double? GpuTemperatureCelsius { get; init; }
}

interface IMonitorSource : IDisposable
{
    MonitorReading Poll();
    MonitorDevice[] Devices => Array.Empty<MonitorDevice>();
}

/// <summary>Tracks the demand union supplied by the UI. Each enabled source has one cancellable worker.</summary>
sealed class SystemMonitor : IDisposable
{
    public static readonly IReadOnlyList<MonitorGroups> Groups = Array.AsReadOnly(new[]
    {
        MonitorGroups.Cpu, MonitorGroups.Ram, MonitorGroups.Disk,
        MonitorGroups.Network, MonitorGroups.Temperature, MonitorGroups.Process
    });
    const int HistoryLimit = 120;
    readonly object gate = new();
    readonly Dictionary<MonitorGroups, Slot> slots = Groups.ToDictionary(group => group, group => new Slot(group));
    readonly Func<MonitorGroups, string, int, IMonitorSource> open;
    readonly TimeSpan interval;
    bool disposed;

    sealed class Slot(MonitorGroups group)
    {
        public MonitorReading Current = new(group, MonitorState.Disabled);
        public readonly Queue<MonitorReading> History = new(HistoryLimit);
        public MonitorDevice[] Devices = Array.Empty<MonitorDevice>();
        public Session Session;
        public Task Tail = Task.CompletedTask;
    }
    sealed class Session(string selection, int processId)
    {
        public readonly CancellationTokenSource Stop = new();
        public readonly string Selection = selection;
        public readonly int ProcessId = processId;
        public bool Finished;
    }

    public SystemMonitor() : this(WindowsMonitorSources.Open, TimeSpan.FromSeconds(1)) { }
    internal SystemMonitor(Func<MonitorGroups, string, int, IMonitorSource> open, TimeSpan interval)
    {
        this.open = open;
        this.interval = interval;
    }

    public void Configure(MonitorGroups demanded, string diskId = null, string interfaceId = null, int processId = 0)
    {
        lock (gate)
        {
            if (disposed) return;
            foreach (var group in Groups)
            {
                var slot = slots[group];
                string selection = group == MonitorGroups.Disk ? diskId : group == MonitorGroups.Network ? interfaceId : null;
                if (string.IsNullOrWhiteSpace(selection)) selection = null;
                int pid = group == MonitorGroups.Process ? processId : 0;
                bool enabled = (demanded & group) != 0;
                if (enabled && slot.Session is { } existing && existing.Selection == selection && existing.ProcessId == pid)
                    continue;
                if (!enabled && slot.Session == null && slot.Current.State == MonitorState.Disabled)
                    continue;
                if (enabled && group == MonitorGroups.Process && pid <= 0 && slot.Session == null && slot.Current.State == MonitorState.NoData)
                    continue;

                if (slot.Session is { Finished: false } old) old.Stop.Cancel();
                slot.Session = null;
                slot.History.Clear();
                slot.Current = new(group, enabled ? MonitorState.WarmingUp : MonitorState.Disabled);
                if (!enabled) continue;

                // Terminal groups without a usable source need no background work.
                if (group == MonitorGroups.Process && pid <= 0)
                {
                    slot.Current = new(group, MonitorState.NoData, Detail: "Select a process.");
                    continue;
                }
                var prior = slot.Tail;
                var session = new Session(selection, pid);
                slot.Session = session;
                slot.Tail = Task.Run(() => Run(group, slot, session, prior));
            }
        }
    }

    async Task Run(MonitorGroups group, Slot slot, Session session, Task prior)
    {
        var token = session.Stop.Token;
        IMonitorSource source = null;
        try
        {
            // A new selection waits for the prior native read and disposal before opening its source.
            await prior.ConfigureAwait(false);
            int consecutiveErrors = 0;
            while (!token.IsCancellationRequested)
            {
                var sourceName = "";
                try
                {
                    source ??= open(group, session.Selection, session.ProcessId);
                    if (token.IsCancellationRequested) break;
                    var reading = source.Poll();
                    sourceName = reading.Source;
                    if (reading.State == MonitorState.Error) throw new InvalidOperationException(reading.Detail);
                    Publish(slot, session, reading, source.Devices);
                    consecutiveErrors = 0;
                    if (reading.State is MonitorState.Unsupported or MonitorState.ProcessExited) break;
                    await Task.Delay(interval, token).ConfigureAwait(false);
                }
                catch (OperationCanceledException) when (token.IsCancellationRequested) { break; }
                catch (Exception error)
                {
                    Release(ref source);
                    if (token.IsCancellationRequested) break;
                    consecutiveErrors++;
                    bool stopped = consecutiveErrors >= 4;
                    string detail = error.Message;
                    if (stopped) detail += " Re-enable the group to retry.";
                    Publish(slot, session, new(group, stopped ? MonitorState.RetryLimit : MonitorState.Error, sourceName, detail));
                    if (stopped) break;
                    await Task.Delay(interval * Math.Pow(2, consecutiveErrors - 1), token).ConfigureAwait(false);
                }
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        finally
        {
            Release(ref source);
            lock (gate)
            {
                session.Finished = true;
                session.Stop.Dispose();
            }
        }
    }

    static void Release(ref IMonitorSource source)
    {
        try { source?.Dispose(); }
        catch (Exception) { /* An unavailable provider must not block other groups from stopping. */ }
        finally { source = null; }
    }

    void Publish(Slot slot, Session session, MonitorReading reading, MonitorDevice[] devices = null)
    {
        lock (gate)
        {
            if (slot.Session != session || session.Stop.IsCancellationRequested) return;
            slot.Current = reading;
            if (devices != null) slot.Devices = devices;
            if (slot.History.Count == HistoryLimit) slot.History.Dequeue();
            slot.History.Enqueue(reading);
        }
    }

    public MonitorReading Get(MonitorGroups group)
    {
        lock (gate) return slots.TryGetValue(group, out var slot) ? slot.Current : new(group, MonitorState.Disabled);
    }

    public MonitorReading[] History(MonitorGroups group)
    {
        lock (gate) return slots.TryGetValue(group, out var slot) ? slot.History.ToArray() : Array.Empty<MonitorReading>();
    }

    public MonitorDevice[] Devices(MonitorGroups group)
    {
        lock (gate) return slots.TryGetValue(group, out var slot) ? (MonitorDevice[])slot.Devices.Clone() : Array.Empty<MonitorDevice>();
    }

    internal Task WhenStopped(MonitorGroups group)
    {
        lock (gate) return slots[group].Tail;
    }

    public void Dispose()
    {
        Task[] workers;
        lock (gate)
        {
            if (disposed) return;
            disposed = true;
            foreach (var slot in slots.Values)
                if (slot.Session is { Finished: false } session) session.Stop.Cancel();
            workers = slots.Values.Select(slot => slot.Tail).ToArray();
        }
        Task.WhenAll(workers).GetAwaiter().GetResult();
    }
}
