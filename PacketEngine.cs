using System;
using System.Buffers;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;

class Engine
{
    public static readonly string Version =
        ((System.Reflection.AssemblyInformationalVersionAttribute)Attribute.GetCustomAttribute(
            typeof(Engine).Assembly, typeof(System.Reflection.AssemblyInformationalVersionAttribute)))
        ?.InformationalVersion.Split('+')[0] ?? "unknown";
    readonly Settings settings;
    NetworkConfig config;
    NetworkConfig runOverride;
    readonly SemaphoreSlim lifecycle = new(1, 1);
    readonly object sync = new();
    readonly PacketSchedule<Packet> queue;
    readonly IPacketTransport transport;
    public bool AllowDriverLoad{get=>transport is WinDivertTransport native&&native.AllowDriverLoad;set{if(transport is WinDivertTransport native)native.AllowDriverLoad=value;}}
    Thread receiver, sender, tracker;
    volatile bool running;
    public volatile bool On;
    bool processMode;
    string processNames;
    bool processTree;
    HashSet<int> ports = new();
    public long Seen, Hit, Dropped, LossDropped, OutageDropped, Duped, Bytes, Sent, SentBytes, Bypassed, SendErrors, OverflowDropped, ExpiredDropped, StopDropped;
    public double DelayMax, LiveDelay, ActualHoldMs;
    public int MaxQ;
    public int Seed { get; private set; }
    public int LastSendError;
    public int LastReceiveError;
    public long Reinjected;
    public Action<byte[], int, Addr> Observe;
    internal Func<byte[], int, Addr, (bool ok, uint sent, int error)> Sender;
    sealed class LiveRule { public TrafficRule Rule; public RuleCounters Counts; public Direction In, Out; }
    LiveRule[] trafficRules = Array.Empty<LiveRule>();
    System.Collections.Generic.Dictionary<FlowKey,LiveRule> trafficIndex = new();
    public RuleCounters[] RuleStatistics => Volatile.Read(ref trafficRules).Select(r=>r.Counts).ToArray();
    public void SetTrafficRules(System.Collections.Generic.IEnumerable<TrafficRule> rules)
    {
        var previous=Volatile.Read(ref trafficRules);var copies=rules.Select(r=>ModelJson.Clone(r)).ToArray();
        foreach(var r in copies){if(string.IsNullOrWhiteSpace(r.Id)||r.Flow==null||r.Flow.Protocol is not (6 or 17)||r.Flow.LocalPort is <1 or >65535||r.Flow.RemotePort is <1 or >65535||!IPAddress.TryParse(r.Flow.LocalAddress,out var local)||!IPAddress.TryParse(r.Flow.RemoteAddress,out var remote)||local.AddressFamily!=remote.AddressFamily)throw new ArgumentException("Invalid rule identity or flow endpoints");r.Effects??=new();r.Effects.Inbound??=new();r.Effects.Outbound??=new();r.Effects.Inbound.Normalize();r.Effects.Outbound.Normalize();}
        if(copies.Select(r=>r.Id).Distinct().Count()!=copies.Length)throw new ArgumentException("Rule IDs must be unique");
        if(copies.Any(r=>r.Flow==null||r.Flow.RemotePort==0)||copies.Where((r,i)=>copies.Take(i).Any(p=>p.Flow.Matches(r.Flow))).Any())throw new ArgumentException("Rules require unique complete flows.");
        if(On&&!copies.Select(r=>r.Flow).ToHashSet().SetEquals(previous.Select(r=>r.Rule.Flow)))throw new InvalidOperationException("Stop the engine before changing the set of target flows.");
        LiveRule Runtime(TrafficRule r){var old=previous.FirstOrDefault(p=>p.Rule.Id==r.Id);if(old!=null&&System.Text.Json.JsonSerializer.Serialize(old.Rule,ModelJson.Options)==System.Text.Json.JsonSerializer.Serialize(r,ModelJson.Options))return old;int seed=On?Seed:settings.RandomSeed;return new(){Rule=r,Counts=old?.Counts??new(){Id=r.Id,Name=r.Name},In=new(){Random=new(seed),Group=r.Id,EffectToken="new-rule",Started=Now(),NextSpike=Now()+r.Effects.Inbound.SpikeEvery*1000},Out=new(){Outbound=true,Random=new(unchecked(seed+104729)),Group=r.Id,EffectToken="new-rule",Started=Now(),NextSpike=Now()+r.Effects.Outbound.SpikeEvery*1000}};}
        var updated=copies.Select(Runtime).ToArray();
        var index=new System.Collections.Generic.Dictionary<FlowKey,LiveRule>();foreach(var rule in updated){index[rule.Rule.Flow]=rule;if(rule.Rule.Flow.Loopback)index[rule.Rule.Flow.Reverse]=rule;}
        lock(sync){foreach(var old in previous)if(!updated.Contains(old)){queue.Release(false,Now(),old.Rule.Id);queue.Release(true,Now(),old.Rule.Id);}queue.Release(false,Now());queue.Release(true,Now());Volatile.Write(ref trafficRules,updated);Volatile.Write(ref trafficIndex,index);Monitor.PulseAll(sync);}
    }
    public event Action<string> Event;
    class Packet { public byte[] Data; public int Length; public Addr Address; public RuleCounters Rule; }
    class Direction
    {
        public ImpairmentRandom Random;
        public double BwNext, NextSpike, SpikeEnd, Started;
        public bool LastDrop;
        public FreezeWindow Freeze = new();
        public string EffectToken = "";
        public string Group; public bool Outbound;
        public RuleCounters Rule;
    }
    Direction incoming, outgoing;
    public Engine(Settings s, IPacketTransport transport = null)
    {
        this.transport=transport??new WinDivertTransport();
        settings = s; config = NetworkConfig.From(s);
        queue = new PacketSchedule<Packet>((p, reason) =>
        {
            ArrayPool<byte>.Shared.Return(p.Data);
            Interlocked.Increment(ref Dropped);
            if (reason == DropReason.Overflow) Interlocked.Increment(ref OverflowDropped);
            if (reason == DropReason.Expired) Interlocked.Increment(ref ExpiredDropped);
            if (reason == DropReason.Stop) Interlocked.Increment(ref StopDropped);
            if(p.Rule!=null){if(reason==DropReason.Overflow)Interlocked.Increment(ref p.Rule.Overflow);if(reason==DropReason.Expired)Interlocked.Increment(ref p.Rule.Expired);if(reason==DropReason.Stop)Interlocked.Increment(ref p.Rule.Stopped);}
        });
    }
    public int Qn { get { lock (sync) return queue.Count; } }
    public long QueueBytes { get { lock (sync) return queue.Bytes; } }
    public static double Now() => Stopwatch.GetTimestamp() * 1000.0 / Stopwatch.Frequency;
    public void UpdateSettings() { Volatile.Write(ref config, NetworkConfig.From(settings)); lock (sync) Monitor.Pulse(sync); }
    public void Override(NetworkConfig value) { Volatile.Write(ref runOverride, value?.Copy()); lock (sync) Monitor.Pulse(sync); }
    internal NetworkConfig Current => Volatile.Read(ref runOverride) ?? Volatile.Read(ref config);
    internal RunTarget ActiveTarget { get; private set; }
    internal TrafficRule[] ActiveRules => Volatile.Read(ref trafficRules).Select(r => r.Rule).ToArray();
    internal ManualRunResult LastManualRun { get; private set; }
    NetworkConfig manualStartProfile;
    bool scenarioSession;
    internal sealed record ManualRunResult(RunTarget Target, NetworkConfig Profile, long Seen, long Matched, long Reinjected, long Dropped, long SendErrors);
    public Task<string> StartAsync() => Task.Run(() => { lifecycle.Wait(); try { return StartCore(); } finally { lifecycle.Release(); } });
    internal Task<string> StartScenarioAsync(NetworkConfig initial, int seed) => Task.Run(() =>
    {
        lifecycle.Wait();
        try
        {
            StopCore();
            Override(initial);
            try { return StartCore(seed); }
            finally { if (!On) Override(null); }
        }
        finally { lifecycle.Release(); }
    });
    public Task StopAsync() => Task.Run(() => { lifecycle.Wait(); try { StopCore(); } finally { lifecycle.Release(); } });
    public void StopNow() { lifecycle.Wait(); try { StopCore(); } finally { lifecycle.Release(); } }
    internal static string BuildFilter(Settings s, out string error)
    {
        error=null;
        var protocols = new List<string>(); if (s.Tcp) protocols.Add("tcp"); if (s.Udp) protocols.Add("udp"); if (s.Icmp) { protocols.Add("icmp"); protocols.Add("icmpv6"); }
        if (protocols.Count == 0) { error = "err.proto"; return null; }
        if (s.Icmp && !s.Tcp && !s.Udp && !s.ProbeFeedback) { error = "err.baseline"; return null; }
        bool hasIp = IPAddress.TryParse((s.Ip ?? "").Trim(), out var ip), hasPort = ushort.TryParse((s.Port ?? "").Trim(), out var port);
        if (!string.IsNullOrWhiteSpace(s.Ip) && !hasIp) { error = "err.pick"; return null; }
        if (!string.IsNullOrWhiteSpace(s.Port) && !hasPort) { error = "err.pick"; return null; }
        bool processMode = !s.All && !string.IsNullOrWhiteSpace(s.Proc);
        if (!s.All && !processMode && !hasIp && !hasPort) { error = "err.pick"; return null; }
        string filter = "(" + string.Join(" or ", protocols) + ") and !impostor";
        if (!s.Loop) filter += " and not loopback";
        if (s.Dir == 1) filter += " and outbound"; else if (s.Dir == 2) filter += " and inbound";
        if (hasIp) { string family = ip.AddressFamily == AddressFamily.InterNetwork ? "ip" : "ipv6"; filter += $" and ({family}.SrcAddr == {ip} or {family}.DstAddr == {ip})"; }
        if (hasPort) filter += $" and (tcp.SrcPort == {port} or tcp.DstPort == {port} or udp.SrcPort == {port} or udp.DstPort == {port})";
        // Baseline ICMP probes bypass all impairments, unless feedback mode is explicitly selected.
        if (!s.ProbeFeedback) filter += " and not icmp and not icmpv6";
        return filter;
    }
    string StartCore(int? scenarioSeed = null)
    {
        if (On) return null;
        UpdateSettings(); var s = settings;
        var activeRules=Volatile.Read(ref trafficRules);
        string filter=activeRules.Length>0?"("+string.Join(" or ",activeRules.Select(r=>"("+r.Rule.Flow.Filter+")"))+") and not impostor":BuildFilter(s,out _);
        if(filter==null){BuildFilter(s,out var error);return error;}
        processMode=activeRules.Length==0&&!s.All&&!string.IsNullOrWhiteSpace(s.Proc);processNames=s.Proc;processTree=s.Tree;
        ports = processMode ? Procs.Ports(processNames, processTree) : new();
        if (!DriverChecks.Compile(filter, out string diagnostic)) { Log.E("WinDivert filter: " + diagnostic + " filter=" + filter); return "err.filter|" + diagnostic; }
        var target = RunTarget.From(s, "", snapshotRules: false);
        target.FlowRules = activeRules.Select(r => ModelJson.Clone(r.Rule)).ToList();
        int openError=transport.Open(filter);
        if(openError!=0){Log.E("Transport open failed code="+openError+" filter="+filter);return openError==1060?"err.driverload":openError==5?"err.admin":openError==2?"err.nodrv":"err.code|"+openError;}
        ActiveTarget = target;
        scenarioSession = scenarioSeed.HasValue;
        manualStartProfile = scenarioSession ? null : Current.Copy();
        Seed = scenarioSeed ?? (s.FixedSeed ? s.RandomSeed : Random.Shared.Next());
        double now = Now(); incoming = new() { Random = new(Seed), Started = now }; outgoing = new() { Outbound=true, Random = new(unchecked(Seed + 104729)), Started = now };
        incoming.NextSpike = now + Current.Inbound.SpikeEvery * 1000; outgoing.NextSpike = now + Current.Outbound.SpikeEvery * 1000;
        lock (sync) { queue.Clear(DropReason.Stop); queue.MaxPackets = Math.Clamp(s.QueuePackets, 16, 1000000); queue.MaxBytes = Math.Clamp(s.QueueMegabytes, 1, 1024) * 1024L * 1024; queue.MaxAgeMs = Math.Clamp(s.QueueAgeSeconds, 0.1, 3600) * 1000; queue.Policy = s.QueuePolicy; }
        Seen = Hit = Dropped = LossDropped = OutageDropped = Duped = Bytes = Sent = SentBytes = Bypassed = SendErrors = OverflowDropped = ExpiredDropped = StopDropped = 0; DelayMax = LiveDelay = ActualHoldMs = 0; MaxQ = 0; LastSendError = 0;
        Reinjected=0;LastReceiveError=0;
        int ruleSeed=Seed;
        foreach(var r in activeRules){r.In.Started=r.Out.Started=now;r.In.Rule=r.Out.Rule=r.Counts;r.In.Freeze=new();r.Out.Freeze=new();r.In.Random=new(ruleSeed);r.Out.Random=new(unchecked(ruleSeed+104729));ruleSeed=unchecked(ruleSeed+209458);r.In.BwNext=r.Out.BwNext=0;r.In.NextSpike=now+r.Rule.Effects.Inbound.SpikeEvery*1000;r.Out.NextSpike=now+r.Rule.Effects.Outbound.SpikeEvery*1000;r.Counts.Matched=r.Counts.Reinjected=r.Counts.IntentionalDrop=r.Counts.Overflow=r.Counts.Expired=r.Counts.Stopped=r.Counts.SendFailures=0;}
        running = true; On = true; N.timeBeginPeriod(1);
        receiver = new Thread(()=>Guard(Receive)) { IsBackground = true, Name = "LagLab receive" }; sender = new Thread(()=>Guard(SendLoop)) { IsBackground = true, Name = "LagLab schedule" }; tracker = new Thread(()=>Guard(Track)) { IsBackground = true, Name = "LagLab processes" };
        SessionStartedUtc = DateTime.UtcNow;
        receiver.Start(); sender.Start(); tracker.Start(); Event?.Invoke("engine.start seed=" + Seed); Log.I("started filter=" + filter); return null;
    }
    public DateTime SessionStartedUtc { get; private set; }
    void StopCore()
    {
        if (!On) return; running = false;
        // Shutdown receive first; close only after both workers have exited. No handle reuse races.
        bool closedEarly=!transport.Shutdown();
        if(closedEarly)transport.Close();
        lock (sync) { Monitor.PulseAll(sync); }
        receiver?.Join(); sender?.Join(); tracker?.Join();
        lock (sync) { queue.Clear(DropReason.Stop); }
        if(!closedEarly)transport.Close();
        if (!scenarioSession && ActiveTarget != null)
            LastManualRun = new(ActiveTarget, manualStartProfile, Seen, Hit, Reinjected, Dropped, SendErrors);
        ActiveTarget = null;
        On = false; N.timeEndPeriod(1); LiveDelay = 0; Event?.Invoke("engine.stop");
    }
    void Guard(Action work){try{work();}catch(Exception error){Log.E("engine worker: "+error);running=false;_ = StopAsync();}}
    void Receive()
    {
        var b = new byte[65535]; var a = new Addr();
        while (running)
        {
            if (!transport.Receive(b, out var n, ref a)) { if (running) {LastReceiveError=transport.ReceiveError;running=false;_ = StopAsync();} break; }
            Interlocked.Increment(ref Seen);
            if (!running) { Interlocked.Increment(ref StopDropped); Interlocked.Increment(ref Dropped); break; }
            try{Observe?.Invoke(b,(int)n,a);}catch(Exception error){Log.W("observer: "+error.Message);}
            var rules=Volatile.Read(ref trafficRules);
            if(rules.Length>0){
                LiveRule chosen=null;if(PacketCodec.TryParse(b.AsSpan(0,(int)n),out var parsed) && parsed.Flow(a.Out) is { } key){Volatile.Read(ref trafficIndex).TryGetValue(key,out chosen);if(chosen!=null&&!chosen.Rule.Enabled)chosen=null;}
                if(chosen==null){Send(b,(int)n,a,false);continue;}
                Interlocked.Increment(ref Hit);Interlocked.Add(ref Bytes,n);Interlocked.Increment(ref chosen.Counts.Matched);
                bool logicalOut=parsed.Source==chosen.Rule.Flow.LocalAddress&&parsed.SourcePort==chosen.Rule.Flow.LocalPort;var direction=logicalOut?chosen.Out:chosen.In;direction.Rule=chosen.Counts;
                var effects=chosen.Rule.FollowScenario?Current:chosen.Rule.Effects;
                if(!effects.Enabled){Send(b,(int)n,a,true,chosen.Counts);continue;}
                Apply(b,(int)n,a,logicalOut?effects.Outbound:effects.Inbound,direction);continue;
            }
            if (!Match(b, (int)n, a)) { Send(b, (int)n, a, false); continue; }
            Interlocked.Increment(ref Hit); Interlocked.Add(ref Bytes, n);
            var c = Current; if (!c.Enabled) { Send(b, (int)n, a); continue; }
            Apply(b, (int)n, a, a.Out ? c.Outbound : c.Inbound, a.Out ? outgoing : incoming);
        }
    }
    bool Match(byte[] p, int n, Addr a)
    {
        if (!processMode) return true;
        if (n < 20) return false; int version = p[0] >> 4, off, proto;
        if (version == 4) { off = (p[0] & 15) * 4; proto = p[9]; }
        else if (version == 6 && n >= 40) { off = 40; proto = p[6]; } else return false;
        // Extension headers/fragments are deliberately not attributed by a guessed port.
        if ((proto != 6 && proto != 17) || off < 20 || n < off + 4) return false;
        var active = Volatile.Read(ref ports); int sp = (p[off] << 8) | p[off + 1], dp = (p[off + 2] << 8) | p[off + 3];
        if ((a.Flags & 0x40000) != 0) return active.Contains((proto << 16) | sp) || active.Contains((proto << 16) | dp);
        return active.Contains((proto << 16) | (a.Out ? sp : dp));
    }
    internal void Send(byte[] p, int n, Addr a, bool selected = true, RuleCounters rule = null)
    {
        bool ok;uint sent;int error;
        if(Sender!=null){var result=Sender(p,n,a);ok=result.ok;sent=result.sent;error=result.error;}
        else {var result=transport.Send(p,n,a);ok=result.ok;sent=result.sent;error=result.error;}
        if (ok && sent == n) {Interlocked.Increment(ref Reinjected);if(rule!=null)Interlocked.Increment(ref rule.Reinjected); if (selected) { Interlocked.Increment(ref Sent); Interlocked.Add(ref SentBytes, n); } else Interlocked.Increment(ref Bypassed); }
        else { LastSendError = error==0?13:error; Interlocked.Increment(ref SendErrors);if(rule!=null)Interlocked.Increment(ref rule.SendFailures); }
    }
    void RefreshFreeze(Direction d, EffectProfile p, double now, bool outbound)
    {
        lock (sync)
        {
            if (d.Freeze.Update(p, now)) queue.Release(outbound, now,d.Group);
        }
    }
    void Apply(byte[] b, int n, Addr a, EffectProfile p, Direction d)
    {
        double now = Now(), due = now; RefreshFreeze(d, p, now, d.Outbound);
        if (d.EffectToken != p.FreezeToken) { d.EffectToken = p.FreezeToken; d.Started = now; d.NextSpike = now + p.SpikeEvery * 1000; d.BwNext = now; }
        bool outage = p.OutageEvery > 0 && p.OutageDuration > 0 && ((now - d.Started) / 1000 % p.OutageEvery) < p.OutageDuration;
        if (outage || (p.LossOn && d.Random.Next() * 100 < (d.LastDrop ? Math.Max(p.Loss, p.Burst) : p.Loss))) { d.LastDrop = true; Interlocked.Increment(ref Dropped);if(d.Rule!=null)Interlocked.Increment(ref d.Rule.IntentionalDrop);if(outage)Interlocked.Increment(ref OutageDropped);else Interlocked.Increment(ref LossDropped);return; }
        d.LastDrop = false;
        if (p.DelayOn) due += Math.Max(0, p.Delay + d.Random.Jitter(p));
        if (p.ReOn && d.Random.Next() * 100 < p.Re) due += p.ReMs;
        if (p.BwOn) { double next = Math.Max(d.BwNext, now) + n * 1000.0 / (p.Kbps * 1024); if (next - now > queue.MaxAgeMs) { Interlocked.Increment(ref Dropped); Interlocked.Increment(ref OverflowDropped);if(d.Rule!=null)Interlocked.Increment(ref d.Rule.Overflow); return; } d.BwNext = next; due = Math.Max(due, d.BwNext); } else d.BwNext = now;
        if (p.SpikeOn) { if (now >= d.NextSpike) { d.SpikeEnd = now + p.SpikeMs; d.NextSpike = d.SpikeEnd + p.SpikeEvery * 1000 * (0.5 + d.Random.Next()); Event?.Invoke("effect.spike " + p.SpikeMs); } if (now < d.SpikeEnd) due = Math.Max(due, d.SpikeEnd); }
        bool hold; lock (sync) hold = d.Freeze.Holding(now);
        double delay = due - now; LiveDelay = LiveDelay * 0.85 + delay * 0.15; DelayMax = Math.Max(DelayMax, delay);
        Enqueue(b, n, a, due, now, hold,d);
        if (p.DupOn && d.Random.Next() * 100 < p.Dup) { Interlocked.Increment(ref Duped); Enqueue(b, n, a, due + 1, now, hold,d); }
    }
    void Enqueue(byte[] b, int n, Addr a, double due, double now, bool hold, Direction d)
    {
        var data = ArrayPool<byte>.Shared.Rent(n); Buffer.BlockCopy(b, 0, data, 0, n);
        lock (sync) { if(d.Group!=null&&!trafficRules.Any(r=>ReferenceEquals(d,r.In)||ReferenceEquals(d,r.Out)))hold=false;queue.Add(new() { Data = data, Length = n, Address = a, Rule=d.Rule }, data.Length, due, now, hold, d.Outbound,d.Group); MaxQ = Math.Max(MaxQ, queue.Count); Monitor.Pulse(sync); }
    }
    void SendLoop()
    {
        while (running)
        {
            double now = Now(); var c = Current;
            RefreshFreeze(incoming, c.Enabled ? c.Inbound : new(), now, false); RefreshFreeze(outgoing, c.Enabled ? c.Outbound : new(), now, true);
            foreach(var rule in Volatile.Read(ref trafficRules)){var effects=rule.Rule.FollowScenario?c:rule.Rule.Effects;bool enabled=rule.Rule.Enabled&&effects.Enabled;RefreshFreeze(rule.In,enabled?effects.Inbound:new(),now,false);RefreshFreeze(rule.Out,enabled?effects.Outbound:new(),now,true);}
            Packet p; double residence;
            lock (sync) { if (!queue.Take(now, out p, out residence)) { Monitor.Wait(sync, queue.WaitMilliseconds(now)); continue; } }
            try{if (running) { ActualHoldMs = ActualHoldMs * 0.85 + residence * 0.15; Send(p.Data, p.Length, p.Address,true,p.Rule); } else { Interlocked.Increment(ref StopDropped); Interlocked.Increment(ref Dropped);if(p.Rule!=null)Interlocked.Increment(ref p.Rule.Stopped); }}
            finally{ArrayPool<byte>.Shared.Return(p.Data);}
        }
    }
    void Track() { while (running) { if (processMode) { try { Volatile.Write(ref ports, Procs.Ports(processNames, processTree)); } catch (Exception e) { Log.W("process scan: " + e.Message); } } for (int i = 0; i < 8 && running; i++) Thread.Sleep(50); } }
}
