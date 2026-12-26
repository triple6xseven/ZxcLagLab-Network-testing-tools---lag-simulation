using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;

sealed class PhysicalDiskSource : IMonitorSource
{
    const string Source = "Windows PDH PhysicalDisk";
    readonly string selection;
    readonly PdhQuery query = new();
    readonly IntPtr read, write, idle;
    public MonitorDevice[] Devices { get; private set; } = Array.Empty<MonitorDevice>();

    public PhysicalDiskSource(string selection)
    {
        this.selection = selection;
        try
        {
            // English counter names are localized by PDH. Formatted arrays expose current instance names.
            read = query.Add(@"\PhysicalDisk(*)\Disk Read Bytes/sec");
            write = query.Add(@"\PhysicalDisk(*)\Disk Write Bytes/sec");
            idle = query.TryAdd(@"\PhysicalDisk(*)\% Idle Time");
        }
        catch { query.Dispose(); throw; }
    }

    public MonitorReading Poll()
    {
        const MonitorGroups group = MonitorGroups.Disk;
        double? elapsed = query.Collect();
        var reads = query.Values(read);
        var writes = query.Values(write);
        var entries = reads.Keys.Union(writes.Keys).OrderBy(name => name == "_Total" ? "" : name, StringComparer.Ordinal).ToArray();
        if (!Devices.Select(device => device.Id).SequenceEqual(entries))
            Devices = entries.Select(name => new MonitorDevice(name, name)).ToArray();

        string disk = selection ?? entries.FirstOrDefault();
        if (disk == null || !entries.Contains(disk))
        {
            var state = elapsed.HasValue ? MonitorState.NoData : MonitorState.WarmingUp;
            return new(group, state, Source, "The selected physical disk instance is unavailable.") { DeviceName = disk };
        }

        double? readRate = elapsed.HasValue ? reads.GetValueOrDefault(disk) : null;
        double? writeRate = elapsed.HasValue ? writes.GetValueOrDefault(disk) : null;
        // _Total is useful for rates, but a single active percentage across disks is ambiguous.
        double? idlePercent = elapsed.HasValue && disk != "_Total" && idle != IntPtr.Zero
            ? query.Values(idle).GetValueOrDefault(disk) : null;
        double? active = idlePercent is >= 0 and <= 100 ? 100 - idlePercent.Value : null;
        var status = readRate.HasValue || writeRate.HasValue || active.HasValue
            ? MonitorState.Available : elapsed.HasValue ? MonitorState.NoData : MonitorState.WarmingUp;
        return new(group, status, Source, "Physical disk transfer rates. Activity is 100% minus time idle for one disk.")
        {
            IntervalSeconds = elapsed,
            DeviceName = disk,
            DiskReadBytesPerSecond = readRate,
            DiskWriteBytesPerSecond = writeRate,
            DiskActivePercent = active
        };
    }

    public void Dispose() => query.Dispose();
}

sealed class PdhQuery : IDisposable
{
    const uint MoreData = 0x800007D2;
    const uint NoInstance = 0x800007D1;
    const uint NoData = 0x800007D5;
    const uint InvalidCounterData = 0xC0000BBA;
    const uint InvalidData = 0xC0000BC6;
    const uint FormatDoubleNoCap = 0x00000200 | 0x00008000;
    IntPtr handle;
    long previous;

    [StructLayout(LayoutKind.Sequential)]
    struct FormattedValue
    {
        public uint Status;
        public double Double;
        public readonly double? ValidValue => Status is 0 or 1 && double.IsFinite(Double) && Double >= 0 ? Double : null;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct FormattedItem
    {
        public IntPtr Name;
        public FormattedValue Value;
    }

    public PdhQuery() => Check(PdhOpenQueryW(null, IntPtr.Zero, out handle), "opening query");

    public IntPtr Add(string path)
    {
        Check(PdhAddEnglishCounterW(handle, path, IntPtr.Zero, out var counter), path);
        return counter;
    }

    public IntPtr TryAdd(string path) =>
        PdhAddEnglishCounterW(handle, path, IntPtr.Zero, out var counter) == 0 ? counter : IntPtr.Zero;

    public double? Collect()
    {
        uint status = PdhCollectQueryData(handle);
        if (status != NoData) Check(status, "collecting samples");
        long now = Stopwatch.GetTimestamp();
        double? interval = previous == 0 ? null : Stopwatch.GetElapsedTime(previous, now).TotalSeconds;
        previous = now;
        return interval;
    }

    public double? Value(IntPtr counter)
    {
        uint status = PdhGetFormattedCounterValue(counter, FormatDoubleNoCap, IntPtr.Zero, out var value);
        if (Unavailable(status)) return null;
        Check(status, "reading scalar value");
        return value.ValidValue;
    }

    public Dictionary<string, double?> Values(IntPtr counter)
    {
        var result = new Dictionary<string, double?>(StringComparer.Ordinal);
        uint size = 0;
        uint status = PdhGetFormattedCounterArrayW(counter, FormatDoubleNoCap, ref size, out _, IntPtr.Zero);
        if (Unavailable(status) || status == 0 && size == 0) return result;
        if (status != MoreData) Check(status, "sizing instance buffer");
        if (size == 0 || size > 8 * 1024 * 1024) throw new InvalidOperationException("Unexpected PDH instance buffer size.");
        IntPtr buffer = Marshal.AllocHGlobal((int)size);
        try
        {
            status = PdhGetFormattedCounterArrayW(counter, FormatDoubleNoCap, ref size, out uint count, buffer);
            if (Unavailable(status) || status == MoreData) return result; // Instance list changed between the two API calls.
            Check(status, "reading instance values");
            int stride = Marshal.SizeOf<FormattedItem>();
            if (count > size / stride) throw new InvalidOperationException("Unexpected PDH instance count.");
            for (int index = 0; index < count; index++)
            {
                var item = Marshal.PtrToStructure<FormattedItem>(IntPtr.Add(buffer, index * stride));
                string name = Marshal.PtrToStringUni(item.Name);
                if (!string.IsNullOrEmpty(name)) result[name] = item.Value.ValidValue;
            }
            return result;
        }
        finally { Marshal.FreeHGlobal(buffer); }
    }

    // Rate counters can report either invalid-data status before PDH has two samples.
    static bool Unavailable(uint status) => status is NoInstance or NoData or InvalidData or InvalidCounterData;

    static void Check(uint status, string operation)
    {
        if (status != 0) throw new InvalidOperationException($"PDH error 0x{status:X8} while {operation}.");
    }

    public void Dispose()
    {
        if (handle == IntPtr.Zero) return;
        PdhCloseQuery(handle);
        handle = IntPtr.Zero;
    }

    [DllImport("pdh.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    static extern uint PdhOpenQueryW(string source, IntPtr userData, out IntPtr query);
    [DllImport("pdh.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    static extern uint PdhAddEnglishCounterW(IntPtr query, string path, IntPtr userData, out IntPtr counter);
    [DllImport("pdh.dll")]
    static extern uint PdhCollectQueryData(IntPtr query);
    [DllImport("pdh.dll")]
    static extern uint PdhGetFormattedCounterValue(IntPtr counter, uint format, IntPtr type, out FormattedValue value);
    [DllImport("pdh.dll", ExactSpelling = true)]
    static extern uint PdhGetFormattedCounterArrayW(IntPtr counter, uint format, ref uint size, out uint count, IntPtr buffer);
    [DllImport("pdh.dll")]
    static extern uint PdhCloseQuery(IntPtr query);
}
