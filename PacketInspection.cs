using System;
using System.Buffers.Binary;
using System.Net;
using System.Text;

static class PacketInspection
{
    internal static string ProtocolName(int protocol) => protocol switch
    {
        1 => "ICMP", 6 => "TCP", 17 => "UDP", 58 => "ICMPv6", _ => $"IP protocol {protocol}"
    };

    internal static bool IsDnsPort(ParsedPacket p) =>
        (p.Protocol is 6 or 17 && (p.SourcePort == 53 || p.DestinationPort == 53)) ||
        (p.Protocol == 17 && (p.SourcePort == 5353 || p.DestinationPort == 5353));

    internal static string Decode(PacketSample packet, bool english)
    {
        var p = packet.Header;
        var payload = packet.Data.AsSpan(p.PayloadOffset, p.Length - p.PayloadOffset);
        if (p.Protocol is 1 or 58) return DescribeIcmp(packet.Data.AsSpan(p.TransportOffset, p.Length - p.TransportOffset), p.Protocol == 58, english);
        if (!IsDnsPort(p)) return "";
        if (p.Protocol == 6)
        {
            if (payload.Length < 2 || U16(payload) < 12 || U16(payload) > payload.Length - 2)
                return english ? "TCP port 53 · no complete DNS message in this segment." :
                    "TCP, порт 53 · в сегменте нет полного DNS-сообщения.";
            string message = DecodeDns(payload.Slice(2, U16(payload)), "DNS / TCP", english, requireComplete: true);
            return message ?? (english ? "TCP port 53 · DNS message could not be confirmed." : "TCP, порт 53 · DNS-сообщение не подтверждено.");
        }
        return DecodeDns(payload, p.SourcePort == 5353 || p.DestinationPort == 5353 ? "mDNS" : "DNS", english);
    }

    internal static string DecodeDns(ReadOnlySpan<byte> data, string protocol, bool english, bool requireComplete = false)
    {
        if (data.Length < 12) return requireComplete ? null : protocol + (english ? " · incomplete header" : " · неполный заголовок");
        int flags = U16(data[2..]);
        var text = new StringBuilder(protocol).Append((flags & 0x8000) != 0
            ? (english ? " · Response" : " · Ответ") : (english ? " · Query" : " · Запрос"))
            .Append($" · ID {U16(data):X4} · RCODE {flags & 15}");
        if ((flags & 0x200) != 0) text.Append(english ? " · truncated (TC)" : " · обрезано (TC)");
        int offset = 12, shown = 0;
        bool complete = true;
        string[] labels = english ? new[] { "Question", "Answer", "Authority", "Additional" }
            : new[] { "Вопрос", "Ответ", "Делегирование", "Дополнительно" };
        for (int section = 0; section < 4 && complete; section++)
        {
            int count = U16(data[(4 + section * 2)..]);
            for (int i = 0; i < count; i++)
            {
                if (++shown > 256)
                    return requireComplete ? null : text.AppendLine().Append(english ? "Display limit reached." : "Достигнут предел отображения.").ToString();
                if (!TryName(data, ref offset, data.Length, out string name) || offset + (section == 0 ? 4 : 10) > data.Length)
                { complete = false; break; }
                int type = U16(data[offset..]);
                string entry = $"{labels[section]} · {name} · {TypeName(type)}";
                if (section == 0) { offset += 4; text.AppendLine().Append(entry); continue; }
                int length = U16(data[(offset + 8)..]);
                offset += 10;
                if (length > data.Length - offset) { complete = false; break; }
                string answer = ReadAnswer(data, offset, length, type);
                if (answer == null) { complete = false; break; }
                text.AppendLine().Append(entry).Append(" → ").Append(answer);
                offset += length;
            }
        }
        if ((!complete || offset != data.Length) && requireComplete) return null;
        if (!complete) text.AppendLine().Append(english ? "Truncated or malformed record, including invalid name pointers." :
            "Обрезанная или повреждённая запись, в том числе некорректные ссылки в именах.");
        return text.ToString();
    }

    static string ReadAnswer(ReadOnlySpan<byte> data, int offset, int size, int type)
    {
        var value = data.Slice(offset, size);
        if (type is 1 or 28) return size == (type == 1 ? 4 : 16) ? new IPAddress(value).ToString() : null;
        if (type == 16)
        {
            var text = new StringBuilder();
            while (!value.IsEmpty)
            {
                int count = value[0];
                if (count >= value.Length) return null;
                if (text.Length < 512) text.Append('"').Append(Escape(value.Slice(1, count))).Append("\" ");
                value = value[(1 + count)..];
            }
            return text.ToString().Trim();
        }
        int prefix = type switch { 2 or 5 or 12 => 0, 15 => 2, 33 => 6, _ => -1 };
        if (prefix < 0) return $"{size} B · hex";
        int position = offset + prefix, end = offset + size;
        if (position >= end || !TryName(data, ref position, end, out string name) || position != end) return null;
        return type switch
        {
            15 => $"{U16(value)} {name}",
            33 => $"priority {U16(value)} · weight {U16(value[2..])} · {name}:{U16(value[4..])}",
            _ => name
        };
    }

    static bool TryName(ReadOnlySpan<byte> data, ref int offset, int end, out string name)
    {
        name = null;
        var text = new StringBuilder();
        int cursor = offset, expanded = 1;
        bool followed = false;
        for (int hops = 0; hops < 256; hops++)
        {
            if (cursor >= end) return false;
            int size = data[cursor++];
            if (size == 0)
            {
                if (!followed) offset = cursor;
                name = text.Length == 0 ? "." : text.ToString();
                return true;
            }
            if ((size & 0xc0) == 0xc0)
            {
                if (cursor >= end) return false;
                int next = ((size & 63) << 8) | data[cursor++];
                // RFC 1035 compression refers to an earlier occurrence.
                if (next < 12 || next >= cursor - 2) return false;
                if (!followed) offset = cursor;
                followed = true; cursor = next; end = data.Length;
                continue;
            }
            if (size > 63 || size > end - cursor || (expanded += size + 1) > 255) return false;
            if (text.Length != 0) text.Append('.');
            text.Append(Escape(data.Slice(cursor, size), true));
            cursor += size;
        }
        return false;
    }

    static string Escape(ReadOnlySpan<byte> bytes, bool label = false)
    {
        var text = new StringBuilder();
        foreach (byte b in bytes)
            if (b is >= 32 and <= 126 && b != 92 && b != 34 && (!label || b != 46)) text.Append((char)b);
            else text.Append('\\').Append(b.ToString("D3"));
        return text.ToString();
    }

    static int U16(ReadOnlySpan<byte> bytes) => BinaryPrimitives.ReadUInt16BigEndian(bytes);
    static string TypeName(int type) => type switch
    {
        1 => "A", 2 => "NS", 5 => "CNAME", 6 => "SOA", 12 => "PTR", 15 => "MX", 16 => "TXT",
        28 => "AAAA", 33 => "SRV", 41 => "OPT", 47 => "NSEC", 64 => "SVCB", 65 => "HTTPS", 255 => "ANY", _ => $"TYPE{type}"
    };

    static string DescribeIcmp(ReadOnlySpan<byte> message, bool v6, bool english)
    {
        int type = message[0], code = message[1];
        string kind = (v6, type, code) switch
        {
            (false, 8, _) or (true, 128, _) => "Echo Request",
            (false, 0, _) or (true, 129, _) => "Echo Reply",
            (false, 3, 0) => english ? "Network Unreachable" : "Сеть недоступна",
            (false, 3, 1) or (true, 1, 3) => english ? "Host Unreachable" : "Узел недоступен",
            (false, 3, 3) or (true, 1, 4) => english ? "Port Unreachable" : "Порт недоступен",
            (false, 3, 4) => (english ? "Fragmentation Needed" : "Требуется фрагментация") + $" · MTU {U16(message[6..])}",
            (true, 2, _) => (english ? "Packet Too Big" : "Пакет слишком большой") + $" · MTU {BinaryPrimitives.ReadUInt32BigEndian(message[4..])}",
            (false, 3, _) or (true, 1, _) => english ? "Destination Unreachable" : "Назначение недоступно",
            (false, 11, _) or (true, 3, _) => english ? "Time Exceeded" : "Время истекло",
            (false, 12, _) or (true, 4, _) => english ? "Parameter Problem" : "Ошибка параметра",
            _ => ""
        };
        string summary = $"{(v6 ? "ICMPv6" : "ICMP")} · {(english ? "type" : "тип")} {type} · {(english ? "code" : "код")} {code} · {kind}";
        if ((!v6 && type is 0 or 8) || (v6 && type is 128 or 129))
            return summary + $" · ID {U16(message[4..])} · seq {U16(message[6..])}";
        if ((!v6 && type is 3 or 11 or 12) || (v6 && type is >= 1 and <= 4))
            return summary + "\n" + (english ? "Quoted packet · " : "Вложенный пакет · ") + DescribeQuoted(message[8..], english);
        return summary;
    }

    static string DescribeQuoted(ReadOnlySpan<byte> quote, bool english)
    {
        string shortHeader = english ? "not enough bytes for IP header" : "недостаточно байтов для IP-заголовка";
        if (quote.IsEmpty) return shortHeader;
        int version = quote[0] >> 4, size = version == 4 ? (quote[0] & 15) * 4 : 40;
        if (version is not (4 or 6) || size < 20 || quote.Length < size) return shortHeader;
        int protocol = quote[version == 4 ? 9 : 6];
        int addressSize = version == 4 ? 4 : 16, start = version == 4 ? 12 : 8;
        string source = new IPAddress(quote.Slice(start, addressSize)).ToString();
        string destination = new IPAddress(quote.Slice(start + addressSize, addressSize)).ToString();
        bool firstFragment = version != 4 || (U16(quote[6..]) & 0x1fff) == 0;
        if (firstFragment && protocol is 6 or 17 && quote.Length >= size + 4)
        {
            source = ConnectionRow.FormatEndpoint(source, U16(quote[size..]));
            destination = ConnectionRow.FormatEndpoint(destination, U16(quote[(size + 2)..]));
        }
        return $"IPv{version} · {ProtocolName(protocol)} · {source} → {destination}";
    }
}
