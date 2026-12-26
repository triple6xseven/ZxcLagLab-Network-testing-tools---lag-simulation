using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;

// Бинд: клавиша или кнопка мыши. Vk = 0 — пусто.
class Bind {
    public int Kind; public uint Vk, Mods;
    [JsonIgnore] public bool Empty => Vk == 0;
    public bool Same(Bind o) => o != null && !Empty && Kind == o.Kind && Vk == o.Vk && Mods == o.Mods;
}

// Пресет: набор значений эффектов + название, описание и до двух биндов.
class Preset {
    public string Id = "", Name = "", Desc = "";
    public bool Builtin;
    public Dictionary<string, double> V = new();
    public NetworkConfig Snapshot;
    public Bind B1 = new(), B2 = new();
}

class PingServer
{
    public string Name = "", Host = "";
    public bool On, Custom;
    public override string ToString() => string.IsNullOrWhiteSpace(Name) ? Host : Name;
}

// Встроенные пресеты. Названия и описания лежат в Lang.cs (ключи p.<id> и pd.<id>).
static class Builtin {
    public static readonly string[] OnF = { "DelayOn", "LossOn", "BwOn", "FreezeOn", "SpikeOn", "DupOn", "ReOn" };
    public static readonly string[] NumF = { "Delay", "Jitter", "Loss", "Burst", "Kbps", "FreezeMs", "SpikeEvery", "SpikeMs", "Dup", "Re", "ReMs" };

    public static readonly Dictionary<string, (double min, double max)> Rng = new() {
        ["Delay"] = (0, 2000), ["Jitter"] = (0, 500), ["Loss"] = (0, 100), ["Burst"] = (0, 100), ["Kbps"] = (8, 4096), ["FreezeMs"] = (0, 10000),
        ["SpikeEvery"] = (1, 30), ["SpikeMs"] = (50, 3000), ["Dup"] = (0, 50), ["Re"] = (0, 100), ["ReMs"] = (0, 1000),
    };

    public static readonly (string id, string mask, double[] n)[] All = {
        ("spike",  "1000000", new[] { 300.0, 0, 0, 0, 256, 0, 4, 400, 5, 10, 80 }),
        ("wifi",   "1100001", new[] { 60.0, 80, 3, 40, 256, 0, 4, 400, 5, 5, 120 }),
        ("freeze", "0001000", new[] { 0.0, 0, 0, 0, 256, 2000, 4, 400, 5, 10, 80 }),
        ("loss",   "0100000", new[] { 0.0, 0, 10, 30, 256, 0, 4, 400, 5, 10, 80 }),
        ("chaos",  "1100111", new[] { 150.0, 100, 8, 50, 256, 0, 4, 300, 5, 10, 200 }),
        ("zxc",    "1001000", new[] { 60.0, 20, 5, 30, 256, 200, 4, 400, 5, 10, 80 }),
        ("off",    "0000000", new[] { 150.0, 30, 5, 30, 256, 0, 4, 400, 5, 10, 80 }),
    };

    public static Preset Make(string id, string mask, double[] n) {
        var p = new Preset { Id = id, Builtin = true };
        for (int i = 0; i < OnF.Length; i++) p.V[OnF[i]] = mask[i] == '1' ? 1 : 0;
        for (int i = 0; i < NumF.Length; i++) p.V[NumF[i]] = n[i];
        return p;
    }
}

class Settings {
    public MonitoringPreferences Monitoring = new();
    public NetworkOverlayPreferences NetworkOverlay = new();
    public string WallpaperPath = "";
    public WallpaperMode WallpaperPlacement;
    public double WallpaperX, WallpaperY;
    public double WallpaperZoom = 1;
    public Dictionary<string, WallpaperAdjustment> ThemeWallpaperAdjustments = new();
    public string TextFont = "Cascadia Code";
    public double TextScale = 1;
    public Bind CursorLockBind = new() { Vk = 0x4D, Mods = 3 };
    public Bind OverlayBind = new() { Vk = 0x76 };
    public bool AllowWinDivertLoad;
    public bool CursorLockSound = true;
    public TrafficLayoutPreferences TrafficLayout = new();
    public double ScenarioLibraryWidth = 180, ScenarioInspectorWidth = 320, ScenarioTimelineShare = .55;
    public double PresetLibraryWidth = 190;
    public List<TrafficRule> TrafficRules = new();
    public bool UseLocalTestScope;
    public Dictionary<long, ComparisonRecovery> ComparisonRecoveryMarks = new();
    public List<ScenarioHistoryEntry> RunHistory = new();
    // оформление и поведение окна
    public string Lang = "ru", Theme = "Network Studio";
    public bool Fun, Tips = true, Bg, ResizeAnim = true, Remember = true, OnTop, Overlay, Beep = true;
    public int Layout, Tab, Wheel, OverlayPos = 1;                 // Layout: 0 авто, 1 портрет, 2 альбом; Wheel: 0 выкл, 1 вкл, 2 Ctrl+колесо
    public bool ForceHook, PingSmooth = true;                          // системный хук для всех биндов
    public bool SmoothCharts = true;                                   // плавные графики везде (пинги + live latency)
    public bool SmoothScroll = true;                                   // плавная прокрутка
    public bool CustomCaption = true; public bool LangPicked;                                            // false = первый запуск, показать выбор языка
    public bool LiveGraph = true;                                      // график latency на вкладке эффектов
    public bool Frames = true;                                         // обводка карточек (бывший «неон»)
    public bool KillFeed = true;                                       // kill feed в углу
    public double FeedSeconds = 5;
    public int FeedLines = 6;
    public bool FeedPackets = true, FeedSteps = true, GlassEnabled;
    public double GlassOpacity=55,ScrollDurationMs=340;
    public bool SplitDirections, FixedSeed, ProbeFeedback;
    public int RandomSeed = 12345, QueuePackets = 8192, QueueMegabytes = 32;
    public double QueueAgeSeconds = 30;
    public QueuePolicy QueuePolicy;
    public JitterDistribution Distribution;
    public double JitterCorrelation, OutageEvery, OutageDuration;
    public EffectProfile Outbound = new();
    public ScenarioLibrary Scenarios = new();
    public bool EqBars = false;                                         // эквалайзер пакетов в шапке
    // Главная страница: какие карточки и в каком порядке (id через запятую)
    public string HomeLayout = "target,monitor,fx,script,bind,quick";
    // режим анимаций: что именно включено
    public bool FunAll; // мастер: все fun-эффекты вкл/выкл
    public bool FunClick = true, FunHover = true, FunSlider = true, FunTabs = true, FunShake, FunConfetti, FunTrail, FunWobble, FunGlow, Absurd;
    // положение и размер окна
    public bool HasWin, WinMax; public double WinX, WinY, WinW, WinH;
    // звук
    public int SndDev = -1; public double SndVol = 60;     // -1 = устройство по умолчанию
    // логи
    public bool LogOn, LogFile; public int LogLevel = 1;
    // глобальный бинд (по умолчанию F8)
    public uint BindVk = 0x77, BindMods; public int BindKind;
    public bool Hold, Auto; public double AutoMs = 1000;
    // цель
    public bool All, Tcp, Udp, Icmp, Loop, Tree; public int Dir;
    public string Proc = "", Ip = "", Port = "";
    // эффекты
    public bool DelayOn, LossOn, BwOn, FreezeOn, SpikeOn, DupOn, ReOn;
    public double Delay = 150, Jitter = 30, Loss = 5, Burst = 30, Kbps = 256, FreezeMs, SpikeEvery = 4, SpikeMs = 400, Dup = 5, Re = 10, ReMs = 80;
    // пресеты
    public string ActivePreset = "";
    public List<Preset> Presets = new();
    public List<string> Removed = new();           // удалённые встроенные пресеты
    // пинг-тест
    public List<PingServer> Pings = new();
    public int PingEvery = 1000, PingWin = 60;     // интервал (мс) и окно графика (с)

    public static string DirectoryOverride;
    public static string Dir_ => DirectoryOverride??Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "zxcLagLab");
    static string File_ => Path.Combine(Dir_, "settings.json");
    static readonly JsonSerializerOptions Jo = new() { IncludeFields = true, WriteIndented = true };

    public void Seed() {
        TextScale = double.IsFinite(TextScale) ? Math.Clamp(TextScale, .8, 1.5) : 1;
        WallpaperX = double.IsFinite(WallpaperX) ? Math.Clamp(WallpaperX, -8192, 8192) : 0;
        WallpaperY = double.IsFinite(WallpaperY) ? Math.Clamp(WallpaperY, -8192, 8192) : 0;
        WallpaperZoom = WallpaperAdjustment.LimitZoom(WallpaperZoom);
        ThemeWallpaperAdjustments ??= new();
        if (Theme == "zxc OVERDRIVE") Theme = "zxc";
        if (ThemeWallpaperAdjustments.Remove("zxc OVERDRIVE", out var oldWallpaper))
            ThemeWallpaperAdjustments.TryAdd("zxc", oldWallpaper);
        if (!Enum.IsDefined(WallpaperPlacement)) WallpaperPlacement = WallpaperMode.Stretch;
        GlassOpacity=double.IsFinite(GlassOpacity)?Math.Clamp(GlassOpacity,0,100):55;
        ScrollDurationMs=double.IsFinite(ScrollDurationMs)?Math.Clamp(ScrollDurationMs,120,700):340;
        Removed??=new();Presets??=new();Pings??=new();Outbound??=new();
        if(!double.IsFinite(QueueAgeSeconds))QueueAgeSeconds=30;
        QueuePackets=Math.Clamp(QueuePackets,16,1000000);QueueMegabytes=Math.Clamp(QueueMegabytes,1,1024);QueueAgeSeconds=Math.Clamp(QueueAgeSeconds,0.1,3600);
        if(!double.IsFinite(FeedSeconds))FeedSeconds=5;
        FeedSeconds=Math.Clamp(FeedSeconds,1,30);FeedLines=Math.Clamp(FeedLines,1,20);
        foreach (var b in Builtin.All)
            if (!Removed.Contains(b.id) && !Presets.Any(p => p.Id == b.id)) Presets.Add(Builtin.Make(b.id, b.mask, b.n));
        if (Pings.Count == 0) {
            void P(string n, string h) => Pings.Add(new PingServer { Name = n, Host = h });
            P("Cloudflare", "1.1.1.1"); P("Google", "8.8.8.8"); P("Quad9", "9.9.9.9");
            P("OpenDNS", "208.67.222.222"); P("Yandex", "77.88.8.8"); P("Gateway", "gateway");
        }
    }

    public static Settings Load() {
        Settings s = null;
        bool existed = false;
        try {
            if (File.Exists(File_)) {
                existed = true;
                s = JsonSerializer.Deserialize<Settings>(File.ReadAllText(File_), Jo);
                if (s != null && !s.Remember) s = new Settings { Remember = false };
            }
        } catch { s = null; }
        s ??= new Settings();
        // Старые конфиги без поля LangPicked — считаем язык уже выбранным
        if (existed) s.LangPicked = true;
        if (string.IsNullOrWhiteSpace(s.HomeLayout)) s.HomeLayout = "bind,quick,target,fx,script";
        if(s.HomeLayout=="bind,quick,target,fx,script")s.HomeLayout="target,monitor,fx,script,bind,quick";
        s.Seed();
        s.Scenarios ??= new(); s.Scenarios.Validate();
        s.TrafficRules??=new();s.RunHistory??=new();s.ComparisonRecoveryMarks??=new();
        return s;
    }

    public void Save() {
        try {
            Directory.CreateDirectory(Dir_);
            string temp = File_ + ".tmp";
            File.WriteAllText(temp, JsonSerializer.Serialize(Remember ? this : new Settings { Remember = false }, Jo));
            File.Move(temp, File_, true);
        } catch (Exception e) { Log.E("save settings: " + e.Message); }
    }

    public static void DeleteFile() { try { File.Delete(File_); } catch { } }
}
