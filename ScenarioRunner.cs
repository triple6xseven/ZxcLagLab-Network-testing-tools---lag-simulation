using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net.NetworkInformation;
using System.Threading;
using System.Threading.Tasks;

class RunEvent { public double Time; public DateTime Utc; public string Kind = "", Message = ""; }
class RunSample { public double Time, RequestedDelay, ActualHoldMs; public long Seen, Sent, SentBytes, Lost, Outage, DroppedTotal, SendErrors, Overflow, Expired, Stopped, QueueBytes, Bytes; public int QueuePackets; }
class RunTarget
{
    public List<TrafficRule> FlowRules = new();
    public string Process = "", Ip = "", Port = "", Probe = "";
    public bool All, Tcp = true, Udp = true, Icmp, Loop, Tree, Feedback;
    public int Direction, QueuePackets = 8192, QueueMegabytes = 32;
    public double QueueAgeSeconds = 30;
    public QueuePolicy QueuePolicy;
    public static RunTarget From(Settings s, string probe, bool snapshotRules = true) => new() { FlowRules=s.UseLocalTestScope ? new() : snapshotRules ? ModelJson.Clone(s.TrafficRules) : s.TrafficRules, Process = s.Proc, Ip = s.Ip, Port = s.Port, All = s.All, Tcp = s.Tcp, Udp = s.Udp, Icmp = s.Icmp, Loop = s.Loop, Tree = s.Tree, Direction = s.Dir, Feedback = s.ProbeFeedback, Probe = probe, QueuePackets = s.QueuePackets, QueueMegabytes = s.QueueMegabytes, QueueAgeSeconds = s.QueueAgeSeconds, QueuePolicy = s.QueuePolicy };
    public Settings ToSettings() => new() { TrafficRules=FlowRules, Proc = Process, Ip = Ip, Port = Port, All = All, Tcp = Tcp, Udp = Udp, Icmp = Icmp, Loop = Loop, Tree = Tree, Dir = Direction, ProbeFeedback = Feedback, QueuePackets = QueuePackets, QueueMegabytes = QueueMegabytes, QueueAgeSeconds = QueueAgeSeconds, QueuePolicy = QueuePolicy };
}
class RunReport
{
    public RuleCounterSnapshot[] RuleStatistics = Array.Empty<RuleCounterSnapshot>();
    public int SchemaVersion = 1;
    public string EngineVersion = Engine.Version, AppVersion = Engine.Version, OperatingSystem = Environment.OSVersion.ToString(), Runtime = Environment.Version.ToString(), Target = "", ProbeHost = "";
    public DateTime StartedUtc = DateTime.UtcNow, FinishedUtc;
    public Scenario Scenario;
    public RunTarget TargetConfig;
    public int Seed;
    public bool Feedback;
    public string Result = "running", Error = "";
    public List<RunSample> Samples = new();
    public List<ProbeSample> Probes = new();
    public List<RunEvent> Events = new();
    public long OmittedSamples, OmittedEvents, OmittedProbes;
    // Entries are append-only after publication by the runner. Copy the lists
    // while synchronized so slow disk writes never hold the runner lock.
    internal RunReport Snapshot()
    {
        var copy = (RunReport)MemberwiseClone();
        copy.Samples = new(Samples); copy.Probes = new(Probes); copy.Events = new(Events);
        copy.RuleStatistics = (RuleCounterSnapshot[])RuleStatistics.Clone();
        return copy;
    }
}

// A single run owns the transport override. Its clock is independent of WPF/rendering.
class ScenarioRunner : IDisposable
{
    readonly Engine engine; readonly Settings settings;
    readonly object sync = new();
    readonly SemaphoreSlim lifecycle = new(1, 1);
    CancellationTokenSource cancel;
    Task worker;
    bool disposed;
    readonly Stopwatch clock = new();
    double heldAt, pausedTotal;
    NetworkConfig original, last;
    Scenario scenario;
    readonly Dictionary<string, RuleState> rules = new();
    volatile bool running, paused;
    public bool Running { get => running; private set => running = value; }
    public bool Paused { get => paused; private set => paused = value; }
    public double Position { get { lock (sync) return Math.Max(0, (Paused ? heldAt : clock.Elapsed.TotalSeconds) - pausedTotal); } }
    public Scenario Active => scenario;
    public ScenarioHistoryEntry CompletedSummary(){lock(sync){if(Report==null||Running||Report.Result=="running")return null;var s=Report.Samples.LastOrDefault();return new(Report.StartedUtc,Report.Scenario.Name,Report.Result,Report.Seed,Position,s?.Seen??0,s?.Sent??0,s?.DroppedTotal??0,s?.SendErrors??0);}}
    public RunReport Report { get; private set; }
    public event Action<string> Notice;
    public string ProbeHost = "";
    double runLength;
    ProbeSample[] replay = Array.Empty<ProbeSample>();
    string activeProbe = "";
    public ScenarioRunner(Engine e, Settings s) { engine = e; settings = s; engine.Event += EngineEvent; }
    void RecordEvent(string kind, string message)
    {
        // Caller holds sync. A closed report cannot receive a late engine event.
        if (Report == null) return;
        if (Report.Events.Count < 100000) Report.Events.Add(new() { Time = Position, Utc = DateTime.UtcNow, Kind = kind, Message = message });
        else Report.OmittedEvents++;
    }
    void Notify(string message)
    {
        var subscribers = Notice;
        if (subscribers == null) return;
        foreach (Action<string> subscriber in subscribers.GetInvocationList())
            try { subscriber(message); } catch (Exception e) { Log.W("scenario notice: " + e.Message); }
    }
    void EngineEvent(string text) { lock (sync) { if (!Running) return; RecordEvent("engine", text); } Notify(text); }
    void AddEvent(string kind, string message) { lock (sync) { if (!Running) return; RecordEvent(kind, message); } Notify(message); }
    public async Task StartAsync(Scenario source)
    {
        await lifecycle.WaitAsync().ConfigureAwait(false); try
        {
            ObjectDisposedException.ThrowIf(disposed, this);
            if (Running) throw new InvalidOperationException("Stop the active run first");
            if (worker != null) await worker.ConfigureAwait(false);
            cancel?.Dispose(); cancel = null;
            scenario = ModelJson.Clone(source); scenario.Validate(); if (scenario.Length <= 0) throw new ArgumentException("Add at least one clip");
            foreach (var c in scenario.Clips.Where(x => x.LinkedPreset))
            {
                var p = settings.Presets.FirstOrDefault(x => x.Id == c.PresetId) ?? throw new ArgumentException("Linked preset missing: " + c.PresetId);
                var ep = new EffectProfile(); foreach (var pair in p.V) { var f = typeof(EffectProfile).GetField(pair.Key); if (f == null) continue; f.SetValue(ep, f.FieldType == typeof(bool) ? (object)(pair.Value > 0.5) : pair.Value); }
                c.Effects = p.Snapshot?.Copy() ?? new() { Inbound = ep.Copy().Normalize(), Outbound = ep.Copy().Normalize() }; c.LinkedPreset = false;
            }
            original = NetworkConfig.From(settings);
            runLength = scenario.Length;
            replay = scenario.Measurements.OrderBy(p => p.Time).ToArray();
            activeProbe = (ProbeHost ?? "").Trim();
            last = scenario.EvaluateAtLength(0, runLength);
            string error = await engine.StartScenarioAsync(last, scenario.Seed).ConfigureAwait(false);
            if (error != null) throw new InvalidOperationException(error);
            Report = new() { StartedUtc = engine.SessionStartedUtc, Scenario = ModelJson.Clone(scenario), Seed = engine.Seed, Feedback = settings.ProbeFeedback, Target = $"process={settings.Proc}; ip={settings.Ip}; port={settings.Port}; all={settings.All}; direction={settings.Dir}; TCP={settings.Tcp}; UDP={settings.Udp}; ICMP={settings.Icmp}", ProbeHost = activeProbe };
            Report.TargetConfig = engine.ActiveTarget ?? RunTarget.From(settings, activeProbe);
            Report.TargetConfig.Probe = activeProbe;
            rules.Clear(); foreach (var r in scenario.Rules) rules[r.Id] = new();
            cancel = new(); pausedTotal = 0; Paused = false; clock.Restart(); Running = true;
            AddEvent("run", "run.start " + scenario.Name);
            var token = cancel.Token;
            worker = Task.Run(() => Loop(token));
        }
        finally { lifecycle.Release(); }
    }
    public void Pause() { const string message = "run.pause (current effects remain active)"; lock (sync) { if (!Running || Paused) return; heldAt = clock.Elapsed.TotalSeconds; Paused = true; RecordEvent("run", message); } Notify(message); }
    public void Resume() { const string message = "run.resume"; lock (sync) { if (!Running || !Paused) return; pausedTotal += clock.Elapsed.TotalSeconds - heldAt; Paused = false; RecordEvent("run", message); } Notify(message); }
    public async Task StopAsync(bool emergency = false)
    {
        await lifecycle.WaitAsync().ConfigureAwait(false); try
        {
            if (disposed) return;
            if (Running)
            {
                cancel.Cancel();
                if (worker != null) await worker.ConfigureAwait(false);
                if (emergency) await engine.StopAsync().ConfigureAwait(false);
                Finish(emergency ? "emergency" : "stopped", emergency);
            }
            else if (emergency) await engine.StopAsync().ConfigureAwait(false);
        }
        finally { lifecycle.Release(); }
    }
    void Finish(string result, bool emergency = false)
    {
        string message = "run." + result;
        lock(sync) {
            if (!Running) return;
            RecordEvent("run", message);
            if (Paused) pausedTotal += clock.Elapsed.TotalSeconds - heldAt;
            Paused = false; clock.Stop(); Report.FinishedUtc = DateTime.UtcNow;
            var behavior = emergency ? StopBehavior.Disable : scenario.Stop;
            if (behavior == StopBehavior.Keep) { (last.Enabled ? last.Inbound : new EffectProfile()).To(settings); settings.Outbound = last.Enabled ? last.Outbound.Copy() : new(); settings.SplitDirections = true; }
            if (behavior == StopBehavior.Disable) { new EffectProfile().To(settings); settings.Outbound = new(); }
            engine.Override(null); engine.UpdateSettings();
            Sample(Position, final: true);
            Report.Result = result;
            // Publish completion only after teardown and final report sample.
            Running = false;
        }
        Notify(message);
    }
    void Sample(double time, bool final = false) { lock (sync) {
        Report.RuleStatistics = engine.RuleStatistics.Select(r => r.Snapshot()).ToArray();
        var samples = Report.Samples;
        bool replace = final && samples.Count > 0 && (samples.Count >= 100000 || samples[^1].Time == time);
        if (!replace && samples.Count >= 100000) { Report.OmittedSamples++; return; }
        var value = new RunSample { Time = time, RequestedDelay = engine.LiveDelay, ActualHoldMs = engine.ActualHoldMs, Seen = engine.Seen, Sent = engine.Sent, SentBytes = engine.SentBytes, Lost = engine.LossDropped, Outage = engine.OutageDropped, DroppedTotal = engine.Dropped, SendErrors = engine.SendErrors, Overflow = engine.OverflowDropped, Expired = engine.ExpiredDropped, Stopped = engine.StopDropped, Bytes = engine.Bytes, QueuePackets = engine.Qn, QueueBytes = engine.QueueBytes };
        if (replace) { if (samples[^1].Time != time) Report.OmittedSamples++; samples[^1] = value; }
        else samples.Add(value);
    } }
    async Task Loop(CancellationToken ct)
    {
        double nextSample = 0, nextProbe = 0; Task<ProbeSample> probe = null; ProbeSample latest = null;
        string previous = "";
        try
        {
            using var ping = new Ping();
            while (!ct.IsCancellationRequested)
            {
                if (!engine.On) { Finish("transport-stopped"); return; }
                double time = Position;
                if (!Paused)
                {
                    if (scenario.Loops > 0 && time >= runLength * scenario.Loops) { Finish("completed"); return; }
                    last = scenario.EvaluateAtLength(time, runLength);
                    if (scenario.ReplayMeasurements) { latest = LatestMeasurement(replay, time); }
                    else
                    {
                        if (probe != null && probe.IsCompleted) { latest = await probe; probe = null; if (latest != null) { lock (sync) { if (Report.Probes.Count < 100000) Report.Probes.Add(latest); else Report.OmittedProbes++; } } }
                        if (activeProbe.Length > 0 && probe == null && time >= nextProbe) { nextProbe = time + 1; probe = Probe(ping, time,ct); }
                    }
                    foreach (var r in scenario.Rules.OrderBy(r => r.Priority))
                    {
                        var state = rules[r.Id];
                        if (state.Observe(r, latest, time))
                        {
                            string evidence = latest == null || time - latest.Time > 3 ? " (evidence stale)"
                                : $" RTT={latest.Rtt:0.0} jitter={latest.Jitter:0.0} loss={latest.Loss:0.0}%";
                            AddEvent("rule", r.Name + " " + (state.Active ? "enter" : "exit") + evidence);
                        }
                        if (state.Active) last = r.Effects.Copy();
                    }
                    engine.Override(last);
                    double local = time % runLength; string names = string.Join(" + ", scenario.Clips.Where(c => local >= c.Start && local < c.End).Select(c => c.Name));
                    if (names != previous) { previous = names; AddEvent("step", names.Length == 0 ? "step.clean" : "step " + names); }
                    if (time >= nextSample) { Sample(time); nextSample = time + 0.25; }
                }
                await Task.Delay(10, ct);
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception e) { Report.Error = e.ToString(); Finish("failed"); }
        finally { if (probe != null) { try { await probe; } catch { } } }
    }
    internal static ProbeSample LatestMeasurement(ProbeSample[] ordered, double time)
    {
        int lo = 0, hi = ordered.Length;
        while (lo < hi) { int mid = lo + (hi - lo) / 2; if (ordered[mid].Time <= time) lo = mid + 1; else hi = mid; }
        return lo == 0 ? null : ordered[lo-1];
    }
    async Task<ProbeSample> Probe(Ping ping, double time,CancellationToken ct)
    {
        double rtt = -1; try { var r = await ping.SendPingAsync(activeProbe,TimeSpan.FromSeconds(1),new byte[32],null,ct); if (r.Status == IPStatus.Success) rtt = r.RoundtripTime; } catch { }
        if(ct.IsCancellationRequested)return null;
        lock (sync) { var values = Report.Probes.TakeLast(19).Select(p => p.Rtt).Append(rtt).ToArray(); return new() { Time = Position, RequestTime = time, Rtt = rtt, Jitter = ProbeStatistics.Jitter(values), Loss = 100.0 * values.Count(x => x < 0) / values.Length, Host = activeProbe, Feedback = Report.Feedback }; }
    }
    public void Export(string path)
    {
        RunReport snapshot;
        lock (sync)
        {
            if (Report == null || Running || Report.Result == "running") throw new InvalidOperationException("A completed report is required.");
            snapshot = Report.Snapshot();
        }
        string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using (var stream = new FileStream(temp, FileMode.CreateNew))
                System.Text.Json.JsonSerializer.Serialize(stream, snapshot, ModelJson.Options);
            File.Move(temp, path, true);
        }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }
    public ProbeSample[] ProbeSnapshot() { lock (sync) return Report?.Probes.TakeLast(240).ToArray() ?? Array.Empty<ProbeSample>(); }
    public List<ProbeSample> AllProbeSnapshot() { lock (sync) return Report == null ? new() : ModelJson.Clone(Report.Probes); }
    public void CaptureFinalStats() { lock (sync) { if (Report != null && !Running) Sample(Position, final: true); } }
    public void Dispose()
    {
        lifecycle.Wait();
        try
        {
            if (disposed) return;
            disposed = true;
            bool ownedActiveRun = Running;
            cancel?.Cancel();
            try { worker?.GetAwaiter().GetResult(); }
            finally {
                try { if (ownedActiveRun) { engine.StopNow(); Finish("disposed", emergency: true); } }
                finally { engine.Event -= EngineEvent; cancel?.Dispose(); }
            }
        }
        finally { lifecycle.Release(); }
    }
}
