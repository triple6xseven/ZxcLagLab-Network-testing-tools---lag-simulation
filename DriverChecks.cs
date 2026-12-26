using System;
using System.Runtime.InteropServices;

static class DriverChecks
{
    public static bool Compile(string filter, out string diagnostic)
    {
        bool ok = N.WinDivertHelperCompileFilter(filter, 0, IntPtr.Zero, 0, out var error, out uint position);
        diagnostic = ok ? "OK" : (Marshal.PtrToStringAnsi(error) ?? "Invalid filter") + " @ " + position;
        return ok;
    }
    public static int Run(bool open)
    {
        string[] filters = { "false", "(tcp or udp) and !impostor and not loopback and not icmp and not icmpv6", "udp and loopback and udp.DstPort == 59483", "tcp and (ip.SrcAddr == 127.0.0.1 or ip.DstAddr == 127.0.0.1)", "udp and (ipv6.SrcAddr == ::1 or ipv6.DstAddr == ::1)" };
        foreach (string filter in filters) { bool ok = Compile(filter, out var error); Console.WriteLine((ok ? "PASS " : "FAIL ") + filter + " : " + error); if (!ok) return 1; }
        int count=0;
        for(int mask=1;mask<8;mask++)for(int feedback=0;feedback<2;feedback++)for(int direction=0;direction<3;direction++)foreach(string ip in new[]{"","127.0.0.1","::1"})foreach(string port in new[]{"","59483"})foreach(bool loop in new[]{false,true}){
            var settings=new Settings{All=true,Tcp=(mask&1)!=0,Udp=(mask&2)!=0,Icmp=(mask&4)!=0,ProbeFeedback=feedback!=0,Dir=direction,Ip=ip,Port=port,Loop=loop};
            string filter=Engine.BuildFilter(settings,out var error);if(error=="err.baseline")continue;
            if(error!=null||!Compile(filter,out var detail)){Console.WriteLine("FAIL engine filter: "+filter);return 1;}count++;
        }
        Console.WriteLine("PASS "+count+" generated engine filters (protocols, directions, IPv4/IPv6, ports, loopback, probe modes)");
        if (open) {
            // Never install a driver implicitly from a diagnostic command.
            var handle = N.WinDivertOpen("false", 0, 0, 0x1 | 0x4 | 0x10);
            if (handle == new IntPtr(-1)) { int error = Marshal.GetLastWin32Error(); Console.WriteLine("Driver open failed: " + error); return 1; }
            N.WinDivertClose(handle); Console.WriteLine("PASS driver opened and closed; no traffic captured");
        }
        return 0;
    }
}
