using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

class MonitoringPreferences
{
    public bool Enabled = true;
    public MonitorGroups Groups = MonitorGroups.Cpu | MonitorGroups.Ram | MonitorGroups.Disk | MonitorGroups.Network | MonitorGroups.Process;
    public string DiskId = "", InterfaceId = "";
}

class NetworkOverlayPreferences
{
    public bool CursorStatus = true;
    public bool Engine = true, Ping, Charts = true, Rates = true, Counters = true, Process;
    public bool Topmost = true, Locked, ClickThrough;
    public bool WasOpen, Controls = true, Activity, Dns;
    public MonitorGroups Graphs;
    public double RttWindow = 60, LossWindow = 60;
    public System.Collections.Generic.Dictionary<MonitorGroups, double> GraphWindows = new();
    public string Target = "gateway";
    public string Style = "Network Studio";
    public double Scale = 1, Opacity = .94, Width = 420, Height = 300;
    public bool AutoDim;
    public double AutoDimSeconds = 3, AutoDimPercent = 40;
    public double IdleSeconds => double.IsFinite(AutoDimSeconds) ? Math.Clamp(AutoDimSeconds, 1, 60) : 3;
    public double IdlePercent => double.IsFinite(AutoDimPercent) ? Math.Clamp(AutoDimPercent, 10, 100) : 40;
    public double? Left, Top;
}

static class StudioBounds
{
    [StructLayout(LayoutKind.Sequential)]
    struct PixelRect { public int Left, Top, Right, Bottom; }
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr handle, out PixelRect rect);
    [DllImport("user32.dll")] static extern IntPtr MonitorFromRect(ref PixelRect rect, uint flags);

    public static Rect Restore(double left, double top, double width, double height, double minWidth, double minHeight, Rect area)
    {
        double w = Math.Clamp(double.IsFinite(width) ? width : minWidth, Math.Min(minWidth, area.Width), area.Width);
        double h = Math.Clamp(double.IsFinite(height) ? height : minHeight, Math.Min(minHeight, area.Height), area.Height);
        double x = double.IsFinite(left) ? left : area.Right - w - 20;
        double y = double.IsFinite(top) ? top : area.Bottom - h - 20;
        if (x + w < area.Left + 60 || x > area.Right - 60 || y < area.Top - 8 || y > area.Bottom - 45)
        {
            x = area.Left + (area.Width - w) / 2;
            y = area.Top + (area.Height - h) / 2;
        }
        return new Rect(Math.Clamp(x, area.Left, area.Right - w), Math.Clamp(y, area.Top, area.Bottom - h), w, h);
    }

    public static void KeepCaptionVisible(Window window)
    {
        if (window.WindowState != WindowState.Normal) return;
        var handle = new WindowInteropHelper(window).Handle;
        if (handle == IntPtr.Zero || !GetWindowRect(handle, out var rect)) return;
        rect.Bottom = Math.Min(rect.Bottom, rect.Top + 44);
        if (MonitorFromRect(ref rect, 0) != IntPtr.Zero) return;
        var restored = Restore(window.Left, window.Top, window.Width, window.Height, window.MinWidth, window.MinHeight, SystemParameters.WorkArea);
        window.Width = restored.Width;
        window.Height = restored.Height;
        window.Left = restored.Left;
        window.Top = restored.Top;
    }
}
