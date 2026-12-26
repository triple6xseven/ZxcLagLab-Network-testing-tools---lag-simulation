using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

static class TrafficStudioTests
{
    public static async Task Run(Action<bool, string> check)
    {
        var tcp = new FlowKey(6, "127.0.0.1", 32001, "127.0.0.1", 32002);
        var tcpOwner = new ConnectionRow(tcp, 42, "fixture.exe", "Established", "");
        var another = tcpOwner with { Key = tcp with { RemotePort = 32003 }, Pid = 1 };
        check(ConnectionInventory.Attribute(tcp, new[] { tcpOwner, another }).Pid == 42, "TCP attribution matches remote endpoint, not local port alone");
        check(ConnectionInventory.Owner(tcp, new[] { tcpOwner, tcpOwner with { Pid = 0 } }, "Fixture").Pid == 0,
            "ambiguous duplicate endpoint ownership is unassigned");
        var candidate = tcp with { Protocol = 17 };
        var udp = new ConnectionRow(candidate with { LocalAddress = "0.0.0.0", RemoteAddress = "", RemotePort = 0 }, 43, "fixture.exe", "Bound endpoint", "");
        var udpV6 = udp with { Key = udp.Key with { LocalAddress = "::" }, Pid = 1 };
        check(ConnectionInventory.Attribute(candidate, new[] { udp, udpV6 }).Pid == 43,
            "UDP wildcard attribution preserves IP family");
        check(ConnectionInventory.Attribute(candidate, new[] { udp, udp with { Pid = 0 } }).Pid == 0,
            "ambiguous UDP bind with unavailable PID is unassigned");

        int polls = 0;
        byte[] packet = StudioTests.Udp(new byte[] { 1, 2, 3 }, 32001, 32002);
        var reverseUdp = udp with { Key = udp.Key with { LocalPort = 32002 } };
        using var studio = new TrafficStudio(false, () => { Interlocked.Increment(ref polls); return new[] { tcpOwner, udp, reverseUdp }; });
        await Task.Delay(100);
        check(Volatile.Read(ref polls) == 0 && studio.Snapshot().Length == 0, "idle studio does not poll connection tables");
        studio.SetInventoryDemand(true);
        await WaitFor(() => studio.Snapshot().Any(row => row.Key == tcp));
        check(Volatile.Read(ref polls) > 0 && !studio.ProcessTraffic(43).Measured, "endpoint demand resumes inventory without fabricated process data");
        studio.SetEngineObservation(true);
        studio.Record(packet, packet.Length, new Addr { Flags = 0x20000 });
        await WaitFor(() => studio.ProcessTraffic(43).Measured && studio.ProcessTraffic(43).RatesAvailable);
        var observed = studio.ProcessTraffic(43);
        check(observed.UploadBytes == packet.Length && observed.DownloadBytes == packet.Length && observed.Packets == 1,
            "same-process loopback attributes directions separately and counts the packet once");
        studio.SetEngineObservation(false);
        check(!studio.ProcessTraffic(43).RatesAvailable && studio.ProcessTraffic(43).UploadBytes == packet.Length,
            "stopping capture invalidates rates and retains historical totals");
        studio.SetInventoryDemand(false);
        await Task.Delay(150);
        int stopped = Volatile.Read(ref polls);
        await Task.Delay(1150);
        check(Volatile.Read(ref polls) == stopped, "stopping the last inventory consumer stops subsequent polls");
        studio.SetInventoryDemand(true);
        await WaitFor(() => Volatile.Read(ref polls) > stopped);
        check(!studio.ProcessTraffic(43).RatesAvailable, "re-enabled inventory leaves inactive capture rates unavailable");
        studio.ClearPacketHistory();
        check(studio.Packets().Length == 0 && studio.RetainedBytes == 0 &&
            studio.ProcessTraffic(43).Packets == 1, "clearing packet history preserves connection statistics");
        studio.Record(packet, packet.Length, new Addr { Flags = 0x20000 });
        await WaitFor(() => studio.Packets().Length == 1);
        studio.ClearConnectionStatistics();
        check(!studio.ProcessTraffic(43).Measured && studio.Packets().Length == 1 &&
            studio.Snapshot().Any(row => row.Key == tcp) && studio.Snapshot().All(row => !row.Measured),
            "resetting connection statistics preserves live endpoints and packet history");
        studio.Record(packet, packet.Length, new Addr { Flags = 0x20000 });
        await WaitFor(() => studio.ProcessTraffic(43).Measured);
        check(studio.ProcessTraffic(43).Packets == 1, "only post-reset packets count towards connection statistics");
    }

    static async Task WaitFor(Func<bool> condition)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(6));
        while (!condition()) await Task.Delay(20, timeout.Token);
    }
}
