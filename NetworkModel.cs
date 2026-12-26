using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;

enum JitterDistribution { Uniform, Normal, Pareto }
enum QueuePolicy { DropNewest, DropOldest }
enum StopBehavior { Restore, Disable, Keep }
enum BlendMode { Replace, Add, Priority }
enum DropReason { Loss, Overflow, Expired, Stop }

class FreezeWindow
{
    bool enabled, released;
    string token = "";
    double duration;
    public double Deadline { get; private set; }
    public bool Update(EffectProfile p, double now)
    {
        bool release = false;
        if (p.FreezeOn && (!enabled || token != p.FreezeToken || duration != p.FreezeMs))
        {
            release = enabled; Deadline = p.FreezeMs == 0 ? double.MaxValue : now + p.FreezeMs;
            token = p.FreezeToken; duration = p.FreezeMs; released = false;
        }
        if (enabled && (!p.FreezeOn || now >= Deadline) && !released) { release = true; released = true; }
        enabled = p.FreezeOn; return release;
    }
    public bool Holding(double now) => enabled && now < Deadline;
}

// Serializable value snapshot. UI settings are never read by the packet worker.
class EffectProfile
{
    public bool DelayOn, LossOn, BwOn, FreezeOn, SpikeOn, DupOn, ReOn;
    public double Delay, Jitter, Loss, Burst, Kbps = 256, FreezeMs, SpikeEvery = 4, SpikeMs = 400, Dup, Re, ReMs;
    public JitterDistribution Distribution;
    public double Correlation;
    public double OutageEvery, OutageDuration;
    public string FreezeToken = "";
    public EffectProfile Copy() => (EffectProfile)MemberwiseClone();
    public static EffectProfile From(Settings s)
    {
        var p = new EffectProfile();
        foreach (var f in Builtin.OnF) typeof(EffectProfile).GetField(f).SetValue(p, typeof(Settings).GetField(f).GetValue(s));
        foreach (var f in Builtin.NumF) typeof(EffectProfile).GetField(f).SetValue(p, typeof(Settings).GetField(f).GetValue(s));
        p.Distribution = s.Distribution; p.Correlation = s.JitterCorrelation;
        p.OutageEvery = s.OutageEvery; p.OutageDuration = s.OutageDuration;
        return p.Normalize();
    }
    public EffectProfile Normalize()
    {
        foreach (var f in Builtin.NumF)
        {
            var fi = typeof(EffectProfile).GetField(f); var v = (double)fi.GetValue(this); var r = Builtin.Rng[f];
            fi.SetValue(this, double.IsFinite(v) ? Math.Clamp(v, r.min, r.max) : r.min);
        }
        Correlation = double.IsFinite(Correlation) ? Math.Clamp(Correlation, 0, 0.99) : 0;
        OutageEvery = double.IsFinite(OutageEvery) ? Math.Clamp(OutageEvery, 0, 86400) : 0;
        OutageDuration = double.IsFinite(OutageDuration) ? Math.Clamp(OutageDuration, 0, 3600) : 0;
        if (!Enum.IsDefined(Distribution)) Distribution = JitterDistribution.Uniform;
        return this;
    }
    public void To(Settings s)
    {
        foreach (var f in Builtin.OnF) typeof(Settings).GetField(f).SetValue(s, typeof(EffectProfile).GetField(f).GetValue(this));
        foreach (var f in Builtin.NumF) typeof(Settings).GetField(f).SetValue(s, typeof(EffectProfile).GetField(f).GetValue(this));
        s.Distribution = Distribution; s.JitterCorrelation = Correlation; s.OutageEvery = OutageEvery; s.OutageDuration = OutageDuration;
    }
    public static EffectProfile Lerp(EffectProfile a, EffectProfile b, double t)
    {
        t = Math.Clamp(t, 0, 1); var p = b.Copy();
        foreach (var f in new[] { "Delay", "Jitter", "Loss", "Burst", "Kbps", "Dup", "Re", "ReMs" })
        {
            var fi = typeof(EffectProfile).GetField(f);
            fi.SetValue(p, (double)fi.GetValue(a) * (1 - t) + (double)fi.GetValue(b) * t);
        }
        // Enabled flags follow the target; amplitude interpolates from/to zero for disabled effects.
        p.Delay = (a.DelayOn ? a.Delay : 0) * (1 - t) + (b.DelayOn ? b.Delay : 0) * t;
        p.Jitter = (a.DelayOn ? a.Jitter : 0) * (1 - t) + (b.DelayOn ? b.Jitter : 0) * t;
        p.Loss = (a.LossOn ? a.Loss : 0) * (1 - t) + (b.LossOn ? b.Loss : 0) * t;
        p.Dup = (a.DupOn ? a.Dup : 0) * (1 - t) + (b.DupOn ? b.Dup : 0) * t;
        p.Re = (a.ReOn ? a.Re : 0) * (1 - t) + (b.ReOn ? b.Re : 0) * t; p.ReOn = a.ReOn || b.ReOn;
        p.Kbps = (a.BwOn ? a.Kbps : Builtin.Rng["Kbps"].max) * (1 - t) + (b.BwOn ? b.Kbps : Builtin.Rng["Kbps"].max) * t; p.BwOn = a.BwOn || b.BwOn;
        p.DelayOn = a.DelayOn || b.DelayOn; p.LossOn = a.LossOn || b.LossOn; p.DupOn = a.DupOn || b.DupOn;
        return p.Normalize();
    }
    public static EffectProfile Add(EffectProfile a, EffectProfile b)
    {
        var p = a.Copy();
        foreach (var f in Builtin.OnF) { var fi = typeof(EffectProfile).GetField(f); fi.SetValue(p, (bool)fi.GetValue(a) || (bool)fi.GetValue(b)); }
        p.Delay = (a.DelayOn ? a.Delay : 0) + (b.DelayOn ? b.Delay : 0); p.Jitter = (a.DelayOn ? a.Jitter : 0) + (b.DelayOn ? b.Jitter : 0);
        p.Loss = 100 * (1 - (1 - (a.LossOn ? a.Loss : 0) / 100) * (1 - (b.LossOn ? b.Loss : 0) / 100));
        p.Dup = Math.Max(a.DupOn ? a.Dup : 0, b.DupOn ? b.Dup : 0); p.Re = Math.Max(a.ReOn ? a.Re : 0, b.ReOn ? b.Re : 0);
        p.ReMs = Math.Max(a.ReOn ? a.ReMs : 0, b.ReOn ? b.ReMs : 0);
        p.Burst = Math.Max(a.LossOn ? a.Burst : 0, b.LossOn ? b.Burst : 0);
        // The profile can represent one periodic outage. A later/higher
        // priority active outage replaces the prior schedule as a unit.
        if (b.OutageEvery > 0 && b.OutageDuration > 0)
        { p.OutageEvery = b.OutageEvery; p.OutageDuration = b.OutageDuration; }
        if (!a.DelayOn && b.DelayOn) { p.Distribution = b.Distribution; p.Correlation = b.Correlation; }
        p.Kbps = a.BwOn && b.BwOn ? Math.Min(a.Kbps, b.Kbps) : b.BwOn ? b.Kbps : a.Kbps;
        p.FreezeMs = (a.FreezeOn && a.FreezeMs == 0) || (b.FreezeOn && b.FreezeMs == 0) ? 0 : Math.Max(a.FreezeOn ? a.FreezeMs : 0, b.FreezeOn ? b.FreezeMs : 0); p.FreezeToken = a.FreezeToken + "+" + b.FreezeToken;
        p.SpikeMs = Math.Max(a.SpikeMs, b.SpikeMs); p.SpikeEvery = a.SpikeOn && b.SpikeOn ? Math.Min(a.SpikeEvery, b.SpikeEvery) : b.SpikeOn ? b.SpikeEvery : a.SpikeEvery;
        return p.Normalize();
    }
}

class NetworkConfig
{
    public EffectProfile Inbound = new(), Outbound = new();
    public bool Enabled = true;
    public NetworkConfig Copy() => new() { Inbound = Inbound.Copy(), Outbound = Outbound.Copy(), Enabled = Enabled };
    public static NetworkConfig From(Settings s) => new() { Inbound = EffectProfile.From(s), Outbound = s.SplitDirections ? (s.Outbound ?? new()).Copy().Normalize() : EffectProfile.From(s) };
}

static class ModelJson
{
    public static readonly JsonSerializerOptions Options = new() { IncludeFields = true, WriteIndented = true, PropertyNameCaseInsensitive = true };
    public static T Clone<T>(T value) => JsonSerializer.Deserialize<T>(JsonSerializer.Serialize(value, Options), Options);
}

// Jitter is a signed variation around base one-way delay; total delay is clamped at zero.
class ImpairmentRandom
{
    readonly Random random;
    double previous;
    public ImpairmentRandom(int seed) { random = new Random(seed); }
    public double Next() => random.NextDouble();
    public double Jitter(EffectProfile p)
    {
        double u = Math.Max(1e-9, random.NextDouble());
        double x = p.Distribution switch
        {
            JitterDistribution.Normal => Math.Clamp(Math.Sqrt(-2 * Math.Log(u)) * Math.Cos(2 * Math.PI * random.NextDouble()) / 3, -1, 1),
            JitterDistribution.Pareto => Math.Clamp((Math.Pow(u, -1.0 / 2.5) - 1) / 3, 0, 1) * (random.Next(2) == 0 ? -1 : 1),
            _ => 2 * u - 1
        };
        previous = previous * p.Correlation + x * (1 - p.Correlation);
        return previous * p.Jitter;
    }
}

// Bounded ownership queue. Every rejected/expired/cleared item is returned exactly once.
class PacketSchedule<T>
{
    class Entry { public T Value; public int Bytes; public double Due, Arrived; public bool Hold, Out; public string Group; public LinkedListNode<Entry> Node; }
    readonly LinkedList<Entry> arrival = new();
    PriorityQueue<Entry, (double, long)> deadlines = new();
    long seq;
    public int Count => arrival.Count;
    public long Bytes { get; private set; }
    public int MaxPackets = 8192;
    public long MaxBytes = 32 * 1024 * 1024;
    public double MaxAgeMs = 30000;
    public QueuePolicy Policy;
    readonly Action<T, DropReason> discard;
    public PacketSchedule(Action<T, DropReason> discard) { this.discard = discard; }
    void Remove(Entry e, DropReason reason) { arrival.Remove(e.Node); e.Node = null; Bytes -= e.Bytes; discard(e.Value, reason); }
    public void Expire(double now)
    {
        while (arrival.First != null && now - arrival.First.Value.Arrived >= MaxAgeMs) Remove(arrival.First.Value, DropReason.Expired);
        if (deadlines.Count > Count * 2 + 64) Rebuild();
    }
    void Rebuild() { deadlines.Clear(); foreach (var e in arrival) deadlines.Enqueue(e, (e.Hold ? double.MaxValue : e.Due, seq++)); }
    public bool Add(T value, int bytes, double due, double now, bool hold, bool outbound, string group = null)
    {
        Expire(now);
        if (Policy == QueuePolicy.DropOldest) while (Count > 0 && (Count >= MaxPackets || Bytes + bytes > MaxBytes)) Remove(arrival.First.Value, DropReason.Overflow);
        if (bytes > MaxBytes || Count >= MaxPackets || Bytes + bytes > MaxBytes) { discard(value, DropReason.Overflow); return false; }
        var e = new Entry { Value = value, Bytes = bytes, Due = due, Arrived = now, Hold = hold, Out = outbound, Group = group };
        e.Node = arrival.AddLast(e); Bytes += bytes; deadlines.Enqueue(e, (hold ? double.MaxValue : due, seq++)); return true;
    }
    public void Release(bool outbound, double now, string group = null)
    {
        bool changed = false; foreach (var e in arrival) if (e.Out == outbound && e.Hold && e.Group == group) { e.Hold = false; e.Due = Math.Max(now, e.Due); changed = true; }
        if (changed) Rebuild();
    }
    public bool Take(double now, out T value, out double residence)
    {
        Expire(now);
        while (deadlines.TryPeek(out var e, out var p))
        {
            if (e.Node == null) { deadlines.Dequeue(); continue; }
            if (p.Item1 > now) break;
            deadlines.Dequeue(); arrival.Remove(e.Node); e.Node = null; Bytes -= e.Bytes; value = e.Value; residence = now - e.Arrived; return true;
        }
        value = default; residence = 0; return false;
    }
    public void Clear(DropReason reason) { while (arrival.First != null) Remove(arrival.First.Value, reason); deadlines.Clear(); }
    public int WaitMilliseconds(double now)
    {
        while (deadlines.TryPeek(out var stale, out _) && stale.Node == null) deadlines.Dequeue();
        double next = now + 50; if (deadlines.TryPeek(out _, out var due)) next = Math.Min(next, due.Item1);
        if (arrival.First != null) next = Math.Min(next, arrival.First.Value.Arrived + MaxAgeMs);
        return (int)Math.Clamp(Math.Ceiling(next - now), 1, 50);
    }
}
