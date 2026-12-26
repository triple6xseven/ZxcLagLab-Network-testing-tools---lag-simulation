using System;
using System.Buffers.Binary;
using System.Text;

static class DnsQuestion
{
    // Ordinary one-question UDP DNS. Skip compressed or non-hostname labels.
    public static string ReadHost(ReadOnlySpan<byte> dns)
    {
        if (dns.Length < 17 || (dns[2] & 0xfa) != 0 || BinaryPrimitives.ReadUInt16BigEndian(dns[4..]) != 1)
            return null;
        Span<byte> host = stackalloc byte[253];
        int pos = 12, written = 0;
        while (pos < dns.Length)
        {
            int size = dns[pos++];
            if (size == 0)
                return written > 0 && dns.Length - pos >= 4 ? Encoding.ASCII.GetString(host[..written]) : null;
            if (size > 63 || dns.Length - pos < size || written + size + (written > 0 ? 1 : 0) > host.Length)
                return null;
            if (written > 0) host[written++] = (byte)'.';
            foreach (byte value in dns.Slice(pos, size))
            {
                if (value is not (>= (byte)'a' and <= (byte)'z' or >= (byte)'A' and <= (byte)'Z' or >= (byte)'0' and <= (byte)'9' or (byte)'-' or (byte)'_'))
                    return null;
                host[written++] = value;
            }
            pos += size;
        }
        return null;
    }
}
