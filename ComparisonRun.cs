using System;
using System.IO;
using System.Linq;
using System.Text.Json;

record ArchivedPacket(long Id, DateTime Time, bool Outbound, byte[] Data)
{
    public static ArchivedPacket From(PacketSample p) => new(p.Id, p.Time, p.Address.Out, p.Data);
    public PacketSample Restore() => PacketCodec.TryParse(Data, out var header)
        ? new(Id, Time, Data, new Addr { Flags = Outbound ? 0x20000u : 0u }, header, header.Flow(Outbound))
        : null;
}

sealed record ComparisonRun(ScenarioHistoryEntry Summary, RunReport Report, ArchivedPacket[] Packets,
    EffectMark[] Marks, FlowKey Flow, RatePoint[] Rates, long Unavailable)
{
    public PacketSample[] Around(DateTime time) => Packets
        .Where(p => Math.Abs((p.Time - time).TotalSeconds) <= 2)
        .Select(p => p.Restore()).OfType<PacketSample>().ToArray();

    public static string[] Differences(ComparisonRun first, ComparisonRun second)
    {
        string Json(object value) => JsonSerializer.Serialize(value, ModelJson.Options);
        var a = first.Report;
        var b = second.Report;
        return new[] {
            Different("target", a.TargetConfig, b.TargetConfig),
            Different("scenario", new { a.Scenario.Id, a.Scenario.Name }, new { b.Scenario.Id, b.Scenario.Name }),
            Different("phases", a.Scenario.Clips, b.Scenario.Clips),
            Different("rules", a.Scenario.Rules, b.Scenario.Rules),
            Different("execution", new { a.Scenario.Loops, a.Scenario.Stop, a.Scenario.ReplayMeasurements, a.Seed },
                new { b.Scenario.Loops, b.Scenario.Stop, b.Scenario.ReplayMeasurements, b.Seed }),
            Different("probes", new { a.ProbeHost, a.Feedback, a.Scenario.Measurements },
                new { b.ProbeHost, b.Feedback, b.Scenario.Measurements })
        }.OfType<string>().ToArray();

        string Different(string label, object left, object right) => Json(left) == Json(right) ? null : label;
    }
}

partial class Win
{
    long comparisonCaptureStart;
    string ComparisonDirectory => Path.Combine(Settings.Dir_, "run-comparisons");
    string ComparisonPath(DateTime started) => Path.Combine(ComparisonDirectory, started.Ticks + ".json");

    void ArchiveComparison(ScenarioHistoryEntry summary)
    {
        var report = runner.Report;
        if (report?.StartedUtc != summary.StartedUtc) return;
        try
        {
            var packets = traffic.Packets().Where(p => p.Time >= report.StartedUtc && p.Time <= report.FinishedUtc).ToArray();
            var flow = packets.Select(p => p.Flow).OfType<FlowKey>().FirstOrDefault();
            if (flow != null && packets.Any(p => p.Flow != null && !CaptureTimeline.Matches(flow, p.Flow))) flow = null;
            var rates = flow != null && traffic.TryHistory(flow, out var points)
                ? points.Where(p => p.Time >= report.StartedUtc && p.Time <= report.FinishedUtc).ToArray()
                : Array.Empty<RatePoint>();
            var marks = CaptureEffectMarks().Where(m => m.Time >= report.StartedUtc && m.Time <= report.FinishedUtc).ToArray();
            long observed = Math.Max(summary.Captured, System.Threading.Interlocked.Read(ref traffic.CapturePackets) - comparisonCaptureStart);
            var saved = packets.TakeLast(128).Select(ArchivedPacket.From).ToArray();
            var archive = new ComparisonRun(summary, report, saved, marks, flow, rates, Math.Max(0, observed - saved.Length));
            Directory.CreateDirectory(ComparisonDirectory);
            var path = ComparisonPath(summary.StartedUtc);
            using (var file = File.Create(path + ".tmp"))
                JsonSerializer.Serialize(file, archive, new JsonSerializerOptions(ModelJson.Options) { WriteIndented = false });
            File.Move(path + ".tmp", path, true);
            foreach (var file in Directory.EnumerateFiles(ComparisonDirectory, "*.json")
                .Where(p => long.TryParse(Path.GetFileNameWithoutExtension(p), out _))
                .OrderByDescending(p => Path.GetFileNameWithoutExtension(p), StringComparer.Ordinal).Skip(12))
                File.Delete(file);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            Log.E("Comparison archive: " + ex.Message);
        }
    }

    ComparisonRun LoadComparison(ScenarioHistoryEntry summary)
    {
        try
        {
            return File.Exists(ComparisonPath(summary.StartedUtc))
                ? ReadArchive(ComparisonPath(summary.StartedUtc)) : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            Log.E("Comparison archive: " + ex.Message);
            return null;
        }
    }
    static ComparisonRun ReadArchive(string path)
    {
        using var file = File.OpenRead(path);
        return JsonSerializer.Deserialize<ComparisonRun>(file, ModelJson.Options);
    }
}
