using System;
using System.IO;
using System.Text;
using System.Threading;

// Лёгкий журнал: пока выключен, вызовы почти бесплатны (одна проверка флага).
static class Log {
    public static volatile bool On;
    public static int Level = 1;                   // 0 = основное, 1 = отладка, 2 = подробно
    public static bool Dbg => On && Level >= 1;
    public static bool Vrb => On && Level >= 2;

    const int Cap = 3000;
    static readonly string[] buf = new string[Cap];
    static int head, count; static long ver;
    static readonly object Lk = new();
    static StreamWriter fw; static long fwSize; static bool fileOn;

    public static string Dir => Path.Combine(Settings.Dir_, "logs");
    public static long Version => Interlocked.Read(ref ver);

    public static void E(string m) => Add('E', m);
    public static void W(string m) => Add('W', m);
    public static void I(string m) => Add('I', m);
    public static void D(string m) { if (Level >= 1) Add('D', m); }
    public static void V(string m) { if (Level >= 2) Add('V', m); }

    static void Add(char lv, string m) {
        if (!On) return;
        string line = DateTime.Now.ToString("HH:mm:ss.fff") + " [" + lv + "] " + m;
        lock (Lk) {
            buf[head] = line; head = (head + 1) % Cap; if (count < Cap) count++;
            Interlocked.Increment(ref ver);
            if (fw != null) {
                try { fw.WriteLine(line); fwSize += line.Length + 2; if (fwSize > 2_000_000) { CloseFile(); OpenFile(true); } } catch { }
            }
        }
    }

    public static string[] Last(int n) {
        lock (Lk) {
            n = Math.Min(n, count); var r = new string[n]; int s = (head - n + Cap) % Cap;
            for (int i = 0; i < n; i++) r[i] = buf[(s + i) % Cap];
            return r;
        }
    }

    public static void Clear() { lock (Lk) { Array.Clear(buf); head = 0; count = 0; Interlocked.Increment(ref ver); } }

    public static void Configure(bool on, bool toFile, int level) {
        Level = level; fileOn = toFile;
        lock (Lk) {
            if (!on || !toFile) CloseFile();
            On = on;
            if (on && toFile && fw == null) OpenFile(false);
        }
        if (on) I("log on (level " + level + (toFile ? ", file" : "") + ")");
    }

    static void OpenFile(bool roll) {
        try {
            Directory.CreateDirectory(Dir);
            string p = Path.Combine(Dir, "zxc-" + DateTime.Now.ToString("yyyyMMdd") + (roll ? "-" + DateTime.Now.ToString("HHmmss") : "") + ".log");
            fw = new StreamWriter(new FileStream(p, FileMode.Append, FileAccess.Write, FileShare.Read), Encoding.UTF8);
            fwSize = new FileInfo(p).Length;
        } catch { fw = null; }
    }

    static void CloseFile() { try { fw?.Flush(); fw?.Dispose(); } catch { } fw = null; }

    public static void Flush() { if (fw == null) return; lock (Lk) { try { fw?.Flush(); } catch { } } }
    public static void Shutdown() { lock (Lk) CloseFile(); }
}
