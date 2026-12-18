using StreamScribe.Serialization;
using StreamScribe.Stream.Generic;

namespace StreamScribe.Tests.Serialization;

// Framing tests: whole models go over a Stream as length-prefixed frames and
// come back in order; hostile lengths are rejected; a clean EOF ends the loop.
[ScribeSerializable]
internal sealed partial class FramedPacket
{
    [ScribeField(0)] public int Id { get; set; }

    [ScribeField(1)] public string Text { get; set; } = "";
}

public sealed class ScribeFramingTests
{
    [Fact]
    public async Task Messages_Roundtrip_In_Order()
    {
        using var stream = new MemoryStream();
        await ScribeFraming.WriteMessageAsync(stream, new FramedPacket { Id = 1, Text = "one" });
        await ScribeFraming.WriteMessageAsync(stream, new FramedPacket { Id = 2, Text = "two" });
        await ScribeFraming.WriteMessageAsync(stream, new FramedPacket { Id = 3, Text = "" });
        stream.Position = 0;

        var received = new List<FramedPacket>();
        await foreach (var packet in ScribeFraming.ReadMessagesAsync<FramedPacket>(stream))
        {
            received.Add(packet);
        }

        Assert.Equal(3, received.Count);
        Assert.Equal(1, received[0].Id);
        Assert.Equal("one", received[0].Text);
        Assert.Equal(2, received[1].Id);
        Assert.Equal("two", received[1].Text);
        Assert.Equal(3, received[2].Id);
        Assert.Equal("", received[2].Text);
    }

    [Fact]
    public async Task Single_Message_Reads_Back()
    {
        using var stream = new MemoryStream();
        await ScribeFraming.WriteMessageAsync(stream, new FramedPacket { Id = 9, Text = "nine" });
        stream.Position = 0;

        var back = await ScribeFraming.ReadMessageAsync<FramedPacket>(stream);
        Assert.Equal(9, back.Id);
        Assert.Equal("nine", back.Text);
    }

    [Fact]
    public async Task Empty_Stream_Ends_Sequence()
    {
        using var stream = new MemoryStream();
        var count = 0;
        await foreach (var _ in ScribeFraming.ReadMessagesAsync<FramedPacket>(stream))
        {
            count++;
        }

        Assert.Equal(0, count);
    }

    [Fact]
    public async Task Hostile_Length_Is_Rejected()
    {
        using var stream = new MemoryStream();
        stream.WriteByte(0xFF);
        stream.WriteByte(0xFF);
        stream.WriteByte(0xFF);
        stream.WriteByte(0xFF);
        stream.Position = 0;

        await Assert.ThrowsAsync<ScribeSerializationException>(
            () => ScribeFraming.ReadMessageAsync<FramedPacket>(stream));
    }

    [Fact]
    public async Task U8_Single_Message_Roundtrips_With_One_Byte_Header()
    {
        var framing = new ScribeFramingOptions { LengthPrefix = ScribeFrameLengthPrefix.U8 };
        var packet = new FramedPacket { Id = 7, Text = "seven" };
        var payloadLength = ScribeSerializer.Serialize(packet).Length;
        using var stream = new MemoryStream();
        await ScribeFraming.WriteMessageAsync(stream, packet, framing);
        Assert.Equal(payloadLength + 1, stream.Length);
        stream.Position = 0;
        Assert.Equal(payloadLength, stream.ReadByte());
        stream.Position = 0;

        var back = await ScribeFraming.ReadMessageAsync<FramedPacket>(stream, null, framing);
        Assert.Equal(7, back.Id);
        Assert.Equal("seven", back.Text);
    }

    [Fact]
    public async Task U8_Write_Overflow_Throws()
    {
        var framing = new ScribeFramingOptions { LengthPrefix = ScribeFrameLengthPrefix.U8 };
        using var stream = new MemoryStream();
        await Assert.ThrowsAsync<ScribeSerializationException>(
            () => ScribeFraming.WriteMessageAsync(stream, new FramedPacket { Id = 1, Text = new string('x', 300) }, framing));
        Assert.Equal(0, stream.Length);
    }

    [Fact]
    public async Task U16_BigEndian_Roundtrips_With_Two_Byte_Header()
    {
        var framing = new ScribeFramingOptions { LengthPrefix = ScribeFrameLengthPrefix.U16, Endian = Endian.Big };
        var packet = new FramedPacket { Id = 8, Text = new string('y', 300) };
        var payloadLength = ScribeSerializer.Serialize(packet).Length;
        Assert.True(payloadLength > 255);
        using var stream = new MemoryStream();
        await ScribeFraming.WriteMessageAsync(stream, packet, framing);
        Assert.Equal(payloadLength + 2, stream.Length);
        var bytes = stream.ToArray();
        Assert.Equal((byte)(payloadLength >> 8), bytes[0]);
        Assert.Equal((byte)payloadLength, bytes[1]);
        stream.Position = 0;

        var back = await ScribeFraming.ReadMessageAsync<FramedPacket>(stream, null, framing);
        Assert.Equal(8, back.Id);
        Assert.Equal(packet.Text, back.Text);
    }

    [Fact]
    public async Task U16_Write_Overflow_Throws()
    {
        var framing = new ScribeFramingOptions { LengthPrefix = ScribeFrameLengthPrefix.U16 };
        using var stream = new MemoryStream();
        await Assert.ThrowsAsync<ScribeSerializationException>(
            () => ScribeFraming.WriteMessageAsync(stream, new FramedPacket { Id = 1, Text = new string('x', 70_000) }, framing));
        Assert.Equal(0, stream.Length);
    }

    [Fact]
    public async Task U16LittleEndian_Messages_Roundtrip_In_Order()
    {
        var framing = new ScribeFramingOptions { LengthPrefix = ScribeFrameLengthPrefix.U16, Endian = Endian.Little };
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
        Assert.Equal("one", received[0].Text);
        Assert.Equal("two", received[1].Text);
    }

    [Fact]
    public async Task U16_Truncated_Header_Throws()
    {
        var framing = new ScribeFramingOptions { LengthPrefix = ScribeFrameLengthPrefix.U16 };
        using var stream = new MemoryStream();
        stream.WriteByte(0x01);
        stream.Position = 0;

        await Assert.ThrowsAsync<EndOfStreamException>(
            () => ScribeFraming.ReadMessageAsync<FramedPacket>(stream, null, framing));
    }
}
