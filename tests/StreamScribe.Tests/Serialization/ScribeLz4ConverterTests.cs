using System.Reflection;
using StreamScribe.Serialization;
using StreamScribe.Stream;
using StreamScribe.Stream.Generic;

namespace StreamScribe.Tests.Serialization;

// LZ4 converter tests: payloads round-trip on both backends; the block codec
// matches reference LZ4 vectors (cross-checked against lz4js); malformed and
// over-limit inputs are rejected.
[ScribeSerializable]
internal sealed partial class Lz4Packet
{
    [ScribeField(0)] public int Id { get; set; }

    [ScribeField(1)]
    [ScribeConverter(typeof(ScribeLz4Converter))]
    public byte[] Payload { get; set; } = [];
}

public sealed class ScribeLz4ConverterTests
{
    private static byte[] GeneratedBytes<T>(T value)
    {
        using var stream = StreamBuilder.CreateMutable();
        typeof(T).GetMethod("ScribeWriteTo", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public)!
            .Invoke(value, new object[] { stream });
        return stream.ToArraySafe();
    }

    [Fact]
    public void Payload_Roundtrips_On_Both_Backends()
    {
        var payload = new byte[4096];
        for (var i = 0; i < payload.Length; i++)
        {
            payload[i] = (byte)(i % 16);
        }

        var value = new Lz4Packet { Id = 7, Payload = payload };
        var reflection = ScribeSerializer.Serialize(value);
        Assert.Equal(reflection, GeneratedBytes(value));

        var back = ScribeSerializer.Deserialize<Lz4Packet>(reflection);
        Assert.Equal(7, back.Id);
        Assert.Equal(payload, back.Payload);
    }

    [Fact]
    public void Empty_Payload_Stays_Empty()
    {
        var value = new Lz4Packet { Id = 1, Payload = [] };
        var bytes = ScribeSerializer.Serialize(value);
        var back = ScribeSerializer.Deserialize<Lz4Packet>(bytes);
        Assert.Equal(1, back.Id);
        Assert.Empty(back.Payload);
    }

    [Fact]
    public void Incompressible_Payload_Roundtrips()
    {
        var payload = new byte[2048];
        new Random(1234).NextBytes(payload);

        var value = new Lz4Packet { Id = 3, Payload = payload };
        var bytes = ScribeSerializer.Serialize(value);
        var back = ScribeSerializer.Deserialize<Lz4Packet>(bytes);
        Assert.Equal(payload, back.Payload);
    }

    [Fact]
    public void Highly_Compressible_Payload_Shrinks()
    {
        var value = new Lz4Packet { Id = 5, Payload = new byte[4096] };
        var bytes = ScribeSerializer.Serialize(value);
        Assert.True(bytes.Length < 128, $"Expected a small encoding, got {bytes.Length} bytes.");
    }

    [Fact]
    public void Encode_Matches_Reference_Block_For_Repeated_Byte()
    {
        var payload = new byte[1000];
        Array.Fill(payload, (byte)'a');
        var block = ScribeLz4Block.Encode(payload);
        Assert.Equal(Convert.FromHexString("1f610100ffffffd2506161616161"), block);
    }

    [Fact]
    public void Decode_Reference_Block_For_Repeated_Byte()
    {
        var block = Convert.FromHexString("1f610100ffffffd2506161616161");
        var decoded = ScribeLz4Block.Decode(block, 1000);
        Assert.Equal(1000, decoded.Length);
        Assert.All(decoded, b => Assert.Equal((byte)'a', b));
    }

    [Fact]
    public void Decode_Reference_Block_For_Text()
    {
        const string unit = "Hello, World! Hello, World! Hello, StreamScribe! ";
        var block = Convert.FromHexString(
            "ef48656c6c6f2c20576f726c6421200e0002cf53747265616d5363726962652300040a3f000f310058506962652120");
        var decoded = ScribeLz4Block.Decode(block, 196);
        Assert.Equal(unit + unit + unit + unit, System.Text.Encoding.UTF8.GetString(decoded));
    }

    [Fact]
    public void Truncated_Block_Throws()
    {
        var block = Convert.FromHexString("1f610100ffffffd2506161616161");
        Assert.Throws<ScribeSerializationException>(() => ScribeLz4Block.Decode(block[..^1], 1000));
    }

    [Fact]
    public void Bad_Match_Offset_Throws()
    {
        var block = Convert.FromHexString("1f610100ffffffd2506161616161");
        block[2] = 0xFF;
        block[3] = 0xFF;
        Assert.Throws<ScribeSerializationException>(() => ScribeLz4Block.Decode(block, 1000));
    }

    [Fact]
    public void Length_Mismatch_Throws()
    {
        var block = Convert.FromHexString("1f610100ffffffd2506161616161");
        Assert.Throws<ScribeSerializationException>(() => ScribeLz4Block.Decode(block, 999));
    }

    [Fact]
    public void Declared_Original_Length_Over_Limit_Throws()
    {
        using var stream = StreamBuilder.CreateMutable();
        stream.WriteVarUInt32((uint)int.MaxValue);
        stream.WriteVarUInt32(0);
        using var read = StreamBuilder.CreateImmutable(stream.ToArraySafe());
        Assert.Throws<ScribeSerializationException>(
            () => new ScribeLz4Converter().Read(read, new ScribeFieldAttribute(0), Endian.Little));
    }

    [Fact]
    public void Declared_Compressed_Length_Over_Limit_Throws()
    {
        using var stream = StreamBuilder.CreateMutable();
        stream.WriteVarUInt32(10);
        stream.WriteVarUInt32((uint)int.MaxValue);
        using var read = StreamBuilder.CreateImmutable(stream.ToArraySafe());
        Assert.Throws<ScribeSerializationException>(
            () => new ScribeLz4Converter().Read(read, new ScribeFieldAttribute(0), Endian.Little));
    }
}
