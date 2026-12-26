using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

record EffectMark(DateTime Time, bool Enabled);
record CaptureTimelineItem(DateTime Time, PacketSample Packet, EffectMark Mark, bool Repeated, double? GapMs, bool TowardRemote);

static class CaptureTimeline
{
    public static bool Matches(FlowKey flow, FlowKey candidate) =>
        candidate != null && (flow == candidate || flow.Reverse == candidate);

    public static CaptureTimelineItem[] Build(IEnumerable<PacketSample> packets, IEnumerable<EffectMark> marks, FlowKey flow)
    {
        var items = new List<CaptureTimelineItem>();
        var seen = new HashSet<(bool Direction, uint Sequence, int Length, int Control)>();
        DateTime? last = null;
        foreach (var packet in packets.OrderBy(p => p.Time).ThenBy(p => p.Id))
        {
            var header = packet.Header;
            bool towardsRemote = flow != null && header.Source == flow.LocalAddress && header.SourcePort == flow.LocalPort;
            int bytes = header.Length - header.PayloadOffset;
            int control = header.Flags & 3;
            bool repeated = flow?.Protocol == 6 && (bytes > 0 || control != 0) &&
                !seen.Add((towardsRemote, header.Sequence, bytes, control));
            items.Add(new(packet.Time, packet, null, repeated, (packet.Time - last)?.TotalMilliseconds, towardsRemote));
            last = packet.Time;
        }
        items.AddRange(marks.Select(mark => new CaptureTimelineItem(mark.Time, null, mark, false, null, false)));
        return items.OrderBy(i => i.Time).ToArray();
    }
}

static class PcapNg
{
    public static void Write(Stream destination, IEnumerable<PacketSample> packets)
    {
        using var writer = new BinaryWriter(destination, System.Text.Encoding.UTF8, leaveOpen: true);
        writer.Write(0x0A0D0D0Au);
        writer.Write(28u);
        writer.Write(0x1A2B3C4Du);
        writer.Write((ushort)1);
        writer.Write((ushort)0);
        writer.Write(-1L);
        writer.Write(28u);

        writer.Write(1u);
        writer.Write(20u);
        writer.Write((ushort)101); // LINKTYPE_RAW: IP header first.
        writer.Write((ushort)0);
        writer.Write(65535u);
        writer.Write(20u);

        foreach (var packet in packets.OrderBy(p => p.Time).ThenBy(p => p.Id))
        {
            int size = packet.Data.Length;
            int padding = (4 - size % 4) % 4;
            uint blockSize = (uint)(32 + size + padding);
            ulong timestamp = (ulong)((packet.Time.ToUniversalTime() - DateTime.UnixEpoch).Ticks / 10);
            writer.Write(6u);
            writer.Write(blockSize);
            writer.Write(0u);
            writer.Write((uint)(timestamp >> 32));
            writer.Write((uint)timestamp);
            writer.Write((uint)size);
            writer.Write((uint)size);
            writer.Write(packet.Data);
            for (int i = 0; i < padding; i++) writer.Write((byte)0);
            writer.Write(blockSize);
        }
    }
}
