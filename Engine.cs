using System;
using System.Buffers;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

// Список процессов и их сетевых портов (без создания объектов Process).
static class Procs {
    public static List<(int pid, int parent, string name)> Snapshot() {
        var r = new List<(int, int, string)>();
        IntPtr s = N.CreateToolhelp32Snapshot(2, 0);
        if (s == IntPtr.Zero || s == new IntPtr(-1)) return r;
        try {
            var e = new N.ProcEntry { Size = (uint)Marshal.SizeOf<N.ProcEntry>() };
            for (bool ok = N.Process32FirstW(s, ref e); ok; ok = N.Process32NextW(s, ref e)) r.Add(((int)e.Pid, (int)e.Parent, e.Exe ?? ""));
        } finally { N.CloseHandle(s); }
        return r;
    }

    // Имена через запятую (без .exe). tree = добавить и дочерние процессы.
    public static HashSet<int> Pids(string names, bool tree) {
        var set = new HashSet<string>((names ?? "").Split(new[] { ',', ';' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(x => x.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? x.Substring(0, x.Length - 4) : x), StringComparer.OrdinalIgnoreCase);
        var all = Snapshot(); var pids = new HashSet<int>();
        foreach (var p in all) {
            string n = p.name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? p.name.Substring(0, p.name.Length - 4) : p.name;
            if (set.Contains(n)) pids.Add(p.pid);
        }
        if (tree) {
            bool grew = true;
            while (grew) { grew = false; foreach (var p in all) if (!pids.Contains(p.pid) && pids.Contains(p.parent) && p.pid != p.parent) { pids.Add(p.pid); grew = true; } }
        }
        return pids;
    }

    // Ключ порта: (протокол << 16) | порт, протокол 6 = TCP, 17 = UDP.
    public static HashSet<int> Ports(string names, bool tree) {
        var pids = Pids(names, tree); var s = new HashSet<int>();
        if (pids.Count == 0) return s;
        foreach (var af in new[] { 2, 23 }) { Scan(s, pids, true, af); Scan(s, pids, false, af); }
        return s;
    }

    static void Scan(HashSet<int> s, HashSet<int> pids, bool tcp, int af) {
        int Get(IntPtr b, ref int sz) => tcp ? N.GetExtendedTcpTable(b, ref sz, false, af, 5, 0) : N.GetExtendedUdpTable(b, ref sz, false, af, 1, 0);
        int size = 0; Get(IntPtr.Zero, ref size);
        var buf = Marshal.AllocHGlobal(size + 64);
        try {
            size += 64; if (Get(buf, ref size) != 0) return;
            bool v4 = af == 2;
            int row = tcp ? (v4 ? 24 : 56) : (v4 ? 12 : 28), po = tcp ? (v4 ? 8 : 20) : (v4 ? 4 : 20), pi = tcp ? (v4 ? 20 : 52) : (v4 ? 8 : 24);
            int cnt = Marshal.ReadInt32(buf);
            for (int i = 0; i < cnt; i++) {
                int o = 4 + i * row;
                if (!pids.Contains(Marshal.ReadInt32(buf, o + pi))) continue;
                int pr = (ushort)Marshal.ReadInt16(buf, o + po); pr = ((pr & 0xFF) << 8) | (pr >> 8);
                s.Add(((tcp ? 6 : 17) << 16) | pr);
            }
        } finally { Marshal.FreeHGlobal(buf); }
    }
}

