using System;

static class CursorFenceTests
{
    sealed class Desktop : ICursorDesktop
    {
        public int MonitorCount { get; set; } = 2;
        public CursorRect DesktopBounds => new(-1600, -200, 1920, 1080);
        public CursorRect Clip;
        public CursorMonitor Target = new((IntPtr)17, new(-1600, -200, 0, 700), "DISPLAY2");
        public bool AllowSet = true;
        public Desktop() { Clip = DesktopBounds; }
        public bool TryGetClip(out CursorRect bounds) { bounds = Clip; return true; }
        public bool TryGetMonitorAtCursor(out CursorMonitor monitor) { monitor = Target; return true; }
        public bool TryGetMonitor(IntPtr handle, out CursorMonitor monitor) { monitor = Target; return Target.Handle == handle; }
        public bool SetClip(CursorRect? bounds) { if (!AllowSet) return false; Clip = bounds ?? DesktopBounds; return true; }
    }

    public static void Run(Action<bool, string> check)
    {
        var desktop = new Desktop { MonitorCount = 1 };
        var fence = new CursorFence(desktop);
        check(fence.Lock() == CursorLockResult.OneDisplay && desktop.Clip == desktop.DesktopBounds, "cursor lock requires a second display");
        desktop.MonitorCount = 2;
        check(fence.Lock() == CursorLockResult.Locked && desktop.Clip == desktop.Target.Bounds, "cursor lock uses monitor coordinates including negative offsets");
        desktop.AllowSet = false;
        check(!fence.Release() && fence.Monitor.HasValue, "failed cursor release preserves ownership for retry");
        desktop.AllowSet = true;
        check(fence.Release() && !fence.Monitor.HasValue && desktop.Clip == desktop.DesktopBounds, "cursor release restores roaming");
        fence.Lock();
        var other = new CursorRect(10, 20, 800, 900);
        desktop.Clip = other;
        fence.Check();
        check(!fence.Monitor.HasValue && desktop.Clip == other && fence.Lock() == CursorLockResult.AlreadyClipped,
            "cursor lock leaves an external confinement untouched");
        desktop.Clip = desktop.DesktopBounds;
        fence.Lock();
        desktop.MonitorCount = 1;
        fence.Check();
        check(!fence.Monitor.HasValue && desktop.Clip == desktop.DesktopBounds, "disconnect releases cursor confinement");
    }
}
