using System.Buffers.Binary;

namespace StreamScribe.Studio.Services;

/// <summary>Result of reading a pcap/pcapng file: concatenated link payloads plus counts.</summary>
public sealed class PcapReadResult
{
    /// <summary>Concatenated TCP/UDP payloads in packet order (feed this to the normal framing scan).</summary>
    public required byte[] Payload { get; init; }

    /// <summary>
    /// Payload segments in packet order: where each packet's payload starts in
    /// <see cref="Payload"/> and when the packet was captured (pcapng simple
    /// packet blocks carry no timestamp and yield a null time).
    /// </summary>
    public IReadOnlyList<PcapPayloadSegment> Segments { get; init; } = Array.Empty<PcapPayloadSegment>();

    /// <summary>Total packets read from the file.</summary>
    public int Packets { get; init; }

    /// <summary>Packets that yielded a TCP/UDP payload.</summary>
    public int PayloadPackets { get; init; }

    /// <summary>Packets skipped (non-IP, fragmented, or truncated records).</summary>
    public int SkippedPackets { get; init; }
}

/// <summary>Where one packet's payload landed in the concatenated payload stream.</summary>
public sealed class PcapPayloadSegment
{
    /// <summary>Offset of this packet's payload within the concatenated payload.</summary>
    public required long PayloadOffset { get; init; }

    /// <summary>Capture timestamp (UTC), or null when the packet carried none.</summary>
    public DateTimeOffset? TimestampUtc { get; init; }

    /// <summary>Zero-based packet index within the capture file.</summary>
    public required int PacketIndex { get; init; }
}

/// <summary>
/// Minimal pcap/pcapng reader: extracts TCP/UDP payloads from classic pcap
/// (micro/nanosecond, either byte order; Ethernet incl. one VLAN tag, raw IP,
/// BSD loopback, Linux cooked v1/v2 link types) and pcapng (section header,
/// interface description, enhanced and simple packet blocks). Malformed or
/// truncated trailing records stop the read and return what was collected;
/// a file that is neither format throws.
/// </summary>
public static class PcapReader
{
    /// <summary>Reads payloads from <paramref name="data"/> (classic pcap or pcapng).</summary>
    public static PcapReadResult Read(byte[] data)
    {
        ArgumentNullException.ThrowIfNull(data);
        if (data.Length >= 4 && data[0] == 0x0A && data[1] == 0x0D && data[2] == 0x0D && data[3] == 0x0A)
        {
            return ReadPcapNg(data);
        }

        return ReadClassic(data);
    }

    private sealed class Sink
    {
        public List<byte> Bytes { get; } = new();
        public List<PcapPayloadSegment> Segments { get; } = new();
        public int Packets;
        public int PayloadPackets;
        public int Skipped;
    }

    private static PcapReadResult Finish(Sink sink) => new()
    {
        Payload = sink.Bytes.ToArray(),
        Segments = sink.Segments,
        Packets = sink.Packets,
        PayloadPackets = sink.PayloadPackets,
        SkippedPackets = sink.Skipped,
    };

    private static DateTimeOffset? ToTimestamp(long seconds, uint fraction, bool nanoseconds)
    {
        try
        {
            var epoch = DateTimeOffset.FromUnixTimeSeconds(seconds);
            return epoch.AddTicks(nanoseconds ? fraction / 100L : fraction * 10L);
        }
        catch (Exception)
        {
            return null; // Corrupt timestamp field: keep the payload, drop the time.
        }
    }

    private static PcapReadResult ReadClassic(byte[] data)
    {
        if (data.Length < 24)
        {
            throw new InvalidDataException("Not a pcap file (too short for a global header).");
        }

        var magicLe = BinaryPrimitives.ReadUInt32LittleEndian(data);
        bool swapped;
        if (magicLe == 0xA1B2C3D4 || magicLe == 0xA1B23C4D)
        {
            swapped = false; // file is little-endian
        }
        else if (magicLe == 0xD4C3B2A1 || magicLe == 0x4D3CB2A1)
        {
            swapped = true; // file is big-endian
        }
        else
        {
            throw new InvalidDataException("Not a pcap/pcapng file (unrecognized magic).");
        }

        var nanoseconds = magicLe == 0xA1B23C4D || magicLe == 0x4D3CB2A1;
        var network = ReadU32(data, 20, swapped);
        var sink = new Sink();
        var offset = 24;
        while (offset + 16 <= data.Length)
        {
            var tsSeconds = ReadU32(data, offset, swapped);
            var tsFraction = ReadU32(data, offset + 4, swapped);
            var inclLen = ReadU32(data, offset + 8, swapped);
            offset += 16;
            if (inclLen > data.Length - offset)
            {
                sink.Packets++;
                sink.Skipped++;
                break; // truncated final record
            }

            sink.Packets++;
            var payload = ExtractPayload(data.AsSpan(offset, (int)inclLen), (int)network);
            if (payload is null)
            {
                sink.Skipped++;
            }
            else
            {
                sink.PayloadPackets++;
                if (payload.Length > 0)
                {
                    sink.Segments.Add(new PcapPayloadSegment
                    {
                        PayloadOffset = sink.Bytes.Count,
                        TimestampUtc = ToTimestamp(tsSeconds, tsFraction, nanoseconds),
                        PacketIndex = sink.Packets - 1,
                    });
                }

                sink.Bytes.AddRange(payload);
            }

            offset += (int)inclLen;
        }

        return Finish(sink);
    }

    private static PcapReadResult ReadPcapNg(byte[] data)
    {
        var sink = new Sink();
        var linkTypes = new List<uint>();
        var littleEndian = true;
        var offset = 0;
        while (offset + 12 <= data.Length)
        {
            var blockTypeBytes = data.AsSpan(offset, 4);
            var isSectionHeader = blockTypeBytes.SequenceEqual(new byte[] { 0x0A, 0x0D, 0x0D, 0x0A });
            uint blockType;
            long totalLength;
            if (isSectionHeader)
            {
                // Byte-order magic decides this section's endianness.
                var bom = data.AsSpan(offset + 8, 4);
                if (bom.SequenceEqual(new byte[] { 0x1A, 0x2B, 0x3C, 0x4D }))
                {
                    littleEndian = true;
                }
                else if (bom.SequenceEqual(new byte[] { 0x4D, 0x3C, 0x2B, 0x1A }))
                {
                    littleEndian = false;
                }
                else
                {
                    break;
                }

                blockType = 0x0A0D0D0A;
                totalLength = ReadU32(data, offset + 4, !littleEndian);
                linkTypes.Clear();
            }
            else
            {
                blockType = ReadU32(data, offset, !littleEndian);
                totalLength = ReadU32(data, offset + 4, !littleEndian);
            }

            if (totalLength < 12 || totalLength > data.Length - offset)
            {
                break; // truncated or corrupt block: keep what we have
            }

            var bodyStart = offset + 8;
            var bodyLength = (int)totalLength - 12;
            var body = data.AsSpan(bodyStart, bodyLength);
            switch (blockType)
            {
                case 0x0A0D0D0A:
                    break; // section header: endianness handled above
                case 1: // Interface Description
                    if (body.Length >= 2)
                    {
                        linkTypes.Add(ReadU16(body, 0, !littleEndian));
                    }

                    break;
                case 6: // Enhanced Packet Block
                    if (body.Length >= 20)
                    {
                        var interfaceId = ReadU32(body, 0, !littleEndian);
                        var tsHigh = ReadU32(body, 4, !littleEndian);
                        var tsLow = ReadU32(body, 8, !littleEndian);
                        var capturedLen = ReadU32(body, 12, !littleEndian);
                        var linkType = interfaceId < linkTypes.Count ? (int)linkTypes[(int)interfaceId] : 1;
                        sink.Packets++;
                        var packet = body.Slice(20, (int)Math.Min(capturedLen, (uint)(body.Length - 20)));
                        // 64-bit timestamp in interface units (microseconds by default, if_tsresol).
                        var totalMicros = ((ulong)tsHigh << 32) | tsLow;
                        var timestamp = ToTimestamp((long)(totalMicros / 1_000_000UL), (uint)(totalMicros % 1_000_000UL), nanoseconds: false);
                        Accept(sink, packet, linkType, timestamp, sink.Packets - 1);
                    }

                    break;
                case 3: // Simple Packet Block (interface 0, unpadded length rounding differs; best effort)
                    if (body.Length >= 4)
                    {
                        var packetLen = ReadU32(body, 0, !littleEndian);
                        var linkType = linkTypes.Count > 0 ? (int)linkTypes[0] : 1;
                        sink.Packets++;
                        var packet = body.Slice(4, (int)Math.Min(packetLen, (uint)(body.Length - 4)));
                        Accept(sink, packet, linkType, null, sink.Packets - 1);
                    }

                    break;
                default:
                    break; // options/other blocks: skip
            }

            offset += (int)totalLength;
        }

        return Finish(sink);
    }

    private static void Accept(Sink sink, ReadOnlySpan<byte> packet, int linkType, DateTimeOffset? timestamp, int packetIndex)
    {
        var payload = ExtractPayload(packet, linkType);
        if (payload is null)
        {
            sink.Skipped++;
        }
        else
        {
            sink.PayloadPackets++;
            if (payload.Length > 0)
            {
                sink.Segments.Add(new PcapPayloadSegment
                {
                    PayloadOffset = sink.Bytes.Count,
                    TimestampUtc = timestamp,
                    PacketIndex = packetIndex,
                });
            }

            sink.Bytes.AddRange(payload);
        }
    }

    private static byte[]? ExtractPayload(ReadOnlySpan<byte> packet, int linkType)
    {
        ReadOnlySpan<byte> ip;
        switch (linkType)
        {
            case 1: // Ethernet
                if (packet.Length < 14)
                {
                    return null;
                }

                var etherType = BinaryPrimitives.ReadUInt16BigEndian(packet[12..]);
                var headerLength = 14;
                if (etherType == 0x8100 && packet.Length >= 18)
                {
                    etherType = BinaryPrimitives.ReadUInt16BigEndian(packet[16..]);
                    headerLength = 18;
                }

                if (etherType is not (0x0800 or 0x86DD))
                {
                    return null;
                }

                ip = packet[headerLength..];
                break;
            case 101: // Raw IP
            case 228: // Raw IPv4
            case 229: // Raw IPv6
                ip = packet;
                break;
            case 0: // BSD loopback: 4-byte address family, then IP
                if (packet.Length < 4)
                {
                    return null;
                }

                ip = packet[4..];
                break;
            case 113: // Linux cooked v1: protocol (BE u16) at offset 14
                if (packet.Length < 16)
                {
                    return null;
                }

                ip = packet[16..];
                break;
            case 276: // Linux cooked v2: protocol (BE u16) first, 20-byte header
                if (packet.Length < 20)
                {
                    return null;
                }

                ip = packet[20..];
                break;
            default:
                return null;
        }

        return ExtractIpPayload(ip);
    }

    private static byte[]? ExtractIpPayload(ReadOnlySpan<byte> ip)
    {
        if (ip.Length == 0)
        {
            return null;
        }

        var version = ip[0] >> 4;
        if (version == 4)
        {
            if (ip.Length < 20)
            {
                return null;
            }

            var ihl = (ip[0] & 0x0F) * 4;
            if (ihl < 20 || ip.Length < ihl)
            {
                return null;
            }

            // Fragmented packets have no complete payload: skip non-first
            // fragments and first fragments with MF set.
            var fragField = BinaryPrimitives.ReadUInt16BigEndian(ip[6..]);
            var moreFragments = (fragField & 0x2000) != 0;
            var fragOffset = fragField & 0x1FFF;
            if (moreFragments || fragOffset != 0)
            {
                return null;
            }

            return ExtractTransport(ip.Slice(ihl), ip[9]);
        }

        if (version == 6)
        {
            if (ip.Length < 40)
            {
                return null;
            }

            var next = ip[6];
            var offset = 40;
            // Walk common extension headers (hop-by-hop, routing, dest opts,
            // fragment, ESP skip-by-failure, AH, no-next-header).
            for (var guard = 0; guard < 8; guard++)
            {
                switch (next)
                {
                    case 0:
                    case 43:
                    case 60:
                        if (ip.Length < offset + 2)
                        {
                            return null;
                        }

                        next = ip[offset];
                        offset += (ip[offset + 1] + 1) * 8;
                        if (ip.Length < offset)
                        {
                            return null;
                        }

                        break;
                    case 44: // Fragment
                        if (ip.Length < offset + 8)
                        {
                            return null;
                        }

                        var frag = BinaryPrimitives.ReadUInt16BigEndian(ip[(offset + 2)..]);
                        if ((frag & 0xFFF9) != 0)
                        {
                            return null; // not type 0 at offset 0 with M=0 semantics; skip defrag cases
                        }

                        next = ip[offset];
                        offset += 8;
                        break;
                    default:
                        return ExtractTransport(ip[offset..], next);
                }
            }

            return null;
        }

        return null;
    }

    private static byte[]? ExtractTransport(ReadOnlySpan<byte> transport, byte protocol)
    {
        if (protocol == 6) // TCP
        {
            if (transport.Length < 20)
            {
                return null;
            }

            var headerLength = ((transport[12] >> 4) & 0x0F) * 4;
            if (headerLength < 20 || transport.Length < headerLength)
            {
                return null;
            }

            return transport[headerLength..].ToArray();
        }

        if (protocol == 17) // UDP
        {
            if (transport.Length < 8)
            {
                return null;
            }

            return transport[8..].ToArray();
        }

        return null;
    }

    private static uint ReadU32(ReadOnlySpan<byte> data, int offset, bool bigEndian)
        => bigEndian
            ? BinaryPrimitives.ReadUInt32BigEndian(data.Slice(offset, 4))
            : BinaryPrimitives.ReadUInt32LittleEndian(data.Slice(offset, 4));

    private static ushort ReadU16(ReadOnlySpan<byte> data, int offset, bool bigEndian)
        => bigEndian
            ? BinaryPrimitives.ReadUInt16BigEndian(data.Slice(offset, 2))
            : BinaryPrimitives.ReadUInt16LittleEndian(data.Slice(offset, 2));
}
