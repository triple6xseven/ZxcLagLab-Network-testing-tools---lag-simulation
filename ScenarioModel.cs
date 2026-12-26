using System;
using System.Collections.Generic;
using System.Linq;

class ScenarioClip
{
    public string Id = Guid.NewGuid().ToString("N"), Name = "Step", PresetId = "";
    public double Start, Duration = 5, RampIn, RampOut;
    public int Repeat = 1, Priority;
    public bool LinkedPreset;
    public BlendMode Blend;
    public NetworkConfig Effects = new();
    public double End => Start + Duration * Repeat;
    public override string ToString() => $"{Start:0.###}–{End:0.###} s · {Name} · ×{Repeat} · {Blend}";
}
class ScenarioMarker { public double Time; public string Text = ""; }
class Scenario
{
    public int SchemaVersion = 1;
    public string Id = Guid.NewGuid().ToString("N"), Name = "Scenario", Description = "", Tags = "";
    public List<ScenarioClip> Clips = new();
    public List<ScenarioMarker> Markers = new();
    public List<AdaptiveRule> Rules = new();
    public List<ProbeSample> Measurements = new();
    public bool ReplayMeasurements;
    public int Loops = 1, Seed = 12345;
    public StopBehavior Stop = StopBehavior.Restore;
    public double Length => Clips.Count == 0 ? 0 : Clips.Max(c => c.End);
    public void Validate()
    {
        if (SchemaVersion != 1) throw new ArgumentException("Unsupported scenario schema");
        Clips ??= new(); Markers ??= new(); Rules ??= new(); Measurements ??= new();
        if (Loops < 0 || Loops > 1000000) throw new ArgumentException("Invalid loop count");
        if (Clips.Select(c => c?.Id).Distinct().Count() != Clips.Count) throw new ArgumentException("Duplicate clip IDs");
        if (Rules.Select(r => r?.Id).Distinct().Count() != Rules.Count) throw new ArgumentException("Duplicate rule IDs");
        foreach (var c in Clips)
        {
            if (c == null || !double.IsFinite(c.Start) || !double.IsFinite(c.Duration) || c.Start < 0 || c.Duration < 0.01 || c.Duration > 86400 || c.Repeat < 1 || c.Repeat > 1000000 || !double.IsFinite(c.End)) throw new ArgumentException("Invalid clip time or repeats");
            if (!double.IsFinite(c.RampIn) || !double.IsFinite(c.RampOut) || c.RampIn < 0 || c.RampOut < 0 || c.RampIn + c.RampOut > c.Duration) throw new ArgumentException("Ramps must fit within clip duration");
            if (!Enum.IsDefined(c.Blend)) throw new ArgumentException("Invalid overlap mode");
            c.Effects ??= new(); c.Effects.Inbound ??= new(); c.Effects.Outbound ??= new(); c.Effects.Inbound.Normalize(); c.Effects.Outbound.Normalize();
        }
        foreach (var m in Markers) if (m == null || !double.IsFinite(m.Time) || m.Time < 0) throw new ArgumentException("Invalid marker");
        foreach (var r in Rules) { if (r == null) throw new ArgumentException("Null adaptive rule"); r.Validate(); }
        foreach (var p in Measurements) if (p == null || !double.IsFinite(p.Time) || p.Time < 0 || !double.IsFinite(p.Rtt) || p.Rtt < -1 || !double.IsFinite(p.Jitter) || p.Jitter < 0 || !double.IsFinite(p.Loss) || p.Loss < 0 || p.Loss > 100) throw new ArgumentException("Invalid measurement");
        if (!Enum.IsDefined(Stop)) throw new ArgumentException("Invalid stop behavior");
    }
    public NetworkConfig Evaluate(double elapsed, NetworkConfig baseline)
    {
        double length = Length;
        return EvaluateAtLength(elapsed, length);
    }
    // Called with a frozen validated run snapshot; length computed once.
    internal NetworkConfig EvaluateAtLength(double elapsed, double length)
    {
        double t = length > 0 ? elapsed % length : 0;
        long loop = length > 0 ? (long)Math.Floor(elapsed / length) : 0;
        // Gaps are clean. The baseline is restored by the runner, not sampled per clip.
        var result = new NetworkConfig();
        foreach (var c in Clips.Where(c => t >= c.Start && t < c.End).OrderBy(c => c.Priority).ThenBy(c => c.Start))
        {
            double local = (t - c.Start) % c.Duration;
            var value = c.Effects.Copy();
            double weight = c.RampIn > 0 && local < c.RampIn ? local / c.RampIn : c.RampOut > 0 && local > c.Duration - c.RampOut ? (c.Duration - local) / c.RampOut : 1;
            if (weight < 1) { value.Inbound = EffectProfile.Lerp(new(), value.Inbound, weight); value.Outbound = EffectProfile.Lerp(new(), value.Outbound, weight); }
            value.Inbound.FreezeToken = c.Id + ":" + loop + ":" + (int)((t - c.Start) / c.Duration); value.Outbound.FreezeToken = value.Inbound.FreezeToken;
            if (c.Blend == BlendMode.Add) { if (!value.Enabled) continue; if (!result.Enabled) result = new NetworkConfig(); result.Inbound = EffectProfile.Add(result.Inbound, value.Inbound); result.Outbound = EffectProfile.Add(result.Outbound, value.Outbound); result.Enabled = result.Enabled || value.Enabled; } else result = value;
        }
        return result;
    }
}
class ScenarioLibrary
{
    public List<Scenario> Items = new();
    public string SelectedId = "";
    public Scenario Draft;
    public void Validate() { Items ??= new(); Items = Items.Where(x => x != null).ToList(); foreach (var s in Items.ToArray()) { try { s.Validate(); } catch (ArgumentException) { Items.Remove(s); } } try { Draft?.Validate(); } catch (ArgumentException) { Draft = null; } }
    public static Scenario Example(string name, double delay, double jitter, double loss, double kbps = 0)
    {
        EffectProfile p = new() { DelayOn = true, Delay = delay, Jitter = jitter, LossOn = loss > 0, Loss = loss, Burst = 60, BwOn = kbps > 0, Kbps = kbps > 0 ? kbps : 256, Distribution = JitterDistribution.Normal };
        return new() { Name = name, Tags = "network, QA", Clips = new() { new() { Name = "Baseline", Duration = 5 }, new() { Name = "Degrade", Start = 5, Duration = 20, RampIn = 5, RampOut = 5, Effects = new() { Inbound = p.Copy(), Outbound = p.Copy() } }, new() { Name = "Recovery", Start = 25, Duration = 5 } } };
    }
}
class ProbeSample { public double Time, RequestTime, Rtt, Jitter, Loss; public string Host = ""; public bool Feedback; }
enum RuleMetric { Rtt, Jitter, Loss }
class AdaptiveRule
{
    public string Id = Guid.NewGuid().ToString("N"), Name = "Adaptive rule";
    public RuleMetric Metric;
    public double Enter = 100, Exit = 70, EnterSeconds = 5, ExitSeconds = 10, Cooldown = 5;
    public int Priority;
    public NetworkConfig Effects = new();
    public void Validate()
    {
        if (!Enum.IsDefined(Metric) || !double.IsFinite(Enter) || !double.IsFinite(Exit) || Enter <= Exit || Exit < 0 || !double.IsFinite(EnterSeconds) || !double.IsFinite(ExitSeconds) || !double.IsFinite(Cooldown) || EnterSeconds < 0 || ExitSeconds < 0 || Cooldown < 0) throw new ArgumentException("Adaptive rule requires enter > exit >= 0 and nonnegative durations");
        Effects ??= new(); Effects.Inbound ??= new(); Effects.Outbound ??= new(); Effects.Inbound.Normalize(); Effects.Outbound.Normalize();
    }
}
class RuleState
{
    public bool Active;
    double since = -1, lastChange = double.NegativeInfinity;
    ProbeSample lastEvidence;
    // A render/control tick is not a new network measurement. Dwell is
    // established by fresh observations, not by repeating the same sample.
    public bool Observe(AdaptiveRule rule, ProbeSample sample, double now)
    {
        if (sample == null || now - sample.Time > 3 || sample.Time > now || (sample.Rtt < 0 && rule.Metric != RuleMetric.Loss))
        {
            bool changed = Active;
            Active = false; since = -1; lastEvidence = null;
            if (changed) lastChange = now;
            return changed;
        }
        if (ReferenceEquals(lastEvidence, sample)) return false;
        // A missing interval breaks continuity even if the runner was paused
        // or did not receive an intermediate tick during the gap.
        if (lastEvidence != null && sample.Time - lastEvidence.Time > 3)
        {
            bool changed = Active;
            Active = false; since = -1;
            if (changed) lastChange = sample.Time;
            lastEvidence = sample;
            return Update(rule, sample, sample.Time) || changed;
        }
        lastEvidence = sample;
        return Update(rule, sample, sample.Time);
    }
    public bool Update(AdaptiveRule r, ProbeSample sample, double time)
    {
        double value = r.Metric == RuleMetric.Rtt ? sample.Rtt : r.Metric == RuleMetric.Jitter ? sample.Jitter : sample.Loss;
        if (sample.Rtt < 0 && r.Metric != RuleMetric.Loss) { since = -1; return false; }
        bool condition = Active ? value <= r.Exit : value >= r.Enter;
        if (!condition) { since = -1; return false; }
        if (since < 0) since = time;
        if (time - since >= (Active ? r.ExitSeconds : r.EnterSeconds) && time - lastChange >= r.Cooldown) { Active = !Active; lastChange = time; since = -1; return true; }
        return false;
    }
}
static class ProbeStatistics
{
    public static double Percentile(IEnumerable<double> data, double percentile) { var a = data.Where(v => double.IsFinite(v) && v >= 0).OrderBy(v => v).ToArray(); return a.Length == 0 ? 0 : a[Math.Clamp((int)Math.Ceiling(a.Length * percentile) - 1, 0, a.Length - 1)]; }
    public static double Jitter(IEnumerable<double> rtts) { double prev = -1, sum = 0; int n = 0; foreach (double rtt in rtts) { if (rtt < 0) { prev = -1; continue; } if (prev >= 0) { sum += Math.Abs(rtt - prev); n++; } prev = rtt; } return n == 0 ? 0 : sum / n; }
}
