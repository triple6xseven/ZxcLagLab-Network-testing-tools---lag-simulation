using System;
using System.Text.Json;

// Records committed global effect settings as scenario steps. No packet data,
// per-flow profiles or measurement samples are read by this recorder.
sealed class EffectTimelineRecorder
{
    const double MinStepSeconds = .01;
    const double MaxStepSeconds = 86400;
    readonly Scenario draft;
    string lastSignature;

    public int Count => draft.Clips.Count;

    public EffectTimelineRecorder(string name, int seed, string description)
    {
        draft = new Scenario { Name = name, Seed = seed, Description = description };
    }

    public void Capture(NetworkConfig settings, bool effectsOn, double elapsed, string stepName)
    {
        var state = settings.Copy();
        state.Enabled = effectsOn;
        string signature = JsonSerializer.Serialize(state, ModelJson.Options);
        if (signature == lastSignature) return;

        if (draft.Clips.Count != 0)
        {
            var previous = draft.Clips[^1];
            if (elapsed - previous.Start < MinStepSeconds)
            {
                previous.Effects = state;
                previous.Name = stepName;
                lastSignature = signature;
                return;
            }
            ExtendLastStep(elapsed);
        }
        else elapsed = 0;

        draft.Clips.Add(new ScenarioClip { Name = stepName, Start = elapsed, Duration = MinStepSeconds, Effects = state });
        lastSignature = signature;
    }

    public Scenario Finish(double elapsed)
    {
        if (draft.Clips.Count != 0) ExtendLastStep(elapsed);
        return draft;
    }

    void ExtendLastStep(double end)
    {
        var last = draft.Clips[^1];
        while (end - last.Start > MaxStepSeconds)
        {
            last.Duration = MaxStepSeconds;
            last = new ScenarioClip { Name = last.Name, Start = last.End, Duration = MinStepSeconds, Effects = last.Effects.Copy() };
            draft.Clips.Add(last);
        }
        last.Duration = Math.Max(MinStepSeconds, end - last.Start);
    }
}
