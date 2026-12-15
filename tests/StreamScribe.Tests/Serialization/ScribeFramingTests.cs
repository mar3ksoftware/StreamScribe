using StreamScribe.Serialization;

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
}
