using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32.SafeHandles;

sealed class ProcessIconCache
{
    readonly record struct Key(int Pid, string Name);
    sealed class Entry { public ImageSource Icon; public DateTime Time; public bool Pending; }
    readonly object sync = new();
    readonly Dictionary<Key, Entry> entries = new();
    int pending;
    static readonly ImageSource fallback = CreateFallback();

    public ImageSource Resolve(int pid, string processName)
    {
        if (pid <= 0 || string.IsNullOrWhiteSpace(processName) || processName == "Unavailable") return fallback;
        var key = new Key(pid, processName);
        lock (sync) {
            if (entries.TryGetValue(key, out var entry)) {
                if (entry.Pending || DateTime.UtcNow - entry.Time < TimeSpan.FromMinutes(5)) return entry.Icon ?? fallback;
                entries.Remove(key);
            }
            if (pending >= 3) return fallback;
            if (entries.Count >= 384) entries.Remove(entries.Where(x => !x.Value.Pending).MinBy(x => x.Value.Time).Key);
            entries[key] = entry = new() { Pending = true, Time = DateTime.UtcNow };
            pending++;
            _ = Task.Run(() => {
                ImageSource icon = null;
                try { icon = ReadIcon(pid); }
                catch (Exception) { }
                finally {
                    lock (sync) {
                        entry.Icon = icon;
                        entry.Pending = false;
                        entry.Time = DateTime.UtcNow;
                        pending--;
                    }
                }
            });
            return fallback;
        }
    }

    static ImageSource ReadIcon(int pid)
    {
        using var process = OpenProcess(0x1000, false, pid);
        if (process.IsInvalid) return null;
        var path = new StringBuilder(32768);
        int size = path.Capacity;
        if (!QueryFullProcessImageName(process, 0, path, ref size)) return null;
        string file = path.ToString();
        if (!Path.IsPathFullyQualified(file) || file.StartsWith(@"\\", StringComparison.Ordinal)) return null;
        if (GetDriveType(Path.GetPathRoot(file)) != 3) return null;

        var icons = new IntPtr[1];
        ExtractIconEx(file, 0, null, icons, 1);
        if (icons[0] == IntPtr.Zero) return null;
        try {
            var icon = Imaging.CreateBitmapSourceFromHIcon(icons[0], Int32Rect.Empty, BitmapSizeOptions.FromWidthAndHeight(16, 16));
            icon.Freeze();
            return icon;
        } finally { DestroyIcon(icons[0]); }
    }

    static ImageSource CreateFallback()
    {
        var drawing = new GeometryDrawing(Brushes.SlateGray, null, Geometry.Parse("M1,2 H15 V13 H1 Z M3,5 V11 H13 V5 Z"));
        var image = new DrawingImage(drawing);
        image.Freeze();
        return image;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    static extern SafeProcessHandle OpenProcess(uint access, [MarshalAs(UnmanagedType.Bool)] bool inherit, int pid);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern bool QueryFullProcessImageName(SafeProcessHandle process, uint flags, StringBuilder fileName, ref int size);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    static extern uint GetDriveType(string rootPath);
    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    static extern uint ExtractIconEx(string file, int index, [Out] IntPtr[] largeIcons, [Out] IntPtr[] smallIcons, uint count);
    [DllImport("user32.dll")]
    static extern bool DestroyIcon(IntPtr icon);
}

sealed class ConnectionDisplay(FlowView flow, bool english, ProcessIconCache icons) : INotifyPropertyChanged
{
    public FlowView Flow { get; private set; } = flow;
    public event PropertyChangedEventHandler PropertyChanged;

    public bool SameEndpoint(ConnectionDisplay other) => Flow.Key == other.Flow.Key && Flow.Pid == other.Flow.Pid &&
        Flow.Process == other.Flow.Process && Flow.State == other.Flow.State;

    public bool UpdateCounters(FlowView sample)
    {
        var previous = Flow;
        Flow = sample;
        bool upload = previous.RatesAvailable != sample.RatesAvailable || previous.UploadBps != sample.UploadBps;
        bool download = previous.RatesAvailable != sample.RatesAvailable || previous.DownloadBps != sample.DownloadBps;
        bool bytes = previous.Measured != sample.Measured || previous.UploadBytes + previous.DownloadBytes != ByteCount;
        bool packets = previous.Measured != sample.Measured || previous.Packets != sample.Packets;
        if (upload) { Notify(nameof(Upload)); Notify(nameof(UploadRate)); }
        if (download) { Notify(nameof(Download)); Notify(nameof(DownloadRate)); }
        if (bytes) { Notify(nameof(Bytes)); Notify(nameof(ByteCount)); }
        if (packets) { Notify(nameof(Packets)); Notify(nameof(PacketCount)); }
        return upload || download || bytes || packets;
    }

    void Notify(string property) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(property));
    public ImageSource Icon => icons.Resolve(Flow.Pid, Flow.Process);
    public string Process => Flow.Pid <= 0 ? (english ? "Unassigned" : "Не определён")
        : Flow.Process is "" or "Unavailable" ? (english ? "Name unavailable" : "Имя недоступно") : Flow.Process;
    public string Pid => Flow.Pid > 0 ? Flow.Pid.ToString(CultureInfo.CurrentCulture) : "—";
    public int PidNumber => Flow.Pid;
    public string Protocol => Flow.Protocol;
    public string Local => Flow.Local;
    public string Remote => Flow.Remote;
    public string State => Flow.State switch {
        "Listen" => english ? "Listening" : "Прослушивание",
        "Bound endpoint" => english ? "UDP endpoint" : "UDP-сокет",
        "Observed" => english ? "Observed" : "Наблюдалось",
        "Established" => english ? "Established" : "Установлено",
        "TimeWait" => "TIME_WAIT",
        "CloseWait" => "CLOSE_WAIT",
        "FinWait1" => "FIN_WAIT_1",
        "FinWait2" => "FIN_WAIT_2",
        "SynSent" => "SYN_SENT",
        "SynReceived" => "SYN_RECEIVED",
        "LastAck" => "LAST_ACK",
        "DeleteTcb" => "DELETE_TCB",
        "Closed" => english ? "Closed" : "Закрыто",
        "Closing" => english ? "Closing" : "Закрывается",
        _ => english ? "Unknown state" : "Неизвестно",
    };
    public string Upload => Flow.Upload;
    public string Download => Flow.Download;
    public double UploadRate => Flow.RatesAvailable ? Flow.UploadBps : -1;
    public double DownloadRate => Flow.RatesAvailable ? Flow.DownloadBps : -1;
    public long ByteCount => Flow.UploadBytes + Flow.DownloadBytes;
    public string Bytes => Flow.Measured ? ByteCount.ToString("N0", CultureInfo.CurrentCulture) : "—";
    public long PacketCount => Flow.Measured ? Flow.Packets : -1;
    public string Packets => Flow.Measured ? Flow.Packets.ToString("N0", CultureInfo.CurrentCulture) : "—";
    public bool Matches(string query) => query.Length == 0 ||
        $"{Process} {Pid} {Protocol} {Local} {Remote} {State} {Flow.State}".Contains(query, StringComparison.OrdinalIgnoreCase);
}

sealed class TrafficLayoutPreferences
{
    public double ConnectionDetailsRatio = .35;
    public double PacketDetailsRatio = .38;
    public Dictionary<string, double> ColumnWidths = new();
    public Dictionary<string, TrafficSort[]> Sorting = new();
    public string ConnectionSearch = "";
    public int ConnectionProtocol, ConnectionKind;
}

sealed record TrafficSort(string Column, bool Descending);
