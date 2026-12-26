using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;

static class WindowsMonitorSources
{
    public static IMonitorSource Open(MonitorGroups group, string selection, int pid) => group switch
    {
        MonitorGroups.Cpu => new CpuSource(),
        MonitorGroups.Ram => new RamSource(),
        MonitorGroups.Disk => new PhysicalDiskSource(selection),
        MonitorGroups.Network => new InterfaceSource(selection),
        MonitorGroups.Temperature => new NvmlTemperature(),
        MonitorGroups.Process => new ProcessSource(pid),
        _ => throw new ArgumentOutOfRangeException(nameof(group))
    };

    internal static double? Rate(ulong before, ulong current, double elapsed) =>
        elapsed > 0 && current >= before ? (current - before) / elapsed : null;

    sealed class CpuSource : IMonitorSource
    {
        const string Source = "GetSystemTimes";
        readonly PdhQuery multigroup;
        readonly IntPtr counter;
        (ulong idle, ulong total, long timestamp)? previous;

        public CpuSource()
        {
            if (NativeCounters.GetActiveProcessorGroupCount() <= 1) return;
            // GetSystemTimes covers one processor group on machines with more than 64 logical CPUs.
            var query = new PdhQuery();
            try
            {
                counter = query.Add(@"\Processor Information(_Total)\% Processor Time");
                multigroup = query;
            }
            catch { query.Dispose(); throw; }
        }

        public MonitorReading Poll()
        {
            const MonitorGroups group = MonitorGroups.Cpu;
            if (multigroup != null)
            {
                double? interval = multigroup.Collect();
                double? load = interval.HasValue ? multigroup.Value(counter) : null;
                return new(group, (load.HasValue ? MonitorState.Available : MonitorState.WarmingUp),
                    "PDH Processor Information(_Total)", "Busy time across logical processors.")
                    { CpuPercent = load, IntervalSeconds = interval };
            }
            if (!NativeCounters.GetSystemTimes(out ulong idle, out ulong kernel, out ulong user)) throw new Win32Exception();
            (ulong idle, ulong total, long timestamp) current = (idle, kernel + user, Stopwatch.GetTimestamp());
            var last = previous;
            previous = current;
            if (last is not { } p || idle < p.idle || current.total <= p.total)
                return new(group, MonitorState.WarmingUp, Source);
            double loadPercent = 100 * (1 - (double)(idle - p.idle) / (current.total - p.total));
            return new(group, MonitorState.Available, Source, "Busy time across logical processors.")
            {
                CpuPercent = Math.Clamp(loadPercent, 0, 100),
                IntervalSeconds = Stopwatch.GetElapsedTime(p.timestamp, current.timestamp).TotalSeconds
            };
        }

        public void Dispose() => multigroup?.Dispose();
    }

    sealed class RamSource : IMonitorSource
    {
        public MonitorReading Poll()
        {
            var memory = new NativeCounters.MemoryStatus { Size = (uint)Marshal.SizeOf<NativeCounters.MemoryStatus>() };
            if (!NativeCounters.GlobalMemoryStatusEx(ref memory)) throw new Win32Exception();
            return new(MonitorGroups.Ram, MonitorState.Available, "GlobalMemoryStatusEx", "Physical memory available to Windows.")
            {
                MemoryTotalBytes = memory.TotalPhysical,
                MemoryAvailableBytes = memory.AvailablePhysical,
                MemoryUsedBytes = memory.TotalPhysical - Math.Min(memory.TotalPhysical, memory.AvailablePhysical)
            };
        }
        public void Dispose() { }
    }

    sealed class InterfaceSource(string selectedId) : IMonitorSource
    {
        NetworkInterface[] interfaces = Array.Empty<NetworkInterface>();
        public MonitorDevice[] Devices { get; private set; } = Array.Empty<MonitorDevice>();
        long enumeratedAt;
        (string id, ulong receive, ulong send, long timestamp)? previous;

        public MonitorReading Poll()
        {
            const MonitorGroups group = MonitorGroups.Network;
            const string source = "Windows interface counters (.NET GetIPStatistics)";
            if (enumeratedAt == 0 || Stopwatch.GetElapsedTime(enumeratedAt) >= TimeSpan.FromSeconds(10))
            {
                interfaces = NetworkInterface.GetAllNetworkInterfaces();
                Devices = interfaces.OrderBy(i => i.Name).Select(i => new MonitorDevice(i.Id, i.Name)).ToArray();
                enumeratedAt = Stopwatch.GetTimestamp();
            }
            var selected = selectedId == null
                ? interfaces.FirstOrDefault(i => i.OperationalStatus == OperationalStatus.Up && i.NetworkInterfaceType != NetworkInterfaceType.Loopback)
                : interfaces.FirstOrDefault(i => i.Id == selectedId);
            if (selected == null || selected.OperationalStatus != OperationalStatus.Up)
            {
                previous = null;
                return new(group, MonitorState.NoData, source, "The selected interface is missing or inactive.") { DeviceName = selected?.Name };
            }

            var statistics = selected.GetIPStatistics();
            if (statistics.BytesReceived < 0 || statistics.BytesSent < 0)
            {
                previous = null;
                return new(group, MonitorState.NoData, source, "The interface did not report byte counters.") { DeviceName = selected.Name };
            }
            var current = (id: selected.Id, receive: (ulong)statistics.BytesReceived, send: (ulong)statistics.BytesSent, timestamp: Stopwatch.GetTimestamp());
            var last = previous;
            previous = current;
            if (last is not { } p || p.id != current.id)
                return new(group, MonitorState.WarmingUp, source) { DeviceName = selected.Name };

            double elapsed = Stopwatch.GetElapsedTime(p.timestamp, current.timestamp).TotalSeconds;
            double? receive = Rate(p.receive, current.receive, elapsed);
            double? send = Rate(p.send, current.send, elapsed);
            return new(group, receive.HasValue && send.HasValue ? MonitorState.Available : MonitorState.WarmingUp, source,
                "Total bytes at the selected interface, independent of packet capture.")
            {
                DeviceName = selected.Name,
                IntervalSeconds = elapsed,
                NetworkReceiveBytesPerSecond = receive,
                NetworkSendBytesPerSecond = send
            };
        }
        public void Dispose() { }
    }

    sealed class ProcessSource : IMonitorSource
    {
        const string Source = "Windows process time, working set and GetProcessIoCounters";
        readonly SafeProcessHandle handle;
        readonly string name;
        readonly int logicalProcessors;
        readonly bool missing;
        (ulong? time, NativeCounters.IoCounts? io, long timestamp)? previous;

        public ProcessSource(int pid)
        {
            logicalProcessors = Math.Max(1, (int)NativeCounters.GetActiveProcessorCount(ushort.MaxValue));
            // SYNCHRONIZE | PROCESS_QUERY_LIMITED_INFORMATION. This handle pins the selected PID lifetime.
            handle = NativeCounters.OpenProcess(0x00101000, false, pid);
            if (handle.IsInvalid)
            {
                int error = Marshal.GetLastWin32Error();
                handle.Dispose();
                if (error is not (87 or 1168)) throw new Win32Exception(error);
                missing = true;
                return;
            }

            var image = new StringBuilder(32768);
            uint length = (uint)image.Capacity;
            if (NativeCounters.QueryFullProcessImageNameW(handle, 0, image, ref length))
                name = Path.GetFileName(image.ToString());
        }

        public MonitorReading Poll()
        {
            const MonitorGroups group = MonitorGroups.Process;
            if (missing || NativeCounters.WaitForSingleObject(handle, 0) == 0)
                return new(group, MonitorState.ProcessExited, Source, "The selected process ended.") { DeviceName = name };

            var memory = new NativeCounters.ProcessMemory { Size = (uint)Marshal.SizeOf<NativeCounters.ProcessMemory>() };
            bool hasMemory = NativeCounters.K32GetProcessMemoryInfo(handle, ref memory, memory.Size);
            ulong? time = NativeCounters.GetProcessTimes(handle, out _, out _, out ulong kernel, out ulong user) ? kernel + user : null;
            NativeCounters.IoCounts? io = NativeCounters.GetProcessIoCounters(handle, out var counts) ? counts : null;
            if (!hasMemory && time == null && io == null) throw new Win32Exception();
            var current = (time, io, timestamp: Stopwatch.GetTimestamp());
            var last = previous;
            previous = current;
            double? elapsed = last is { } p ? Stopwatch.GetElapsedTime(p.timestamp, current.timestamp).TotalSeconds : null;
            double? cpu = elapsed > 0 && last?.time is ulong previousTime && time.HasValue
                ? Rate(previousTime, time.Value, elapsed.Value * TimeSpan.TicksPerSecond * logicalProcessors) * 100
                : null;
            double? ioRead = null, ioWrite = null, ioOther = null;
            if (elapsed > 0 && last?.io is { } before && io is { } after)
            {
                ioRead = Rate(before.ReadBytes, after.ReadBytes, elapsed.Value);
                ioWrite = Rate(before.WriteBytes, after.WriteBytes, elapsed.Value);
                ioOther = Rate(before.OtherBytes, after.OtherBytes, elapsed.Value);
            }

            return new(group, hasMemory || cpu.HasValue || ioRead.HasValue ? MonitorState.Available : MonitorState.WarmingUp, Source,
                "CPU is normalized to machine capacity. Memory is the working set. Process I/O can include file, network and device operations.")
            {
                DeviceName = name,
                IntervalSeconds = elapsed,
                CpuPercent = cpu.HasValue ? Math.Clamp(cpu.Value, 0, 100) : null,
                MemoryUsedBytes = hasMemory ? memory.WorkingSet.ToUInt64() : null,
                ProcessReadBytesPerSecond = ioRead,
                ProcessWriteBytesPerSecond = ioWrite,
                ProcessOtherBytesPerSecond = ioOther
            };
        }
        public void Dispose() => handle.Dispose();
    }
}

static class NativeCounters
{
    [StructLayout(LayoutKind.Sequential)]
    internal struct MemoryStatus
    {
        public uint Size, MemoryLoad;
        public ulong TotalPhysical, AvailablePhysical, TotalPageFile, AvailablePageFile, TotalVirtual, AvailableVirtual, AvailableExtendedVirtual;
    }
    [StructLayout(LayoutKind.Sequential)]
    internal struct ProcessMemory
    {
        public uint Size, PageFaultCount;
        public UIntPtr PeakWorkingSet, WorkingSet, QuotaPeakPagedPool, QuotaPagedPool, QuotaPeakNonPagedPool, QuotaNonPagedPool, PageFile, PeakPageFile;
    }
    [StructLayout(LayoutKind.Sequential)]
    internal struct IoCounts
    {
        public ulong ReadOperations, WriteOperations, OtherOperations, ReadBytes, WriteBytes, OtherBytes;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    internal static extern bool GetSystemTimes(out ulong idle, out ulong kernel, out ulong user);
    [DllImport("kernel32.dll")]
    internal static extern ushort GetActiveProcessorGroupCount();
    [DllImport("kernel32.dll")]
    internal static extern uint GetActiveProcessorCount(ushort groupNumber);
    [DllImport("kernel32.dll", SetLastError = true)]
    internal static extern bool GlobalMemoryStatusEx(ref MemoryStatus status);
    [DllImport("kernel32.dll", SetLastError = true)]
    internal static extern SafeProcessHandle OpenProcess(uint access, bool inherit, int processId);
    [DllImport("kernel32.dll", SetLastError = true)]
    internal static extern uint WaitForSingleObject(SafeProcessHandle handle, uint timeoutMs);
    [DllImport("kernel32.dll", SetLastError = true)]
    internal static extern bool GetProcessTimes(SafeProcessHandle handle, out ulong creation, out ulong exit, out ulong kernel, out ulong user);
    [DllImport("kernel32.dll", SetLastError = true)]
    internal static extern bool GetProcessIoCounters(SafeProcessHandle handle, out IoCounts counts);
    [DllImport("kernel32.dll", SetLastError = true)]
    internal static extern bool K32GetProcessMemoryInfo(SafeProcessHandle handle, ref ProcessMemory memory, uint size);
    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode, ExactSpelling = true)]
    internal static extern bool QueryFullProcessImageNameW(SafeProcessHandle handle, uint flags, StringBuilder name, ref uint length);
}
