using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;

record ConnectionRow(FlowKey Key, int Pid, string Process, string State, string Attribution)
{
    public string Protocol => Key.Protocol == 6 ? "TCP" : "UDP";
    public string Local => FormatEndpoint(Key.LocalAddress, Key.LocalPort);
    public string Remote => Key.RemotePort != 0 ? FormatEndpoint(Key.RemoteAddress, Key.RemotePort)
        : Key.Protocol == 17 ? "No UDP peer" : State == "Listen" ? "TCP listener" : "No TCP peer";
    internal static string FormatEndpoint(string host, int port) => host.Contains(':') ? $"[{host}]:{port}" : $"{host}:{port}";
}
static class ConnectionInventory
{
    public static ConnectionRow[] Read()
    {
        var names = Procs.Snapshot().GroupBy(p => p.pid).ToDictionary(g => g.Key, g => g.First().name);
        var result = new List<ConnectionRow>();
        foreach (int af in new[] { 2, 23 }) foreach (bool tcp in new[] { true, false }) {
            int Get(IntPtr p, ref int n) => tcp ? N.GetExtendedTcpTable(p, ref n, false, af, 5, 0) : N.GetExtendedUdpTable(p, ref n, false, af, 1, 0);
            for (int retry = 0; retry < 3; retry++) {
                int size = 0;
                int sizeError = Get(IntPtr.Zero, ref size);
                if (sizeError != 0 && sizeError != 122) throw new System.ComponentModel.Win32Exception(sizeError);
                if (size <= 0) break;
                IntPtr buffer = Marshal.AllocHGlobal(size); try {
                    int capacity = size, error = Get(buffer, ref size); if (error == 122) { if (retry == 2) throw new System.ComponentModel.Win32Exception(error); continue; } if (error != 0) throw new System.ComponentModel.Win32Exception(error);
                    int count = Marshal.ReadInt32(buffer), row = tcp ? (af == 2 ? 24 : 56) : (af == 2 ? 12 : 28);
                    if (count < 0 || count > (capacity - 4) / row) throw new InvalidOperationException("Invalid IP Helper table size");
                    for (int i = 0; i < count; i++) {
                        IntPtr p = IntPtr.Add(buffer, 4 + i * row); bool v4 = af == 2;
                        string Address(int offset, int scopeOffset = -1) { var b = new byte[v4 ? 4 : 16]; Marshal.Copy(IntPtr.Add(p, offset), b, 0, b.Length); return v4 ? new IPAddress(b).ToString() : new IPAddress(b, (uint)Marshal.ReadInt32(p, scopeOffset)).ToString(); }
                        int Port(int offset) => (Marshal.ReadByte(p, offset) << 8) | Marshal.ReadByte(p, offset + 1);
                        int pid = Marshal.ReadInt32(p, tcp ? (v4 ? 20 : 52) : (v4 ? 8 : 24));
                        string local = Address(tcp && v4 ? 4 : 0, 16), remote = tcp ? Address(v4 ? 12 : 24, 40) : "";
                        int lp = Port(tcp ? (v4 ? 8 : 20) : (v4 ? 4 : 20)), rp = tcp ? Port(v4 ? 16 : 44) : 0;
                        string state = tcp ? ((TcpState)Marshal.ReadInt32(p, v4 ? 0 : 48)).ToString() : "Bound endpoint";
                        result.Add(new(new((byte)(tcp ? 6 : 17), local, lp, remote, rp), pid, pid==0?"Unavailable":names.GetValueOrDefault(pid, "Unavailable"), state, pid == 0 ? "PID unavailable" : "IP Helper endpoint owner"));
                    }
                    break;
                } finally { Marshal.FreeHGlobal(buffer); }
            }
        }
        return result.ToArray();
    }
    public static ConnectionRow Attribute(FlowKey flow, ConnectionRow[] rows)
    {
        var matches = rows.Where(r => r.Key.Protocol == flow.Protocol && r.Key.LocalPort == flow.LocalPort
            && AddressMatches(r.Key.LocalAddress, flow.LocalAddress, flow.Protocol == 17)
            && (flow.Protocol == 17 || r.Key.RemoteAddress == flow.RemoteAddress && r.Key.RemotePort == flow.RemotePort)).ToArray();
        return Owner(flow, matches, flow.Protocol == 17 ? "UDP endpoint owner (estimate)" : "Exact TCP endpoint owner");
    }

    public static ConnectionRow Owner(FlowKey flow, ConnectionRow[] candidates, string attribution)
    {
        if (candidates.Length == 0) return new(flow, 0, "Unavailable", "Observed", "No endpoint owner found");
        if (candidates.Length == 1 && candidates[0].Pid == 0)
            return candidates[0] with { Key = flow, Attribution = "PID unavailable" };
        int pid = candidates[0].Pid;
        if (pid > 0 && candidates.All(r => r.Pid == pid))
            return candidates[0] with { Key = flow, Attribution = attribution };
        return new(flow, 0, "Unavailable", candidates[0].State, "Ambiguous endpoint ownership");
    }

    static bool AddressMatches(string local, string observed, bool wildcard)
    {
        if (local == observed) return true;
        return wildcard && (observed.Contains(':') ? local == "::" : local == "0.0.0.0");
    }
}
