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
    public static HashSet<int> Ports(string names, bool tree) =>
        ExclusivePorts(Pids(names, tree), ConnectionInventory.Read());

    // A port-only matcher cannot prove ownership. Reject every shared,
    // unknown or ambiguous port across both address families, including
    // sockets of a different owner. Never guess from one matching row.
    internal static HashSet<int> ExclusivePorts(HashSet<int> selected, IEnumerable<ConnectionRow> rows)
    {
        if (selected.Count == 0) return new();
        return rows.Where(r => r.Key.LocalPort > 0)
            .GroupBy(r => (r.Key.Protocol << 16) | r.Key.LocalPort)
            .Where(g => g.All(r => r.Pid > 0 && selected.Contains(r.Pid))
                && g.Select(r => r.Pid).Distinct().Count() == 1)
            .Select(g => g.Key).ToHashSet();
    }
}
