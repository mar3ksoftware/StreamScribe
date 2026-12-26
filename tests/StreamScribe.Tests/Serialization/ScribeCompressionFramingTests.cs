using System.Buffers;
using System.IO.Pipelines;
using StreamScribe.Serialization;
using StreamScribe.Stream.Generic;

namespace StreamScribe.Tests.Serialization;

// Frame-compression tests (ScribeFramingOptions.Compression = Lz4): peers
// configured alike round-trip; corrupt compressed payloads fail with SSE.
// Tagged preservation tests: ReadAllFields/WriteAllFields carry unknown
// fields through a decode/modify/rewrite round-trip in order.
public sealed class ScribeCompressionFramingTests
{
    private static ScribeFramingOptions Lz4Options(ScribeFrameLengthPrefix prefix = ScribeFrameLengthPrefix.U32, Endian endian = Endian.Little)
        => new ScribeFramingOptions { LengthPrefix = prefix, Endian = endian, Compression = ScribeFrameCompression.Lz4 };

    [Fact]
    public async Task Lz4_Roundtrip_And_Compressed_Is_Smaller()
    {
        var packet = new FramedPacket { Id = 7, Text = new string('a', 400) };
        using var stream = new MemoryStream();
        await ScribeFraming.WriteMessageAsync(stream, packet, Lz4Options());

        using var plain = new MemoryStream();
        await ScribeFraming.WriteMessageAsync(plain, packet);
        Assert.True(stream.Length < plain.Length, $"compressed {stream.Length} should be smaller than plain {plain.Length}");

        stream.Position = 0;
        var back = await ScribeFraming.ReadMessageAsync<FramedPacket>(stream, null, Lz4Options());
        Assert.Equal(7, back.Id);
        Assert.Equal(packet.Text, back.Text);
    }

    [Fact]
    public async Task Lz4_U16BigEndian_Roundtrip()
    {
        var framing = Lz4Options(ScribeFrameLengthPrefix.U16, Endian.Big);
        using var stream = new MemoryStream();
        await ScribeFraming.WriteMessageAsync(stream, new FramedPacket { Id = 3, Text = "bee" }, framing);
        stream.Position = 0;
        var back = await ScribeFraming.ReadMessageAsync<FramedPacket>(stream, null, framing);
        Assert.Equal(3, back.Id);
        Assert.Equal("bee", back.Text);
    }

    [Fact]
    public async Task Lz4_ReadMessagesAsync_Sequence()
    {
        var framing = Lz4Options();
        using var stream = new MemoryStream();
        await ScribeFraming.WriteMessageAsync(stream, new FramedPacket { Id = 1, Text = "one" }, framing);
        await ScribeFraming.WriteMessageAsync(stream, new FramedPacket { Id = 2, Text = "two" }, framing);
        stream.Position = 0;

        var received = new List<FramedPacket>();
        await foreach (var packet in ScribeFraming.ReadMessagesAsync<FramedPacket>(stream, null, framing))
        {
            received.Add(packet);
        }

        Assert.Equal(2, received.Count);
        Assert.Equal("two", received[1].Text);
    }

    [Fact]
    public async Task Lz4_Corrupt_Payload_Throws()
    {
        // Frame declares 3 payload bytes: originalLength=5, compressedLength=50, one data byte.
        using var stream = new MemoryStream(new byte[] { 3, 0, 0, 0, 5, 50, 0 });
        await Assert.ThrowsAsync<ScribeSerializationException>(
            async () => await ScribeFraming.ReadMessageAsync<FramedPacket>(stream, null, Lz4Options()));
    }

    [Fact]
    public async Task Pipe_Lz4_Roundtrip()
    {
        var pipe = new Pipe();
        var framing = Lz4Options();
        await ScribePipeFraming.WriteMessageAsync(pipe.Writer, new FramedPacket { Id = 5, Text = "pipe-lz4" }, framing);
        var back = await ScribePipeFraming.ReadMessageAsync<FramedPacket>(pipe.Reader, null, framing);
        Assert.Equal(5, back.Id);
        Assert.Equal("pipe-lz4", back.Text);
        await pipe.Writer.CompleteAsync();
        await pipe.Reader.CompleteAsync();
    }
}

public sealed class ScribeTaggedPreservationTests
{
    private static byte[] WriteFields(IReadOnlyDictionary<uint, ReadOnlyMemory<byte>> fields)
    {
        var buffer = new ArrayBufferWriter<byte>();
        ScribeTagged.Write(buffer, fields);
        return buffer.WrittenSpan.ToArray();
    }

    [Fact]
    public void Unknown_Fields_Preserved_In_Order()
    {
        var wire = WriteFields(new Dictionary<uint, ReadOnlyMemory<byte>>
        {
            [1] = new byte[] { 10 },
            [2] = new byte[] { 20, 21 },
            [50] = new byte[] { 99 },
        });

        var fields = ScribeTagged.ReadAllFields(wire);
        Assert.Equal(3, fields.Count);
        Assert.Equal(50u, fields[2].Tag);
        fields[0] = new ScribeTaggedField { Tag = 1, Payload = [11] };

        var buffer = new ArrayBufferWriter<byte>();
        ScribeTagged.WriteAllFields(buffer, fields);
        var rewritten = buffer.WrittenSpan.ToArray();

        var again = ScribeTagged.ReadAllFields(rewritten);
        Assert.Equal(3, again.Count);
        Assert.Equal(new byte[] { 11 }, again[0].Payload);
        Assert.Equal(new byte[] { 99 }, again[2].Payload);

        var known = ScribeTagged.Read(rewritten, new HashSet<uint> { 1, 2 });
        Assert.Equal(2, known.Count);
        Assert.Equal(new byte[] { 11 }, known[1u].ToArray());
    }

    [Fact]
    public void WriteAllFields_Rejects_OutOfOrder_And_TagZero()
    {
        var buffer = new ArrayBufferWriter<byte>();
        Assert.Throws<ArgumentException>(() => ScribeTagged.WriteAllFields(buffer,
        [
            new ScribeTaggedField { Tag = 2, Payload = [1] },
            new ScribeTaggedField { Tag = 1, Payload = [2] },
        ]));
        Assert.Throws<ArgumentException>(() => ScribeTagged.WriteAllFields(buffer,
        [
            new ScribeTaggedField { Tag = 0, Payload = [1] },
        ]));
    }

    [Fact]
    public void Tagged_Write_Sorts_By_Tag()
    {
        // Insertion order differs from tag order; the wire order must still
        // be strictly increasing (determinism audit regression test).
        var wire = WriteFields(new Dictionary<uint, ReadOnlyMemory<byte>>
        {
            [50] = new byte[] { 5 },
            [1] = new byte[] { 1 },
            [2] = new byte[] { 2 },
        });
        var fields = ScribeTagged.ReadAllFields(wire);
        Assert.Equal(new uint[] { 1, 2, 50 }, fields.Select(f => f.Tag).ToArray());
    }
}
