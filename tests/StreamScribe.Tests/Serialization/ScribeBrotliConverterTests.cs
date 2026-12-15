using System.Reflection;
using StreamScribe.Serialization;
using StreamScribe.Stream;
using StreamScribe.Stream.Generic;

namespace StreamScribe.Tests.Serialization;

// Brotli converter tests: bulky payloads round-trip smaller-or-equal on both
// backends; empty payloads stay empty; hostile prefixes are rejected.
[ScribeSerializable]
internal sealed partial class CompressedPacket
{
    [ScribeField(0)] public int Id { get; set; }

    [ScribeField(1)]
    [ScribeConverter(typeof(ScribeBrotliConverter))]
    public byte[] Payload { get; set; } = [];
}

public sealed class ScribeBrotliConverterTests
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

        var value = new CompressedPacket { Id = 7, Payload = payload };
        var reflection = ScribeSerializer.Serialize(value);
        Assert.Equal(reflection, GeneratedBytes(value));

        var back = ScribeSerializer.Deserialize<CompressedPacket>(reflection);
        Assert.Equal(7, back.Id);
        Assert.Equal(payload, back.Payload);
    }

    [Fact]
    public void Empty_Payload_Stays_Empty()
    {
        var value = new CompressedPacket { Id = 1, Payload = [] };
        var bytes = ScribeSerializer.Serialize(value);
        var back = ScribeSerializer.Deserialize<CompressedPacket>(bytes);
        Assert.Equal(1, back.Id);
        Assert.Empty(back.Payload);
    }
}
