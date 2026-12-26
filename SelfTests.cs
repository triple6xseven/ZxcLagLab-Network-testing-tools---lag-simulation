using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;

static class SelfTests
{
    public static int Run()
    {
        int count = 0; void Check(bool condition, string name) { if (!condition) throw new Exception("FAIL: " + name); count++; Console.WriteLine("PASS " + name); }
        CursorFenceTests.Run(Check);
        var fresh = new Settings();
        fresh.Seed();
        var defaults = NetworkConfig.From(fresh);
        var newRule = new TrafficRule();
        bool EffectsOff(EffectProfile profile) =>
            Builtin.OnF.All(name => !(bool)typeof(EffectProfile).GetField(name).GetValue(profile)) &&
            profile.OutageEvery == 0 && profile.OutageDuration == 0;
        Check(PacketEngineDefaultsOff() && fresh.Pings.All(server => !server.On) &&
            !newRule.Enabled && !newRule.FollowScenario &&
            EffectsOff(defaults.Inbound) && EffectsOff(defaults.Outbound) &&
            EffectsOff(newRule.Effects.Inbound) && EffectsOff(newRule.Effects.Outbound),
            "fresh settings cannot start network effects and new flow rules are disabled");
        bool PacketEngineDefaultsOff() =>
            !fresh.All && !fresh.Tcp && !fresh.Udp && !fresh.Icmp && !fresh.Loop && !fresh.Tree &&
            !fresh.ProbeFeedback && !fresh.AllowWinDivertLoad &&
            Engine.BuildFilter(fresh, out var error) == null && error == "err.proto";
        var drops = new List<(string, DropReason)>(); var q = new PacketSchedule<string>((v, r) => drops.Add((v, r))) { MaxPackets = 2, MaxBytes = 100, MaxAgeMs = 100 };
        q.Add("a", 40, 20, 0, false, false); q.Add("b", 40, 10, 0, false, false); Check(!q.Add("c", 1, 1, 0, false, false), "packet cap rejects newest"); Check(drops.Single().Item2 == DropReason.Overflow, "overflow has own reason");
        Check(q.Take(10, out var item, out _) && item == "b", "deadline ordering"); Check(q.Bytes == 40 && q.Count == 1, "ownership byte accounting"); q.Expire(100); Check(q.Count == 0 && q.Bytes == 0 && drops.Last().Item2 == DropReason.Expired, "expired packets freed");
        q.Policy = QueuePolicy.DropOldest; q.Add("a", 70, 10, 200, false, false); q.Add("b", 70, 20, 200, false, false); Check(q.Count == 1 && q.Bytes == 70 && drops.Last().Item1 == "a", "drop oldest enforces byte cap"); q.Clear(DropReason.Stop); Check(drops.Last().Item2 == DropReason.Stop, "stop has own reason");
        q.Add("freeze", 20, 300, 300, true, false); Check(!q.Take(350, out _, out _), "freeze holds packets"); q.Release(true, 350); Check(!q.Take(350, out _, out _), "outbound release cannot release inbound"); q.Release(false, 350); Check(q.Take(350, out item, out var age) && item == "freeze" && age == 50, "unfreeze releases owned packets");
        q.Add("infinite", 10, 400, 400, true, false); q.Expire(500); Check(q.Count == 0, "infinite freeze remains memory bounded by age");
        q.Add("idle", 10, 1050, 1000, false, false); Check(q.WaitMilliseconds(1040) == 10, "sender sleeps to next deadline"); q.Clear(DropReason.Stop);
        var freeze = new FreezeWindow(); var frozen = new EffectProfile { FreezeOn = true, FreezeMs = 2000 }; freeze.Update(frozen, 10000); Check(freeze.Holding(11999) && freeze.Deadline == 12000, "late Freeze starts at activation, not engine start"); Check(freeze.Update(frozen, 12000) && !freeze.Holding(12000), "finite Freeze releases at deadline"); freeze.Update(frozen, 14000); Check(!freeze.Holding(14000), "expired Freeze does not restart every tick"); frozen.FreezeToken = "next-step"; freeze.Update(frozen, 15000); Check(freeze.Deadline == 17000, "new scenario step resets Freeze clock"); frozen.FreezeOn = false; Check(freeze.Update(frozen, 15100) && !freeze.Holding(15100), "disabling Freeze releases held queue");
        var jitter = new EffectProfile { Jitter = 40, Correlation = 0 }; var a = new ImpairmentRandom(42); var b = new ImpairmentRandom(42); var samples = Enumerable.Range(0, 1000).Select(_ => a.Jitter(jitter)).ToArray(); Check(samples.SequenceEqual(Enumerable.Range(0, 1000).Select(_ => b.Jitter(jitter))), "seed repeats RNG sequence"); Check(samples.All(x => x >= -40 && x <= 40) && Math.Abs(samples.Average()) < 3, "uniform jitter bounded and centered");
        foreach (var dist in Enum.GetValues<JitterDistribution>()) { jitter.Distribution = dist; Check(Enumerable.Range(0, 1000).All(_ => double.IsFinite(a.Jitter(jitter))), dist + " samples are finite"); }
        Check(ProbeStatistics.Jitter(new[] { 10.0, 20, 15 }) == 7.5, "measured RTT jitter definition"); Check(ProbeStatistics.Jitter(new[] { 10.0, -1, 20 }) == 0, "loss breaks jitter pair"); Check(ProbeStatistics.Percentile(new[] { 10.0, 20, 30, -1 }, 0.95) == 30, "percentile excludes failed probes");
        var plan = new Scenario { Clips = new() { new() { Start = 2, Duration = 4, RampIn = 2, Effects = new() { Inbound = new() { DelayOn = true, Delay = 100 }, Outbound = new() { DelayOn = true, Delay = 200 } } } } }; plan.Validate(); Check(!plan.Evaluate(1, new()).Inbound.DelayOn, "timeline gap is clean"); Check(plan.Evaluate(3, new()).Inbound.Delay == 50, "ramp interpolation"); Check(plan.Evaluate(4, new()).Outbound.Delay == 200, "directions are independent");
        var extra = new ScenarioClip { Start = 2, Duration = 4, Priority = 1, Blend = BlendMode.Add, Effects = new() { Inbound = new() { DelayOn = true, Delay = 40 } } }; plan.Clips.Add(extra); Check(plan.Evaluate(4, new()).Inbound.Delay == 140, "overlap add sums latency"); extra.Blend = BlendMode.Replace; Check(plan.Evaluate(4, new()).Inbound.Delay == 40, "overlap replacement honors priority");
        var additive = EffectProfile.Add(new(), new() { ReOn = true, Re = 25, ReMs = 80, OutageEvery = 10, OutageDuration = 2 });
        Check(additive.ReOn && additive.Re == 25 && additive.ReMs == 80 && additive.OutageEvery == 10 && additive.OutageDuration == 2,
            "additive profile preserves the entire selected reorder/outage settings");
        var laterOutage = EffectProfile.Add(additive, new() { OutageEvery = 20, OutageDuration = 3 });
        Check(laterOutage.OutageEvery == 20 && laterOutage.OutageDuration == 3, "later active outage replaces the prior schedule as a unit");
        var overlapping = new Scenario { Clips = Enumerable.Range(0, 10000).Select(i => new ScenarioClip { Start = 0, Duration = 2, Priority = i, Effects = new() { Inbound = new() { DelayOn = true, Delay = i % 100 } } }).ToList() };
        overlapping.Validate();
        Check(overlapping.EvaluateAtLength(0.5, overlapping.Length).Inbound.Delay == 99, "10,000 overlapping clips retain deterministic ordering without repeated length scans");
        var replay = new[] { new ProbeSample { Time = 2, Rtt = 20 }, new ProbeSample { Time = 1, Rtt = 180 } }.OrderBy(p => p.Time).ToArray();
        Check(ScenarioRunner.LatestMeasurement(replay, 0.5) == null && ScenarioRunner.LatestMeasurement(replay, 2.5).Rtt == 20, "replay selects latest timestamp independent of input order");
        Check(new RunTarget().Probe == "", "probe host explicitly opt-in");
        var saved = ModelJson.Clone(plan); plan.Clips[0].Effects.Inbound.Delay = 999; Check(saved.Clips[0].Effects.Inbound.Delay == 100, "snapshots do not track later edits"); Check(saved.Evaluate(4, new()).Inbound.Delay == 40, "JSON roundtrip retains timeline");
        Check(saved.Evaluate(4, new()).Inbound.FreezeToken != saved.Evaluate(4 + saved.Length, new()).Inbound.FreezeToken, "whole-scenario repeats rearm Freeze");
        var rule = new AdaptiveRule { Enter = 100, Exit = 70, EnterSeconds = 2, ExitSeconds = 2, Cooldown = 1 }; var state = new RuleState(); Check(!state.Update(rule, new() { Rtt = 110 }, 0) && !state.Update(rule, new() { Rtt = 110 }, 1), "rule dwell before entry"); Check(state.Update(rule, new() { Rtt = 110 }, 2) && state.Active, "rule enters after dwell"); Check(!state.Update(rule, new() { Rtt = 80 }, 3) && state.Active, "hysteresis holds between thresholds"); state.Update(rule, new() { Rtt = 60 }, 4); Check(state.Update(rule, new() { Rtt = 60 }, 6) && !state.Active, "rule exits after recovery dwell");
        var evidenceState = new RuleState();
        var only = new ProbeSample { Time = 0, Rtt = 110 };
        Check(!evidenceState.Observe(rule, only, 0) && !evidenceState.Observe(rule, only, 2.5) && !evidenceState.Active,
            "repeating one measurement cannot manufacture two seconds of dwell");
        Check(!evidenceState.Observe(rule, new() { Time = 1, Rtt = 110 }, 2.6) &&
            evidenceState.Observe(rule, new() { Time = 2, Rtt = 110 }, 2.7) && evidenceState.Active,
            "independent fresh measurements establish dwell");
        Check(evidenceState.Observe(rule, null, 6) && !evidenceState.Active &&
            !evidenceState.Observe(rule, new() { Time = 7, Rtt = 110 }, 7),
            "missing evidence releases an active rule and resets future dwell");
        var skipped = new RuleState();
        skipped.Observe(rule, new() { Time = 0, Rtt = 110 }, 0);
        Check(!skipped.Observe(rule, new() { Time = 5, Rtt = 110 }, 5) && !skipped.Active,
            "gap between observations cannot establish continuity");
        bool invalid = false; try { new Scenario { Clips = new() { new() { Duration = double.NaN } } }.Validate(); } catch (ArgumentException) { invalid = true; }
        Check(invalid, "nonfinite times rejected");
        var longPlan = new Scenario(); for (int i = 0; i < 10000; i++) longPlan.Clips.Add(new() { Start = i, Duration = 1 }); longPlan.Validate(); Check(longPlan.Length == 10000, "10,000 clip scenario supported");
        var normalized = new EffectProfile { Delay = double.NaN, Jitter = double.PositiveInfinity }.Normalize(); Check(double.IsFinite(normalized.Delay) && double.IsFinite(normalized.Jitter), "invalid effect values sanitized");
        double pos = 0, velocity = 0; bool monotonic = true; for (int i = 0; i < 240; i++) { var next = Motion.Advance(pos, velocity, 1000, 1.0 / 120, 340); monotonic &= next.position >= pos && next.position <= 1000; pos = next.position; velocity = next.velocity; }
        Check(monotonic && Math.Abs(pos - 1000) < 0.01, "smooth scrolling settles without overshoot");
        var at60 = Motion.Advance(0, 0, 1000, 1.0 / 60, 340); var first120 = Motion.Advance(0, 0, 1000, 1.0 / 120, 340); var at120 = Motion.Advance(first120.position, first120.velocity, 1000, 1.0 / 120, 340); Check(Math.Abs(at60.position - at120.position) < 1e-8, "scroll integration independent of frame rate");
        double chartTime = 0; var chart = new Spark { Clock = () => chartTime, WindowSec = 2, Smooth = false, Height = 40, Width = 200, Margin = new System.Windows.Thickness(0) };
        chart.Measure(new System.Windows.Size(200, 40)); chart.Arrange(new System.Windows.Rect(0, 0, 200, 40));
        for (int i = 0; i <= 4; i++) { chartTime = i * 500; chart.Push(0); }
        chart.Smooth = true; bool continuous = true;
        foreach (double phase in new[] { 2010.0, 2200, 2490 }) { chartTime = phase; chart.InvalidateVisual(); chart.UpdateLayout(); var bitmap = new System.Windows.Media.Imaging.RenderTargetBitmap(200, 40, 96, 96, System.Windows.Media.PixelFormats.Pbgra32); bitmap.Render(chart); var pixel = new byte[4]; bitmap.CopyPixels(new System.Windows.Int32Rect(15, 36, 1, 1), pixel, 4, 0); continuous &= pixel[2] > pixel[1] * 1.3; }
        Check(continuous, "chart line remains at left boundary as old samples expire");
        int firstFrames = 0, nextFrames = 0;
        Ticker.Add(_ => { firstFrames++; Ticker.Add(_ => { nextFrames++; return false; }); Ticker.AdvanceFrame(); return false; });
        Ticker.AdvanceFrame(); Check(firstFrames == 1 && nextFrames == 0, "nested resize rendering cannot reenter the animation list");
        Ticker.AdvanceFrame(); Check(nextFrames == 1, "animations registered during a frame start next frame");
        Console.WriteLine($"{count} checks passed; no driver loaded."); return 0;
    }
}
