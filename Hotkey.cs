using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

// Бинды.
// Обычный режим: стандартные горячие клавиши Windows (RegisterHotKey), системный хук не ставится.
// Режим хука включается сам, когда он нужен (кнопки мыши, CapsLock/NumLock/ScrollLock, «пока держишь»),
// либо вручную в настройках. В «лёгкой» сборке (LIGHT) хука в программе нет вообще.
static class Hotkey {
    public class Entry { public int Tag, Kind, Id; public uint Vk, Mods; public bool Held; }

    public static event Action<int, bool> Fired;       // (метка, true = нажали, false = отпустили)

    public static bool HookAvailable {
        get {
#if LIGHT
            return false;
#else
            return true;
#endif
        }
    }

    public static bool HookMode => useHook;
    public static bool IsRegistered(int tag)
    {
        if (paused || hwnd == IntPtr.Zero) return false;
        var entry = Array.Find(list, item => item.Tag == tag);
        if (entry == null) return false;
#if !LIGHT
        if (useHook) return entry.Kind == 0 ? hk != IntPtr.Zero : hm != IntPtr.Zero;
#endif
        return reg.Contains(entry.Id);
    }

    static Entry[] list = Array.Empty<Entry>();
    static bool paused, useHook;
    static IntPtr hwnd;
    static readonly List<int> reg = new();

    // Пока записываем новый бинд, старые не должны срабатывать.
    public static bool Paused { get => paused; set { paused = value; Apply(); } }
    public static void Attach(IntPtr h) { hwnd = h; Apply(); }

    // Возвращает метки биндов, которые не удалось занять.
    public static int[] SetAll(Entry[] e) { list = e ?? Array.Empty<Entry>(); return Apply(); }

    public static void SetMode(bool hook) {
        if (!HookAvailable) hook = false;
        if (hook == useHook) return;
        useHook = hook;
#if !LIGHT
        if (hook) Install(); else Uninstall();
#endif
        Apply();
        if (Log.On) Log.I("input mode: " + (useHook ? "system hook" : "plain hotkeys"));
    }

    static int[] Apply() {
        if (hwnd != IntPtr.Zero) { foreach (int id in reg) N.UnregisterHotKey(hwnd, id); reg.Clear(); }
        var failed = new List<int>();
        if (hwnd == IntPtr.Zero || paused || useHook) return failed.ToArray();
        int next = 1;
        foreach (var e in list) {
            bool lockKey = e.Vk == 0x14 || e.Vk == 0x90 || e.Vk == 0x91;
            if (e.Kind != 0 || e.Vk == 0 || lockKey) { failed.Add(e.Tag); continue; }
            e.Id = next++;
            // MOD_NOREPEAT = 0x4000; наши биты модификаторов (1 Alt, 2 Ctrl, 4 Shift) совпадают с MOD_ALT/MOD_CONTROL/MOD_SHIFT
            if (N.RegisterHotKey(hwnd, e.Id, 0x4000 | e.Mods, e.Vk)) reg.Add(e.Id); else failed.Add(e.Tag);
        }
        return failed.ToArray();
    }

    public static bool OnMessage(int msg, IntPtr w) {
        if (msg != 0x312) return false;                     // WM_HOTKEY
        int id = (int)w;
        foreach (var e in list) if (e.Id == id) { Fired?.Invoke(e.Tag, true); return true; }
        return false;
    }

#if !LIGHT
    static IntPtr hk, hm; static N.HookProc kp, mp;

    static void Install() {
        if (hk != IntPtr.Zero) return;
        kp = Kb; mp = Ms;
        var mod = N.GetModuleHandle(null);
        hk = N.SetWindowsHookEx(13, kp, mod, 0);
        hm = N.SetWindowsHookEx(14, mp, mod, 0);
        if (hk == IntPtr.Zero || hm == IntPtr.Zero) Log.E("hotkey hook failed, error " + Marshal.GetLastWin32Error());
    }

    static void Uninstall() {
        if (hk != IntPtr.Zero) N.UnhookWindowsHookEx(hk);
        if (hm != IntPtr.Zero) N.UnhookWindowsHookEx(hm);
        hk = hm = IntPtr.Zero;
    }

    static int Bits(uint m) => ((m & 1) != 0 ? 1 : 0) + ((m & 2) != 0 ? 1 : 0) + ((m & 4) != 0 ? 1 : 0);

    // Нужные модификаторы должны быть зажаты; лишние (Shift/Ctrl в игре) бинду не мешают.
    static bool ModsOk(uint mods) {
        bool c = (N.GetAsyncKeyState(0x11) & 0x8000) != 0, a = (N.GetAsyncKeyState(0x12) & 0x8000) != 0, s = (N.GetAsyncKeyState(0x10) & 0x8000) != 0;
        return ((mods & 2) == 0 || c) && ((mods & 1) == 0 || a) && ((mods & 4) == 0 || s);
    }

    // true = событие проглочено (система его не увидит)
    static bool Handle(int kind, uint code, bool down, bool up) {
        var l = list;
        for (int i = 0; i < l.Length; i++) {
            var e = l[i];
            if (e.Held && e.Kind == kind && e.Vk == code) {
                if (up) { e.Held = false; Fired?.Invoke(e.Tag, false); }
                return true;                                // глотаем и отпускание, и автоповтор
            }
        }
        if (!down) return false;
        Entry best = null; int bn = -1;
        for (int i = 0; i < l.Length; i++) {
            var e = l[i];
            if (e.Kind == kind && e.Vk == code && ModsOk(e.Mods)) { int n = Bits(e.Mods); if (n > bn) { best = e; bn = n; } }
        }
        if (best == null) return false;
        best.Held = true; Fired?.Invoke(best.Tag, true);
        return true;
    }

    static IntPtr Kb(int code, IntPtr w, IntPtr l) {
        try {
            if (code >= 0 && list.Length > 0 && !paused) {
                int vk = Marshal.ReadInt32(l), fl = Marshal.ReadInt32(l, 8), m = (int)w;
                if ((fl & 0x10) == 0 && Handle(0, (uint)vk, m == 0x100 || m == 0x104, m == 0x101 || m == 0x105)) return (IntPtr)1;
            }
        } catch { }
        return N.CallNextHookEx(hk, code, w, l);
    }

    static IntPtr Ms(int code, IntPtr w, IntPtr l) {
        try {
            if (code >= 0 && list.Length > 0 && !paused) {
                int m = (int)w, btn = 0; bool down = false, up = false;
                if (m == 0x207) { btn = 4; down = true; }
                else if (m == 0x208) { btn = 4; up = true; }
                else if (m == 0x20B || m == 0x20C) {
                    int hi = (Marshal.ReadInt32(l, 8) >> 16) & 0xFFFF;
                    btn = hi == 1 ? 5 : hi == 2 ? 6 : 0; down = m == 0x20B; up = !down;
                }
                int fl = Marshal.ReadInt32(l, 12);
                if (btn != 0 && (fl & 1) == 0 && Handle(1, (uint)btn, down, up)) return (IntPtr)1;
            }
        } catch { }
        return N.CallNextHookEx(hm, code, w, l);
    }
#endif
}
