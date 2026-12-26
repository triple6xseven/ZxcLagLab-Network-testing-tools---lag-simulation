using System;
using System.Runtime.InteropServices;

unsafe struct Addr {
    public long Ts; public uint Flags; public uint R2; public fixed byte D[64];
    public bool Out => (Flags & 0x20000) != 0;
}

static class N {
    public const int ShutdownReceive = 0x1;
    [DllImport("kernel32.dll")] public static extern bool AttachConsole(uint processId);
    const string W = "WinDivert.dll";
#if !LIGHT
    public delegate IntPtr HookProc(int code, IntPtr w, IntPtr l);
#endif

    [DllImport(W, CharSet = CharSet.Ansi, SetLastError = true)] public static extern IntPtr WinDivertOpen(string f, int layer, short prio, ulong flags);
    [DllImport(W, CharSet = CharSet.Ansi, SetLastError = true)] public static extern bool WinDivertHelperCompileFilter(string filter, int layer, IntPtr result, uint length, out IntPtr error, out uint position);
    [DllImport(W, SetLastError = true)] public static extern bool WinDivertRecv(IntPtr h, byte[] p, uint len, out uint rl, ref Addr a);
    [DllImport(W, SetLastError = true)] public static extern bool WinDivertSend(IntPtr h, byte[] p, uint len, out uint sl, ref Addr a);
    [DllImport(W)] public static extern bool WinDivertClose(IntPtr h);
    [DllImport(W, SetLastError = true)] public static extern bool WinDivertShutdown(IntPtr h, int how);
    [DllImport(W, SetLastError = true)] public static extern bool WinDivertSetParam(IntPtr h, int param, ulong value);
    [DllImport(W, SetLastError = true)] public static extern bool WinDivertHelperCalcChecksums(byte[] packet, uint length, ref Addr address, ulong flags);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    public struct ProcEntry {
        public uint Size, Usage, Pid; public IntPtr Heap; public uint Module, Threads, Parent; public int PriBase; public uint Flags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string Exe;
    }
    [DllImport("kernel32.dll", SetLastError = true)] public static extern IntPtr CreateToolhelp32Snapshot(uint flags, uint pid);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] public static extern bool Process32FirstW(IntPtr s, ref ProcEntry e);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] public static extern bool Process32NextW(IntPtr s, ref ProcEntry e);
    [DllImport("kernel32.dll")] public static extern bool CloseHandle(IntPtr h);

    [DllImport("iphlpapi.dll")] public static extern int GetExtendedTcpTable(IntPtr t, ref int sz, bool sort, int af, int cls, int r);
    [DllImport("iphlpapi.dll")] public static extern int GetExtendedUdpTable(IntPtr t, ref int sz, bool sort, int af, int cls, int r);

    [DllImport("user32.dll")] public static extern bool RegisterHotKey(IntPtr h, int id, uint mod, uint vk);
    [DllImport("user32.dll")] public static extern bool UnregisterHotKey(IntPtr h, int id);
#if !LIGHT
    [DllImport("user32.dll", CharSet = CharSet.Auto, SetLastError = true)] public static extern IntPtr SetWindowsHookEx(int id, HookProc p, IntPtr mod, uint tid);
    [DllImport("user32.dll")] public static extern bool UnhookWindowsHookEx(IntPtr h);
    [DllImport("user32.dll")] public static extern IntPtr CallNextHookEx(IntPtr h, int code, IntPtr w, IntPtr l);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] public static extern IntPtr GetModuleHandle(string n);
    [DllImport("user32.dll")] public static extern short GetAsyncKeyState(int vk);
    [DllImport("user32.dll")] public static extern void keybd_event(byte vk, byte scan, uint flags, UIntPtr extra);
#endif
    [DllImport("user32.dll", CharSet = CharSet.Auto)] public static extern int GetWindowLong(IntPtr h, int i);
    [DllImport("user32.dll", CharSet = CharSet.Auto)] public static extern int SetWindowLong(IntPtr h, int i, int v);

    [DllImport("winmm.dll")] public static extern uint timeBeginPeriod(uint ms);
    [DllImport("winmm.dll")] public static extern uint timeEndPeriod(uint ms);

    // --- DWM / acrylic (Glass, Vista, 7) ---
    [DllImport("user32.dll")] public static extern int SetWindowCompositionAttribute(IntPtr hwnd, ref WindowCompositionAttributeData data);
    [DllImport("dwmapi.dll")] public static extern int DwmExtendFrameIntoClientArea(IntPtr h, ref Margins m);
    [DllImport("dwmapi.dll")] public static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);
    [DllImport("dwmapi.dll")] public static extern int DwmIsCompositionEnabled(out bool enabled);

    public const int DWMWA_SYSTEMBACKDROP_TYPE = 38;   // Win11
    public const int DWMWA_USE_IMMERSIVE_DARK_MODE = 20;
    public const int DWMWA_WINDOW_CORNER_PREFERENCE = 33;
    public const int DWMSBT_NONE = 1, DWMSBT_MAINWINDOW = 2, DWMSBT_TRANSIENTWINDOW = 3, DWMSBT_TABBEDWINDOW = 4;
    public const int DWMWCP_DEFAULT = 0, DWMWCP_DONOTROUND = 1, DWMWCP_ROUND = 2, DWMWCP_ROUNDSMALL = 3;

    public struct Margins { public int L, R, T, B; }

    public enum AccentState { Disabled = 0, Gradient = 1, TransparentGradient = 2, BlurBehind = 3, AcrylicBlurBehind = 4, HostBackdrop = 5 }
    [StructLayout(LayoutKind.Sequential)]
    public struct AccentPolicy {
        public AccentState State; public int Flags; public uint GradientColor; public int AnimationId;
    }
    public enum WindowCompositionAttribute { AccentPolicy = 19 }
    [StructLayout(LayoutKind.Sequential)]
    public struct WindowCompositionAttributeData {
        public WindowCompositionAttribute Attribute; public IntPtr Data; public int SizeOfData;
    }

    // gradientColor: ABGR — A=opacity (0..255), B,G,R
    public static void SetAcrylic(IntPtr hwnd, bool on, byte opacity, byte r, byte g, byte b) {
        try {
            // Win11 mica/acrylic backdrop
            int backdrop = on ? DWMSBT_TRANSIENTWINDOW : DWMSBT_NONE;
            DwmSetWindowAttribute(hwnd, DWMWA_SYSTEMBACKDROP_TYPE, ref backdrop, 4);
            int corner = on ? DWMWCP_ROUND : DWMWCP_DEFAULT;
            DwmSetWindowAttribute(hwnd, DWMWA_WINDOW_CORNER_PREFERENCE, ref corner, 4);
        } catch { }
        try {
            var accent = new AccentPolicy {
                State = on ? AccentState.AcrylicBlurBehind : AccentState.Disabled,
                Flags = 2,   // draw left/top/right/bottom borders
                GradientColor = ((uint)opacity << 24) | ((uint)b << 16) | ((uint)g << 8) | r
            };
            int size = Marshal.SizeOf(accent);
            IntPtr ptr = Marshal.AllocHGlobal(size);
            try {
                Marshal.StructureToPtr(accent, ptr, false);
                var data = new WindowCompositionAttributeData {
                    Attribute = WindowCompositionAttribute.AccentPolicy, Data = ptr, SizeOfData = size
                };
                SetWindowCompositionAttribute(hwnd, ref data);
            } finally { Marshal.FreeHGlobal(ptr); }
        } catch { }
    }

    public static void ExtendFrame(IntPtr hwnd, bool full) {
        try {
            var m = full ? new Margins { L = -1, R = -1, T = -1, B = -1 } : new Margins();
            DwmExtendFrameIntoClientArea(hwnd, ref m);
        } catch { }
    }
}
