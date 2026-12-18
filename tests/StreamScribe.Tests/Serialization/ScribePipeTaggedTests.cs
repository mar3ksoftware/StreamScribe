using System.Buffers;
using System.IO.Pipelines;
using StreamScribe.Serialization;
using StreamScribe.Stream.Generic;

namespace StreamScribe.Tests.Serialization;

// 2.4.0 surface tests: pipeline framing (byte-identical to ScribeFraming),
// opt-in tagged envelopes, SerializeTo(IBufferWriter), and BaselinesMatch.
// The ordered wire format itself is covered by the golden vectors; nothing
// here may change those bytes.
[ScribeSerializable]
internal sealed partial class PipePacket
{
    [ScribeField(0)] public int Id { get; set; }

    [ScribeField(1)] public string Text { get; set; } = "";
}

[ScribeSerializable]
internal sealed partial class BigPipePacket
{
    [ScribeField(0)] public byte[] Data { get; set; } = Array.Empty<byte>();
}

public sealed class ScribePipeTaggedTests
{
    private sealed class NotAScribeModel
    {
        public int X { get; set; }
    }

    private static async Task WriteRawAsync(PipeWriter writer, byte[] bytes)
    {
        var span = writer.GetSpan(bytes.Length);
        bytes.CopyTo(span);
        writer.Advance(bytes.Length);
        await writer.FlushAsync();
    }

    [Fact]
    public async Task Pipe_Messages_Roundtrip_In_Order()
    {
        var pipe = new Pipe();
        await ScribePipeFraming.WriteMessageAsync(pipe.Writer, new PipePacket { Id = 1, Text = "one" });
        await ScribePipeFraming.WriteMessageAsync(pipe.Writer, new PipePacket { Id = 2, Text = "two" });
        await ScribePipeFraming.WriteMessageAsync(pipe.Writer, new PipePacket { Id = 3, Text = "" });
        await pipe.Writer.CompleteAsync();

        var received = new List<PipePacket>();
        await foreach (var packet in ScribePipeFraming.ReadMessagesAsync<PipePacket>(pipe.Reader))
        {
            received.Add(packet);
        }
        pipe.Reader.Complete();

        Assert.Equal(3, received.Count);
        Assert.Equal(1, received[0].Id);
        Assert.Equal("one", received[0].Text);
        Assert.Equal(2, received[1].Id);
        Assert.Equal("two", received[1].Text);
        Assert.Equal(3, received[2].Id);
        Assert.Equal("", received[2].Text);
    }

    [Fact]
    public async Task Pipe_Single_Message_Reads_Back()
    {
        var pipe = new Pipe();
        await ScribePipeFraming.WriteMessageAsync(pipe.Writer, new PipePacket { Id = 9, Text = "nine" });
        await pipe.Writer.CompleteAsync();

        var back = await ScribePipeFraming.ReadMessageAsync<PipePacket>(pipe.Reader);
        pipe.Reader.Complete();

        Assert.Equal(9, back.Id);
        Assert.Equal("nine", back.Text);
    }

    [Fact]
    public async Task Pipe_U16BigEndian_Roundtrip()
    {
        var framing = new ScribeFramingOptions { LengthPrefix = ScribeFrameLengthPrefix.U16, Endian = Endian.Big };
        var pipe = new Pipe();
        await ScribePipeFraming.WriteMessageAsync(pipe.Writer, new PipePacket { Id = 4, Text = "pipe" }, framing);
        await pipe.Writer.CompleteAsync();

        var back = await ScribePipeFraming.ReadMessageAsync<PipePacket>(pipe.Reader, null, framing);
        pipe.Reader.Complete();

        Assert.Equal(4, back.Id);
        Assert.Equal("pipe", back.Text);
    }

    [Fact]
    public async Task Pipe_Bytes_Match_Stream_Framing()
    {
        var packet = new PipePacket { Id = 42, Text = "same bytes" };

        using (var expectedStream = new MemoryStream())
        {
            await ScribeFraming.WriteMessageAsync(expectedStream, packet);
            var pipe = new Pipe();
            await ScribePipeFraming.WriteMessageAsync(pipe.Writer, packet);
            await pipe.Writer.CompleteAsync();

            using var actualStream = new MemoryStream();
            using (var pipeStream = pipe.Reader.AsStream())
            {
                await pipeStream.CopyToAsync(actualStream);
            }

            Assert.Equal(expectedStream.ToArray(), actualStream.ToArray());
        }
    }

    [Fact]
    public async Task Pipe_Reads_Stream_Framed_Bytes()
    {
        using var expectedStream = new MemoryStream();
        await ScribeFraming.WriteMessageAsync(expectedStream, new PipePacket { Id = 5, Text = "stream" });
        await ScribeFraming.WriteMessageAsync(expectedStream, new PipePacket { Id = 6, Text = "framed" });

        var pipe = new Pipe();
        await WriteRawAsync(pipe.Writer, expectedStream.ToArray());
        await pipe.Writer.CompleteAsync();

        var received = new List<PipePacket>();
        await foreach (var packet in ScribePipeFraming.ReadMessagesAsync<PipePacket>(pipe.Reader))
        {
            received.Add(packet);
        }
        pipe.Reader.Complete();

        Assert.Equal(2, received.Count);
        Assert.Equal(5, received[0].Id);
        Assert.Equal("framed", received[1].Text);
    }

    [Fact]
    public async Task Pipe_Large_Payload_Over_Pause_Threshold()
    {
        var payload = new byte[70_000];
        for (var i = 0; i < payload.Length; i++)
        {
            payload[i] = (byte)(i % 251);
        }

        var pipe = new Pipe(new PipeOptions(pauseWriterThreshold: 4096, resumeWriterThreshold: 1024));
        var readTask = ScribePipeFraming.ReadMessageAsync<BigPipePacket>(pipe.Reader);
        await ScribePipeFraming.WriteMessageAsync(pipe.Writer, new BigPipePacket { Data = payload });
        await pipe.Writer.CompleteAsync();

        var back = await readTask;
        pipe.Reader.Complete();

        Assert.Equal(payload, back.Data);
    }

    [Fact]
    public async Task Pipe_PreCanceled_Write_Throws_And_Writes_Nothing()
    {
        var pipe = new Pipe();
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            async () => await ScribePipeFraming.WriteMessageAsync(pipe.Writer, new PipePacket { Id = 1 }, cts.Token));
        Assert.Equal(0, pipe.Writer.UnflushedBytes);
        pipe.Writer.Complete();
        pipe.Reader.Complete();
    }

    [Fact]
    public async Task Pipe_PreCanceled_Read_Throws()
    {
        var pipe = new Pipe();
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => ScribePipeFraming.ReadMessageAsync<PipePacket>(pipe.Reader, cancellationToken: cts.Token));
        pipe.Writer.Complete();
        pipe.Reader.Complete();
    }

    [Fact]
    public async Task Pipe_Truncated_Frame_Throws_EndOfStream()
    {
        var pipe = new Pipe();
        await WriteRawAsync(pipe.Writer, new byte[] { 1, 0 });
        await pipe.Writer.CompleteAsync();

        await Assert.ThrowsAsync<EndOfStreamException>(
            () => ScribePipeFraming.ReadMessageAsync<PipePacket>(pipe.Reader));
        pipe.Reader.Complete();
    }

    [Fact]
    public async Task Pipe_Empty_Sequence_Ends()
    {
        var pipe = new Pipe();
        await pipe.Writer.CompleteAsync();

        var count = 0;
        await foreach (var _ in ScribePipeFraming.ReadMessagesAsync<PipePacket>(pipe.Reader))
        {
            count++;
        }
        pipe.Reader.Complete();

        Assert.Equal(0, count);
    }

    [Fact]
    public void Tagged_Wire_Layout_Is_Tag_Length_Payload()
    {
        var writer = new ArrayBufferWriter<byte>();
        ScribeTagged.Write(writer, new Dictionary<uint, ReadOnlyMemory<byte>>
        {
            [2] = new ReadOnlyMemory<byte>(new byte[] { 0xAA }),
        });

        Assert.Equal(
            new byte[] { 2, 0, 0, 0, 1, 0, 0, 0, 0xAA },
            writer.WrittenSpan.ToArray());
    }

    [Fact]
    public void Tagged_Roundtrip_Sorts_And_Skips_Unknown()
    {
        var writer = new ArrayBufferWriter<byte>();
        ScribeTagged.Write(writer, new Dictionary<uint, ReadOnlyMemory<byte>>
        {
            [9] = new ReadOnlyMemory<byte>(new byte[] { 9, 9 }),
            [2] = new ReadOnlyMemory<byte>(new byte[] { 1 }),
            [5] = new ReadOnlyMemory<byte>(new byte[] { 2, 3 }),
        });

        // Sorted on write: tag 2 comes first even though it was inserted second.
        Assert.Equal(2, writer.WrittenSpan[0]);

        var read = ScribeTagged.Read(writer.WrittenMemory, new HashSet<uint> { 2, 5 });
        Assert.Equal(2, read.Count);
        Assert.Equal(new byte[] { 1 }, read[2].ToArray());
        Assert.Equal(new byte[] { 2, 3 }, read[5].ToArray());
        Assert.False(read.ContainsKey(9));
    }

    [Fact]
    public void Tagged_TagZero_Throws_On_Write()
    {
        var writer = new ArrayBufferWriter<byte>();
        Assert.Throws<ArgumentException>(() => ScribeTagged.Write(writer, new Dictionary<uint, ReadOnlyMemory<byte>>
        {
            [0] = ReadOnlyMemory<byte>.Empty,
        }));
    }

    [Fact]
    public void Tagged_OutOfOrder_Throws_On_Read()
    {
        // tag 5 payload [01], then tag 2 payload [02]: not strictly increasing.
        var bytes = new byte[]
        {
            5, 0, 0, 0, 1, 0, 0, 0, 1,
            2, 0, 0, 0, 1, 0, 0, 0, 2,
        };
        Assert.Throws<FormatException>(
            () => ScribeTagged.Read(bytes, new HashSet<uint> { 2, 5 }));
    }

    [Fact]
    public void Tagged_Duplicate_Tag_Throws_On_Read()
    {
        var bytes = new byte[]
        {
            2, 0, 0, 0, 1, 0, 0, 0, 1,
            2, 0, 0, 0, 1, 0, 0, 0, 2,
        };
        Assert.Throws<FormatException>(
            () => ScribeTagged.Read(bytes, new HashSet<uint> { 2 }));
    }

    [Fact]
    public void Tagged_Truncated_Header_Throws_EndOfStream()
    {
        Assert.Throws<EndOfStreamException>(
            () => ScribeTagged.Read(new byte[] { 2, 0, 0 }, new HashSet<uint> { 2 }));
    }

    [Fact]
    public void Tagged_Truncated_Payload_Throws_EndOfStream()
    {
        // Header declares 5 payload bytes; only 1 is present.
        var bytes = new byte[] { 2, 0, 0, 0, 5, 0, 0, 0, 0xAA };
        Assert.Throws<EndOfStreamException>(
            () => ScribeTagged.Read(bytes, new HashSet<uint> { 2 }));
    }

    [Fact]
    public void Tagged_Empty_Message_Reads_Empty()
    {
        var read = ScribeTagged.Read(ReadOnlyMemory<byte>.Empty, new HashSet<uint>());
        Assert.Empty(read);
    }

    [Fact]
    public void SerializeTo_Matches_Serialize()
    {
        var packet = new PipePacket { Id = 77, Text = "buffer writer" };
        var writer = new ArrayBufferWriter<byte>();

        ScribeSerializer.SerializeTo(packet, writer);

        Assert.Equal(ScribeSerializer.Serialize(packet), writer.WrittenSpan.ToArray());
    }

    [Fact]
    public void SerializeTo_Invalid_Model_Leaves_Writer_Untouched()
    {
        var writer = new ArrayBufferWriter<byte>();
        Assert.Throws<ScribeSerializationException>(
            () => ScribeSerializer.SerializeTo(new NotAScribeModel(), writer));
        Assert.Equal(0, writer.WrittenCount);
    }

    [Fact]
    public void SerializeTo_Null_Destination_Throws()
    {
        Assert.Throws<ArgumentNullException>(
            () => ScribeSerializer.SerializeTo(new PipePacket(), null!));
    }

    [Fact]
    public void BaselinesMatch_Same_And_Reordered_Lines()
    {
        var baseline = ScribeDebug.DumpBaseline(typeof(BaselineDoc), typeof(BaselineShape));
        Assert.True(ScribeDebug.BaselinesMatch(baseline, baseline));

        var lines = baseline.Split('\n');
        Array.Reverse(lines);
        var reordered = string.Join("\n", lines);
        Assert.True(ScribeDebug.BaselinesMatch(baseline, reordered));
    }

    [Fact]
    public void BaselinesMatch_Changes_Are_Differences()
    {
        var baseline = ScribeDebug.DumpBaseline(typeof(BaselineDoc));
        var name = typeof(BaselineDoc).FullName!;

        var renumbered = baseline.Replace(name + ".Title: 0", name + ".Title: 7", StringComparison.Ordinal);
        Assert.False(ScribeDebug.BaselinesMatch(baseline, renumbered));

        var added = baseline + "\n" + name + ".Phantom: 5";
        Assert.False(ScribeDebug.BaselinesMatch(baseline, added));
    }

    [Fact]
    public void BaselinesMatch_Malformed_Throws()
    {
        Assert.Throws<ScribeSerializationException>(
            () => ScribeDebug.BaselinesMatch("this is not a baseline", "also not"));
    }
}
