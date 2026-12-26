using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Threading.Tasks;

// Короткие сигналы вкл/выкл/ошибка, сгенерированные в коде. Играют на выбранном устройстве через winmm:
// если выбрать не то устройство, которое слушает OBS («звук рабочего стола» = устройство по умолчанию), OBS сигнал не услышит.
static class Sfx {
    [StructLayout(LayoutKind.Sequential)] struct Fmt { public ushort Tag, Ch; public uint Rate, Bps; public ushort Align, Bits, Cb; }
    [StructLayout(LayoutKind.Sequential)] struct Hdr { public IntPtr Data; public uint Len, Rec; public IntPtr User; public uint Flags, Loops; public IntPtr Next, Rsv; }
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct Caps { public ushort Mid, Pid; public uint Ver; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Name; public uint Formats; public ushort Ch, Rsv; public uint Support; }

    [DllImport("winmm.dll")] static extern int waveOutGetNumDevs();
    [DllImport("winmm.dll", CharSet = CharSet.Unicode)] static extern int waveOutGetDevCaps(UIntPtr id, ref Caps c, int size);
    [DllImport("winmm.dll")] static extern int waveOutOpen(out IntPtr h, uint dev, ref Fmt f, IntPtr cb, IntPtr inst, uint flags);
    [DllImport("winmm.dll")] static extern int waveOutPrepareHeader(IntPtr h, IntPtr hdr, int size);
    [DllImport("winmm.dll")] static extern int waveOutWrite(IntPtr h, IntPtr hdr, int size);
    [DllImport("winmm.dll")] static extern int waveOutUnprepareHeader(IntPtr h, IntPtr hdr, int size);
    [DllImport("winmm.dll")] static extern int waveOutReset(IntPtr h);
    [DllImport("winmm.dll")] static extern int waveOutClose(IntPtr h);

    public static string[] Devices() {
        var r = new List<string>();
        try {
            int n = waveOutGetNumDevs();
            for (int i = 0; i < n; i++) { var c = new Caps(); if (waveOutGetDevCaps((UIntPtr)(uint)i, ref c, Marshal.SizeOf<Caps>()) == 0) r.Add(c.Name); else r.Add("#" + i); }
        } catch { }
        return r.ToArray();
    }

    // 0–2: effects off/on/error. 3–4: cursor locked/released.
    public static void Play(int kind, int dev, double volPct) {
        if (volPct <= 0) return;
        try {
            var pcm = Tone(kind, Math.Clamp(volPct / 100.0, 0, 1));
            var gc = GCHandle.Alloc(pcm, GCHandleType.Pinned);
            var fmt = new Fmt { Tag = 1, Ch = 1, Rate = 44100, Bps = 88200, Align = 2, Bits = 16, Cb = 0 };
            if (waveOutOpen(out var h, dev < 0 ? 0xFFFFFFFF : (uint)dev, ref fmt, IntPtr.Zero, IntPtr.Zero, 0) != 0) {
                gc.Free(); Log.W("sound: cannot open device " + dev); return;
            }
            int hs = Marshal.SizeOf<Hdr>();
            IntPtr hp = Marshal.AllocHGlobal(hs);
            Marshal.StructureToPtr(new Hdr { Data = gc.AddrOfPinnedObject(), Len = (uint)(pcm.Length * 2) }, hp, false);
            waveOutPrepareHeader(h, hp, hs); waveOutWrite(h, hp, hs);
            int ms = pcm.Length * 1000 / 44100 + 250;
            Task.Delay(ms).ContinueWith(_ => {
                try { waveOutReset(h); waveOutUnprepareHeader(h, hp, hs); waveOutClose(h); } catch { }
                Marshal.FreeHGlobal(hp); gc.Free();
            });
        } catch (Exception e) { Log.E("sound: " + e.Message); }
    }

    static short[] Tone(int kind, double vol) {
        const int rate = 44100;
        double[] f = kind switch {
            0 => new[] { 700.0, 440.0 },
            1 => new[] { 880.0, 1320.0 },
            3 => new[] { 510.0, 1760.0 },
            4 => new[] { 1760.0, 510.0 },
            _ => new[] { 300.0, 250.0 }
        };
        int seg = rate / (kind == 2 ? 9 : 11);
        var pcm = new short[seg * 2];
        for (int n = 0; n < 2; n++)
            for (int i = 0; i < seg; i++) {
                double t = i / (double)rate, env = Math.Min(1, i / 400.0) * Math.Min(1, (seg - i) / 800.0);
                pcm[n * seg + i] = (short)(Math.Sin(2 * Math.PI * f[n] * t) * env * 32767 * 0.6 * vol);
            }
        return pcm;
    }
}
