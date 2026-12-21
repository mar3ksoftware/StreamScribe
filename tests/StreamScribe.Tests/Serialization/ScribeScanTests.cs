using System.Buffers;
using System.Buffers.Binary;
using StreamScribe.Serialization;

namespace StreamScribe.Tests.Serialization;

// Structured inspect + frame/tagged scanners (the APIs behind StreamScribe Studio):
// entries must mirror the text dump, scanners must never throw on bad input.
public sealed class ScribeScanTests
{
    private static InspectPacket SamplePacket() => new()
    {
        Id = 42,
        Name = "hi",
        Blob = new byte[] { 1, 2, 3 },
        Scores = new List<int> { 7, 8 },
        Nested = new InspectNested { X = 9 },
        HasExtra = true,
        Extra = 5,
        Maybe = 6,
    };

    [Fact]
    public void InspectEntries_MatchTextDump()
    {
        var bytes = ScribeSerializer.Serialize(SamplePacket());
        var entries = ScribeDebug.InspectEntries<InspectPacket>(bytes);
        var dump = ScribeDebug.Inspect<InspectPacket>(bytes);

        Assert.Equal(dump.Split('\n').Length, entries.Count);
        var id = entries.First(e => e.Path.EndsWith(".Id"));
        Assert.Equal(0, id.Offset);
        Assert.Equal(4, id.EndOffset);
        Assert.Equal("42", id.Preview);
        Assert.Contains("Int32", id.Description);
        Assert.False(id.IsMarker);
        var nestedX = entries.First(e => e.Path.EndsWith(".Nested.X"));
        Assert.Equal("9", nestedX.Preview);
        Assert.True(entries.First(e => e.Path.EndsWith(".Scores[1]")).Offset > id.Offset);
    }

    [Fact]
    public void InspectEntries_AbsentMarkers_HaveNoSpan()
    {
        var packet = SamplePacket();
        packet.HasExtra = false;
        var full = ScribeSerializer.Serialize(packet);
        var entries = ScribeDebug.InspectEntries<InspectPacket>(full[..^4]);

        var extra = entries.First(e => e.Path.EndsWith(".Extra"));
        var maybe = entries.First(e => e.Path.EndsWith(".Maybe"));
        Assert.True(extra.IsMarker);
        Assert.StartsWith("absent:", extra.Description);
        Assert.Equal(-1, extra.Offset);
        Assert.Equal(-1, extra.EndOffset);
        Assert.True(maybe.IsMarker);
        Assert.StartsWith("absent:", maybe.Description);
    }

    [Fact]
    public void InspectEntries_TruncatedTail_IsMarker()
    {
        var bytes = ScribeSerializer.Serialize(SamplePacket());
        var entries = ScribeDebug.InspectEntries<InspectPacket>(bytes[..5]);

        var last = entries[^1];
        Assert.True(last.IsMarker);
        Assert.StartsWith("truncated:", last.Description);
    }

    private static byte[] FrameU32Le(params byte[][] payloads)
    {
        var bytes = new List<byte>();
        foreach (var payload in payloads)
        {
            var header = new byte[4];
            BinaryPrimitives.WriteUInt32LittleEndian(header, (uint)payload.Length);
            bytes.AddRange(header);
            bytes.AddRange(payload);
        }

        return bytes.ToArray();
    }

    [Fact]
    public void ScanFrames_CompleteFrames()
    {
        var data = FrameU32Le(new byte[] { 1, 2, 3 }, new byte[] { 4 });
        var frames = ScribeFraming.ScanFrames(data);

        Assert.Equal(2, frames.Count);
        Assert.Equal(0, frames[0].Index);
        Assert.Equal(0, frames[0].Offset);
        Assert.Equal(4, frames[0].HeaderLength);
        Assert.Equal(4, frames[0].PayloadOffset);
        Assert.Equal(3u, frames[0].DeclaredLength);
        Assert.Equal(7L, frames[0].TotalLength);
        Assert.False(frames[0].IsTruncated);
        Assert.Equal(7, frames[1].Offset);
        Assert.Equal(1u, frames[1].DeclaredLength);
        Assert.False(frames[1].IsTruncated);
    }

    [Fact]
    public void ScanFrames_TruncatedPayload_AndHeader()
    {
        var payloadTruncated = FrameU32Le(new byte[] { 1, 2, 3 })[..6];
        var frames = ScribeFraming.ScanFrames(payloadTruncated);
        var only = Assert.Single(frames);
        Assert.True(only.IsTruncated);
        Assert.Equal(3u, only.DeclaredLength);

        var headerTruncated = FrameU32Le(new byte[] { 1 })[..3];
        var headerOnly = Assert.Single(ScribeFraming.ScanFrames(headerTruncated));
        Assert.True(headerOnly.IsTruncated);
        Assert.Equal(3, headerOnly.HeaderLength);
        Assert.Equal(0u, headerOnly.DeclaredLength);

        Assert.Empty(ScribeFraming.ScanFrames(ReadOnlySpan<byte>.Empty));
    }

    [Fact]
    public void ScanFrames_CustomPrefixAndEndianness()
    {
        var data = new byte[] { 0x00, 0x03, 9, 8, 7 };
        var options = new ScribeFramingOptions { LengthPrefix = ScribeFrameLengthPrefix.U16, Endian = StreamScribe.Stream.Generic.Endian.Big };
        var frames = ScribeFraming.ScanFrames(data, options);

        var only = Assert.Single(frames);
        Assert.False(only.IsTruncated);
        Assert.Equal(2, only.HeaderLength);
        Assert.Equal(3u, only.DeclaredLength);
    }

    [Fact]
    public async Task ScanFrames_RoundTripWithFramingWriter()
    {
        var stream = new MemoryStream();
        await ScribeFraming.WriteMessageAsync(stream, SamplePacket());
        var second = SamplePacket();
        second.Id = 43;
        await ScribeFraming.WriteMessageAsync(stream, second);
        var data = stream.ToArray();

        var frames = ScribeFraming.ScanFrames(data);
        Assert.Equal(2, frames.Count);
        var first = ScribeSerializer.Deserialize<InspectPacket>(data.AsSpan(frames[0].PayloadOffset, (int)frames[0].DeclaredLength));
        var secondRead = ScribeSerializer.Deserialize<InspectPacket>(data.AsSpan(frames[1].PayloadOffset, (int)frames[1].DeclaredLength));
        Assert.Equal(42, first.Id);
        Assert.Equal(43, secondRead.Id);
    }

    private static byte[] TaggedField(uint tag, params byte[] payload)
    {
        var bytes = new byte[8 + payload.Length];
        BinaryPrimitives.WriteUInt32LittleEndian(bytes, tag);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(4), (uint)payload.Length);
        payload.CopyTo(bytes, 8);
        return bytes;
    }

    [Fact]
    public void ScanFields_CompleteOutOfOrderAndTruncated()
    {
        var writer = new ArrayBufferWriter<byte>();
        ScribeTagged.Write(writer, new Dictionary<uint, ReadOnlyMemory<byte>>
        {
            [1] = new byte[] { 0xAA },
            [3] = new byte[] { 0xBB, 0xCC },
        });
        var fields = ScribeTagged.ScanFields(writer.WrittenMemory);
        Assert.Equal(2, fields.Count);
        Assert.Equal(1u, fields[0].Tag);
        Assert.Equal(0, fields[0].Offset);
        Assert.Equal(8, fields[0].PayloadOffset);
        Assert.Equal(1u, fields[0].DeclaredLength);
        Assert.False(fields[0].IsTruncated);
        Assert.Equal(3u, fields[1].Tag);
        Assert.Equal(9, fields[1].Offset);
        Assert.False(fields[1].IsOutOfOrder);

        var outOfOrder = TaggedField(3, 1).Concat(TaggedField(2, 2)).ToArray();
        var ooFields = ScribeTagged.ScanFields(outOfOrder);
        Assert.Equal(2, ooFields.Count);
        Assert.True(ooFields[1].IsOutOfOrder);
        Assert.Equal(2u, ooFields[1].Tag);

        var truncated = TaggedField(1, 1, 2, 3)[..10];
        var tFields = ScribeTagged.ScanFields(truncated);
        var only = Assert.Single(tFields);
        Assert.True(only.IsTruncated);
        Assert.Equal(3u, only.DeclaredLength);

        Assert.Empty(ScribeTagged.ScanFields(ReadOnlyMemory<byte>.Empty));
    }
}
