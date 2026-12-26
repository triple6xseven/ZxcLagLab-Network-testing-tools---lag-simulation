using System;
using System.Buffers.Binary;
using System.Net;
using System.Text;
using System.Text.Json.Serialization;

record FlowKey(byte Protocol, string LocalAddress, int LocalPort, string RemoteAddress, int RemotePort)
{
    [JsonIgnore] public bool Loopback => RemotePort>0&&IPAddress.IsLoopback(IPAddress.Parse(LocalAddress))&&IPAddress.IsLoopback(IPAddress.Parse(RemoteAddress));
    [JsonIgnore] public FlowKey Reverse => new(Protocol,RemoteAddress,RemotePort,LocalAddress,LocalPort);
    public bool Matches(FlowKey key)=>this==key||(Loopback&&Reverse==key);
    public override string ToString() => $"{(Protocol == 6 ? "TCP" : "UDP")} {LocalAddress}:{LocalPort} ↔ {RemoteAddress}:{RemotePort}";
    [JsonIgnore] public string Filter => $"{(Protocol == 6 ? "tcp" : "udp")} and (({Family}.SrcAddr == {LocalAddress} and {Family}.DstAddr == {RemoteAddress} and {Transport}.SrcPort == {LocalPort} and {Transport}.DstPort == {RemotePort}) or ({Family}.DstAddr == {LocalAddress} and {Family}.SrcAddr == {RemoteAddress} and {Transport}.DstPort == {LocalPort} and {Transport}.SrcPort == {RemotePort}))";
    string Family => IPAddress.Parse(LocalAddress).AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork ? "ip" : "ipv6";
    string Transport => Protocol == 6 ? "tcp" : "udp";
}
record ParsedPacket(int Version, byte Protocol, string Source, int SourcePort, string Destination, int DestinationPort, int TransportOffset, int PayloadOffset, int Length, uint Sequence, uint Ack, byte Flags, byte HopLimit)
{
    public FlowKey Flow(bool outbound) => Protocol is not (6 or 17) ? null :
        outbound ? new(Protocol, Source, SourcePort, Destination, DestinationPort) : new(Protocol, Destination, DestinationPort, Source, SourcePort);
}
static class PacketCodec
{
    public static bool TryParse(ReadOnlySpan<byte> bytes, out ParsedPacket packet)
    {
        packet = null; if (bytes.Length < 20) return false;
        int version = bytes[0] >> 4, offset, length; byte proto, hop; string src, dst;
        if (version == 4) {
            offset = (bytes[0] & 15) * 4; length = BinaryPrimitives.ReadUInt16BigEndian(bytes[2..]);
            if (offset < 20 || length > bytes.Length || length < offset || (BinaryPrimitives.ReadUInt16BigEndian(bytes[6..]) & 0x3fff) != 0) return false;
            proto = bytes[9]; hop = bytes[8]; src = new IPAddress(bytes.Slice(12, 4)).ToString(); dst = new IPAddress(bytes.Slice(16, 4)).ToString();
        } else if (version == 6 && bytes.Length >= 40) {
            length = 40 + BinaryPrimitives.ReadUInt16BigEndian(bytes[4..]); if (length > bytes.Length || length == 40) return false;
            proto = bytes[6]; hop = bytes[7]; offset = 40; src = new IPAddress(bytes.Slice(8, 16)).ToString(); dst = new IPAddress(bytes.Slice(24, 16)).ToString();
            int headers = 0;
            while (proto is 0 or 43 or 60 or 51) {
                if (++headers > 12 || offset + 2 > length) return false;
                int size = proto == 51 ? (bytes[offset + 1] + 2) * 4 : (bytes[offset + 1] + 1) * 8;
                proto = bytes[offset]; offset += size; if (offset > length) return false;
            }
            // Fragments, ESP and unsupported extension chains are not guessed.
        } else return false;
        if ((version == 4 && proto == 1) || (version == 6 && proto == 58))
        {
            if (offset + 8 > length) return false;
            packet = new(version, proto, src, 0, dst, 0, offset, offset + 8, length, 0, 0, 0, hop);
            return true;
        }
        if (proto is not (6 or 17) || offset + (proto == 6 ? 20 : 8) > length) return false;
        int payload = offset + (proto == 6 ? (bytes[offset + 12] >> 4) * 4 : 8);
        if (payload > length || (proto == 6 && payload < offset + 20)) return false;
        if (proto == 17 && BinaryPrimitives.ReadUInt16BigEndian(bytes[(offset + 4)..]) != length - offset) return false;
        packet = new(version, proto, src, BinaryPrimitives.ReadUInt16BigEndian(bytes[offset..]), dst, BinaryPrimitives.ReadUInt16BigEndian(bytes[(offset + 2)..]), offset, payload, length,
            proto == 6 ? BinaryPrimitives.ReadUInt32BigEndian(bytes[(offset + 4)..]) : 0, proto == 6 ? BinaryPrimitives.ReadUInt32BigEndian(bytes[(offset + 8)..]) : 0, proto == 6 ? bytes[offset + 13] : (byte)0, hop);
        return true;
    }
    public static byte[] EditUdp(byte[] original, int sourcePort, int destinationPort, int hopLimit, byte[] payload)
    {
        if (!TryParse(original, out var p) || p.Protocol != 17) throw new ArgumentException("Editing supports complete, unfragmented UDP packets only.");
        if(original.Length!=p.Length)throw new ArgumentException("Trailing bytes outside the IP packet are not editable.");
        if (sourcePort is < 1 or > 65535 || destinationPort is < 1 or > 65535 || hopLimit is < 1 or > 255) throw new ArgumentException("Invalid port or TTL/hop limit.");
        if (payload.Length != p.Length - p.PayloadOffset) throw new ArgumentException("Raw editing preserves UDP payload length. Use the local proxy for variable-length TCP data.");
        byte[] edited = (byte[])original.Clone(); var span = edited.AsSpan();
        BinaryPrimitives.WriteUInt16BigEndian(span[p.TransportOffset..], (ushort)sourcePort); BinaryPrimitives.WriteUInt16BigEndian(span[(p.TransportOffset + 2)..], (ushort)destinationPort);
        span[p.Version == 4 ? 8 : 7] = (byte)hopLimit; payload.CopyTo(span[p.PayloadOffset..]); Recalculate(span, p);
        return edited;
    }
    public static bool CanEditTcp(ParsedPacket packet, int capturedLength) =>
        packet.Protocol == 6 && packet.Length == capturedLength &&
        packet.TransportOffset == (packet.Version == 4 ? 20 : 40);

    public static byte[] EditTcpCopy(byte[] original, ushort sourcePort, ushort destinationPort,
        byte hopLimit, uint sequence, uint acknowledgment, byte flags, ushort window, byte[] payload)
    {
        if (!TryParse(original, out var packet) || !CanEditTcp(packet, original.Length))
            throw new ArgumentException("TCP drafts require a complete IP packet without IP options or extension headers.");
        if (payload.Length != packet.Length - packet.PayloadOffset)
            throw new ArgumentException("TCP draft data must keep its original length.");

        var edited = (byte[])original.Clone();
        var tcp = edited.AsSpan(packet.TransportOffset);
        BinaryPrimitives.WriteUInt16BigEndian(tcp, sourcePort);
        BinaryPrimitives.WriteUInt16BigEndian(tcp[2..], destinationPort);
        BinaryPrimitives.WriteUInt32BigEndian(tcp[4..], sequence);
        BinaryPrimitives.WriteUInt32BigEndian(tcp[8..], acknowledgment);
        tcp[13] = flags;
        BinaryPrimitives.WriteUInt16BigEndian(tcp[14..], window);
        edited[packet.Version == 4 ? 8 : 7] = hopLimit;
        payload.CopyTo(edited.AsSpan(packet.PayloadOffset));
        Recalculate(edited, packet);
        return edited;
    }

    public static void Recalculate(Span<byte> bytes, ParsedPacket p)
    {
        if (p.Version == 4) { bytes[10] = bytes[11] = 0; BinaryPrimitives.WriteUInt16BigEndian(bytes[10..], Checksum(bytes[..p.TransportOffset])); }
        int checksumOffset = p.TransportOffset + (p.Protocol == 6 ? 16 : 6); bytes[checksumOffset] = bytes[checksumOffset + 1] = 0;
        uint sum = 0; int size = p.Length - p.TransportOffset;
        if (p.Version == 4) { sum = Sum(bytes.Slice(12, 8)); sum += p.Protocol + (uint)size; }
        else { sum = Sum(bytes.Slice(8, 32)); sum += (uint)size + p.Protocol; }
        ushort checksum = Finish(sum + Sum(bytes.Slice(p.TransportOffset, size))); if (checksum == 0 && p.Protocol == 17) checksum = 0xffff;
        BinaryPrimitives.WriteUInt16BigEndian(bytes[checksumOffset..], checksum);
    }
    static uint Sum(ReadOnlySpan<byte> bytes) { uint sum = 0; int i = 0; for (; i + 1 < bytes.Length; i += 2) sum += BinaryPrimitives.ReadUInt16BigEndian(bytes[i..]); if (i < bytes.Length) sum += (uint)bytes[i] << 8; return sum; }
    static ushort Finish(uint sum) { while ((sum >> 16) != 0) sum = (sum & 0xffff) + (sum >> 16); return (ushort)~sum; }
    public static ushort Checksum(ReadOnlySpan<byte> bytes) => Finish(Sum(bytes));
    public static string HexAscii(byte[] bytes)
    {
        var result = new StringBuilder(); for (int i = 0; i < bytes.Length; i += 16) { result.Append(i.ToString("X4")).Append("  "); for (int j = 0; j < 16; j++) result.Append(i + j < bytes.Length ? bytes[i + j].ToString("X2") + " " : "   "); result.Append(" "); for (int j = i; j < Math.Min(bytes.Length, i + 16); j++) result.Append(bytes[j] is >= 32 and <= 126 ? (char)bytes[j] : '.'); result.AppendLine(); } return result.ToString();
    }
}
