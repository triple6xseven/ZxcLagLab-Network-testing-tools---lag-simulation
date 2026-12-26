using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net.NetworkInformation;
using System.Threading;
using System.Threading.Tasks;

static class MonitoringTests
{
    public static async Task<int> Run()
    {
        VerifyProbeStatistics();
        await VerifyLifecycle();
        await VerifyWindowsSources();
        return 0;
    }

    static void VerifyProbeStatistics()
    {
        var time = DateTimeOffset.UtcNow;
        var samples = new OverlayProbeSample[]
        {
            new(time.AddSeconds(-5), 0, "Success"),
            new(time.AddSeconds(-4), 8, "Success"),
            new(time.AddSeconds(-3), null, "NoReply"),
            new(time.AddSeconds(-2), 10, "Success"),
            new(time.AddSeconds(-1), 14, "Success"),
            new(time, null, "Error")
        };
        var view = new OverlayProbeView("test", "", samples[^1], samples);
        Assert(view.LossPercent == 20 && view.MeanJitter == 6,
            "one no-reply over five attempts and two variation pairs without interpolating gaps");
        var empty = view with { Samples = Array.Empty<OverlayProbeSample>() };
        Assert(empty.LossPercent == null && empty.MeanJitter == null && empty.LastSample.Status == "Error",
            "no fabricated metrics for empty window, last probe error still visible");
        Console.WriteLine("PASS ICMP statistics: real zero RTT, missing samples, loss denominator and error retention.");
    }

    static async Task VerifyLifecycle()
    {
        var calls = new ConcurrentDictionary<MonitorGroups, int>();
        var disposals = new ConcurrentDictionary<MonitorGroups, int>();
        int fail = 0;
        using var monitor = new SystemMonitor((group, selection, pid) => new TestSource(() =>
        {
            calls.AddOrUpdate(group, 1, (_, count) => count + 1);
            if (group == MonitorGroups.Disk && Volatile.Read(ref fail) == 1) throw new IOException("Test provider failed.");
            if (group == MonitorGroups.Temperature)
                return new MonitorReading(group, MonitorState.Unsupported, "Test provider");
            return new MonitorReading(group, MonitorState.Available, "Test provider") { DeviceName = selection ?? pid.ToString() };
        }, () => disposals.AddOrUpdate(group, 1, (_, count) => count + 1)), TimeSpan.FromMilliseconds(20));

        monitor.Configure(MonitorGroups.Cpu | MonitorGroups.Network, interfaceId: "A");
        await Until(() => monitor.Get(MonitorGroups.Network).DeviceName == "A", "initial interface selection");
        Assert(!calls.ContainsKey(MonitorGroups.Ram), "disabled RAM source was never opened");

        monitor.Configure(MonitorGroups.Cpu | MonitorGroups.Network, interfaceId: "B");
        await Until(() => monitor.Get(MonitorGroups.Network).DeviceName == "B", "changed interface selection");
        Assert(monitor.History(MonitorGroups.Network).All(reading => reading.DeviceName == "B"), "old interface samples removed");
        Assert(disposals.GetValueOrDefault(MonitorGroups.Network) == 1, "old interface source disposed before replacement");

        monitor.Configure(MonitorGroups.Cpu);
        await monitor.WhenStopped(MonitorGroups.Network);
        int stoppedReads = calls[MonitorGroups.Network];
        int activeReads = calls[MonitorGroups.Cpu];
        await Task.Delay(150);
        Assert(calls[MonitorGroups.Network] == stoppedReads && calls[MonitorGroups.Cpu] > activeReads, "no reads after disable; remaining source stays active");
        Assert(monitor.Get(MonitorGroups.Network).State == MonitorState.Disabled, "disabled state visible immediately");

        monitor.Configure(MonitorGroups.None);
        await monitor.WhenStopped(MonitorGroups.Cpu);
        monitor.Configure(MonitorGroups.Cpu);
        await Until(() => monitor.Get(MonitorGroups.Cpu).State == MonitorState.Available, "re-enable");

        Volatile.Write(ref fail, 1);
        monitor.Configure(MonitorGroups.Cpu | MonitorGroups.Disk, diskId: "A");
        await Until(() => monitor.Get(MonitorGroups.Disk).State == MonitorState.RetryLimit, "retry limit");
        await monitor.WhenStopped(MonitorGroups.Disk);
        Assert(calls[MonitorGroups.Disk] == 4 && monitor.Get(MonitorGroups.Cpu).State == MonitorState.Available, "four attempts with failure isolation");
        Volatile.Write(ref fail, 0);
        monitor.Configure(MonitorGroups.Cpu);
        monitor.Configure(MonitorGroups.Cpu | MonitorGroups.Disk, diskId: "B");
        await Until(() => monitor.Get(MonitorGroups.Disk).DeviceName == "B", "disk restart and selection");
        Assert(WindowsMonitorSources.Rate(100, 250, 0.5) == 300 && WindowsMonitorSources.Rate(150, 149, 1) == null,
            "byte deltas use actual elapsed time and detect resets");
        monitor.Configure(MonitorGroups.Cpu | MonitorGroups.Temperature);
        await Until(() => monitor.Get(MonitorGroups.Temperature).State == MonitorState.Unsupported, "missing sensor");
        await monitor.WhenStopped(MonitorGroups.Temperature);
        Assert(calls[MonitorGroups.Temperature] == 1 && monitor.Get(MonitorGroups.Temperature).GpuTemperatureCelsius == null,
            "unsupported sensor stops polling without publishing a fabricated temperature");
        Console.WriteLine("PASS monitor lifecycle: demand, disable, restart, selection replacement, disposal, failure isolation, bounded retries and counter resets.");
    }

    static async Task VerifyWindowsSources()
    {
        using var monitor = new SystemMonitor();
        var groups = MonitorGroups.Cpu | MonitorGroups.Ram | MonitorGroups.Disk | MonitorGroups.Network | MonitorGroups.Temperature | MonitorGroups.Process;
        monitor.Configure(groups, processId: Environment.ProcessId);
        await Until(() => monitor.Get(MonitorGroups.Cpu).State == MonitorState.Available &&
            monitor.Get(MonitorGroups.Process).CpuPercent.HasValue, "real CPU and process sources");
        var cpu = monitor.Get(MonitorGroups.Cpu);
        Assert(cpu.CpuPercent is >= 0 and <= 100 && cpu.IntervalSeconds > 0, "aggregate CPU busy percentage");
        var ram = monitor.Get(MonitorGroups.Ram);
        Assert(ram.MemoryAvailableBytes > 0 && ram.MemoryUsedBytes > 0 &&
            ram.MemoryUsedBytes + ram.MemoryAvailableBytes == ram.MemoryTotalBytes, "physical RAM accounting");
        var process = monitor.Get(MonitorGroups.Process);
        using (var current = Process.GetCurrentProcess())
        {
            double baseline = current.WorkingSet64;
            Assert(process.MemoryUsedBytes > 0 && Math.Abs(process.MemoryUsedBytes.Value - baseline) < Math.Max(baseline / 2, 16 * 1024 * 1024),
                "selected working set compared with Process.WorkingSet64");
        }
        Assert(process.ProcessReadBytesPerSecond.HasValue && process.ProcessWriteBytesPerSecond.HasValue, "selected process native transfer rates");
        Console.WriteLine($"PASS native CPU/RAM/process readers. CPU {cpu.CpuPercent:F1}% over {cpu.IntervalSeconds:F2} s. Physical RAM total {ram.MemoryTotalBytes:F0} B. Process working set {process.MemoryUsedBytes:F0} B.");

        await WaitFor(() => monitor.Devices(MonitorGroups.Disk).Length > 0 ||
            monitor.Get(MonitorGroups.Disk).State == MonitorState.RetryLimit, TimeSpan.FromSeconds(5));
        var disk = monitor.Get(MonitorGroups.Disk);
        var devices = monitor.Devices(MonitorGroups.Disk);
        if (devices.FirstOrDefault(device => device.Id != "_Total") is { } physicalDisk)
        {
            monitor.Configure(groups, diskId: physicalDisk.Id, processId: Environment.ProcessId);
            await Until(() => monitor.Get(MonitorGroups.Disk).State == MonitorState.Available &&
                monitor.Get(MonitorGroups.Disk).DeviceName == physicalDisk.Name, "real physical disk selection");
            disk = monitor.Get(MonitorGroups.Disk);
            Console.WriteLine($"PASS native disk selection. {physicalDisk.Name}: read {disk.DiskReadBytesPerSecond:F0}, write {disk.DiskWriteBytesPerSecond:F0} B/s. Active {disk.DiskActivePercent?.ToString("F1") ?? "unavailable"}%.");
        }
        else Console.WriteLine($"INFO native physical disk on host: {disk.State}. {disk.Detail}");

        var net = monitor.Get(MonitorGroups.Network);
        var availableInterface = NetworkInterface.GetAllNetworkInterfaces()
            .FirstOrDefault(i => i.OperationalStatus == OperationalStatus.Up && i.NetworkInterfaceType != NetworkInterfaceType.Loopback);
        if (availableInterface != null)
        {
            monitor.Configure(groups, interfaceId: availableInterface.Id, processId: Environment.ProcessId);
            await Until(() => monitor.Get(MonitorGroups.Network).State == MonitorState.Available &&
                monitor.Get(MonitorGroups.Network).DeviceName == availableInterface.Name, "real interface selection");
            net = monitor.Get(MonitorGroups.Network);
            Assert(net.NetworkReceiveBytesPerSecond >= 0 && net.NetworkSendBytesPerSecond >= 0, "nonnegative interface transfer rates");
            Console.WriteLine($"PASS native interface selection. {availableInterface.Name}: receive {net.NetworkReceiveBytesPerSecond:F0}, send {net.NetworkSendBytesPerSecond:F0} B/s.");
        }
        else Console.WriteLine($"INFO native interface on host: {net.State}. {net.Detail}");

        var temperature = monitor.Get(MonitorGroups.Temperature);
        Assert(temperature.CpuTemperatureCelsius is null or > 0 && temperature.GpuTemperatureCelsius is null or > 0,
            "missing temperatures are never measured as zero");
        Console.WriteLine($"INFO native temperature on host: {temperature.State}, GPU {temperature.GpuTemperatureCelsius?.ToString("F0") ?? "unavailable"} °C. {temperature.Detail}");

        using (var current = Process.GetCurrentProcess())
        {
            // Use the same time window and the same all-logical-processor denominator.
            using var reader = WindowsMonitorSources.Open(MonitorGroups.Process, null, Environment.ProcessId);
            var before = current.TotalProcessorTime;
            reader.Poll();
            var watch = Stopwatch.StartNew();
            while (watch.Elapsed < TimeSpan.FromMilliseconds(300))
                Thread.SpinWait(2000);
            var loaded = reader.Poll();
            current.Refresh();
            var after = current.TotalProcessorTime;
            var logical = Math.Max(1, NativeCounters.GetActiveProcessorCount(ushort.MaxValue));
            double comparison = (after - before).TotalSeconds / loaded.IntervalSeconds.Value / logical * 100;
            Assert(loaded.CpuPercent > 0 && Math.Abs(loaded.CpuPercent.Value - comparison) < 3,
                "normalized process CPU versus TotalProcessorTime over aligned interval");
            Console.WriteLine($"PASS loaded process CPU. Reader {loaded.CpuPercent:F2}%, aligned reference {comparison:F2}% over {loaded.IntervalSeconds:F2} s.");

            var start = current.TotalProcessorTime;
            var overhead = Stopwatch.StartNew();
            await Task.Delay(2200);
            current.Refresh();
            var sampledCpu = current.TotalProcessorTime - start;
            Console.WriteLine($"INFO monitor host load: process used {sampledCpu.TotalMilliseconds:F1} ms CPU over {overhead.Elapsed.TotalSeconds:F2} s idle with monitoring enabled, including runtime overhead.");
        }

        using var child = Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "WindowsPowerShell", "v1.0", "powershell.exe"),
            "-NoProfile -NonInteractive -Command Start-Sleep -Seconds 4")
        {
            CreateNoWindow = true,
            UseShellExecute = false,
            WindowStyle = ProcessWindowStyle.Hidden
        });
        monitor.Configure(MonitorGroups.Process, processId: child.Id);
        await Until(() => monitor.Get(MonitorGroups.Process).MemoryUsedBytes > 0, "live child process");
        await child.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(8));
        await Until(() => monitor.Get(MonitorGroups.Process).State == MonitorState.ProcessExited, "native termination");
        await monitor.WhenStopped(MonitorGroups.Process);
        Assert(monitor.Get(MonitorGroups.Process).CpuPercent == null, "no stale process values after exit");
        Console.WriteLine("PASS native process exit stops acquisition.");
    }

    static async Task Until(Func<bool> condition, string context)
    {
        if (!await WaitFor(condition, TimeSpan.FromSeconds(8))) throw new InvalidOperationException("Monitoring timed out: " + context);
    }
    static async Task<bool> WaitFor(Func<bool> condition, TimeSpan timeout)
    {
        var watch = Stopwatch.StartNew();
        while (!condition())
        {
            if (watch.Elapsed > timeout) return false;
            await Task.Delay(20);
        }
        return true;
    }
    static void Assert(bool condition, string context)
    {
        if (!condition) throw new InvalidOperationException("Monitoring assertion failed: " + context);
    }
    sealed class TestSource(Func<MonitorReading> read, Action close) : IMonitorSource
    {
        public MonitorReading Poll() => read();
        public void Dispose() => close();
    }
}
