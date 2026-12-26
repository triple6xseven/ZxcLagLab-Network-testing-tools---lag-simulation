using System;
using System.Runtime.InteropServices;

[StructLayout(LayoutKind.Sequential)]
readonly record struct CursorRect(int Left, int Top, int Right, int Bottom)
{
    public bool Contains(CursorRect other) => other.Left >= Left && other.Top >= Top && other.Right <= Right && other.Bottom <= Bottom
        && other.Right > other.Left && other.Bottom > other.Top;
}

readonly record struct CursorMonitor(IntPtr Handle, CursorRect Bounds, string Name);
enum CursorLockResult { Locked, OneDisplay, AlreadyClipped, Failed }

interface ICursorDesktop
{
    int MonitorCount { get; }
    CursorRect DesktopBounds { get; }
    bool TryGetClip(out CursorRect bounds);
    bool TryGetMonitorAtCursor(out CursorMonitor monitor);
    bool TryGetMonitor(IntPtr handle, out CursorMonitor monitor);
    bool SetClip(CursorRect? bounds);
}

sealed class CursorFence(ICursorDesktop desktop)
{
    public CursorMonitor? Monitor { get; private set; }
    public bool MultipleDisplays => desktop.MonitorCount >= 2;
    public bool RestrictedElsewhere => !Monitor.HasValue && desktop.TryGetClip(out var clip) && clip != desktop.DesktopBounds;

    public CursorLockResult Lock()
    {
        if (Monitor.HasValue) return CursorLockResult.Locked;
        if (!MultipleDisplays) return CursorLockResult.OneDisplay;
        var bounds = desktop.DesktopBounds;
        if (!desktop.TryGetClip(out var clip)) return CursorLockResult.Failed;
        if (clip != bounds) return CursorLockResult.AlreadyClipped;
        if (!desktop.TryGetMonitorAtCursor(out var target) || !bounds.Contains(target.Bounds)) return CursorLockResult.Failed;
        if (target.Bounds == bounds) return CursorLockResult.OneDisplay;
        if (!desktop.SetClip(target.Bounds)) return CursorLockResult.Failed;
        Monitor = target;
        return CursorLockResult.Locked;
    }

    public bool Release()
    {
        if (Monitor is not { } locked) return true;
        if (!desktop.TryGetClip(out var active)) return false;
        if (active == locked.Bounds && !desktop.SetClip(null)) return false;
        Monitor = null;
        return true;
    }

    public void Check()
    {
        if (Monitor is not { } locked) return;
        if (desktop.TryGetClip(out var clip) && clip != locked.Bounds) Monitor = null;
        else if (desktop.MonitorCount < 2 || !desktop.TryGetMonitor(locked.Handle, out var current) || locked.Bounds != current.Bounds)
            Release();
    }
}

sealed class WindowsCursorDesktop : ICursorDesktop
{
    [StructLayout(LayoutKind.Sequential)]
    struct Position { public int X, Y; }
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct MonitorInfo
    {
        public uint Size;
        public CursorRect Monitor, Work;
        public uint Flags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Name;
    }

    [DllImport("user32.dll")] static extern bool GetCursorPos(out Position position);
    [DllImport("user32.dll")] static extern IntPtr MonitorFromPoint(Position position, uint flags);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool GetMonitorInfo(IntPtr monitor, ref MonitorInfo info);
    [DllImport("user32.dll")] static extern bool GetClipCursor(out CursorRect rect);
    [DllImport("user32.dll")] static extern bool ClipCursor(in CursorRect rect);
    [DllImport("user32.dll", EntryPoint = "ClipCursor")] static extern bool ClearClip(IntPtr rect);
    [DllImport("user32.dll")] static extern int GetSystemMetrics(int index);

    public int MonitorCount => GetSystemMetrics(80);
    public CursorRect DesktopBounds
    {
        get
        {
            int x = GetSystemMetrics(76), y = GetSystemMetrics(77);
            return new(x, y, x + GetSystemMetrics(78), y + GetSystemMetrics(79));
        }
    }

    public bool TryGetClip(out CursorRect bounds) => GetClipCursor(out bounds);

    public bool TryGetMonitorAtCursor(out CursorMonitor monitor)
    {
        monitor = default;
        return GetCursorPos(out var position) && TryGetMonitor(MonitorFromPoint(position, 2), out monitor);
    }

    public bool TryGetMonitor(IntPtr handle, out CursorMonitor monitor)
    {
        var info = new MonitorInfo { Size = (uint)Marshal.SizeOf<MonitorInfo>() };
        bool found = handle != IntPtr.Zero && GetMonitorInfo(handle, ref info);
        monitor = found ? new(handle, info.Monitor, info.Name) : default;
        return found;
    }

    public bool SetClip(CursorRect? bounds) => bounds is { } rect ? ClipCursor(in rect) : ClearClip(IntPtr.Zero);
}
