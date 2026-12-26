using System.Buffers;
using StreamScribe.Serialization;

namespace StreamScribe.Tests.Serialization;

// Span-path tests (3.0): SerializeTo/Serialize parity through the pooled buffer
// writer (including growth past the initial pooled capacity), destination
// atomicity on failure, sliced-memory deserialization, and truncation errors.
[ScribeSerializable]
internal sealed partial class SpanPacket
{
    [ScribeField(0)] public int Id { get; set; }

    [ScribeField(1)] public string Name { get; set; } = "";

    [ScribeField(2)] public double[] Values { get; set; } = [];

    [ScribeField(3)] public byte[] Blob { get; set; } = [];
}

[ScribeSerializable]
internal sealed partial class SpanOuterPacket
{
    [ScribeField(0)] public SpanPacket Inner { get; set; } = new SpanPacket();

    [ScribeField(1)] public int Tail { get; set; }
}

// Deliberately NOT partial: no generated code exists for this type, so a
// generated outer model must serialize it through the span-cursor fallback.
[ScribeSerializable]
internal sealed class SpanPlainInner
{
    [ScribeField(0)] public int X { get; set; }

    [ScribeField(1)] public string Y { get; set; } = "";
}

[ScribeSerializable]
internal sealed partial class SpanOuterPlainPacket
{
    [ScribeField(0)] public SpanPlainInner Inner { get; set; } = new SpanPlainInner();

    [ScribeField(1)] public int Tail { get; set; }
}

public sealed class ScribeSpanPathTests
{
    private static SpanPacket MakePacket(int blobSize)
    {
        var blob = new byte[blobSize];
        for (var i = 0; i < blob.Length; i++)
        {
            blob[i] = (byte)(i % 251);
        }

        return new SpanPacket
        {
            Id = 42,
            Name = "span-path",
            Values = [1.5, -2.25, 3.125],
            Blob = blob
        };
    }

    [Fact]
    public void SerializeTo_Matches_Serialize_And_Roundtrips()
    {
        // 100 KB forces the pooled staging buffer to grow several times.
        var value = MakePacket(100_000);
        var bytes = ScribeSerializer.Serialize(value);

        var writer = new ArrayBufferWriter<byte>();
        ScribeSerializer.SerializeTo(value, writer);

        Assert.Equal(bytes, writer.WrittenSpan.ToArray());

        var back = ScribeSerializer.Deserialize<SpanPacket>(writer.WrittenMemory);
        Assert.Equal(42, back.Id);
        Assert.Equal("span-path", back.Name);
        Assert.Equal(value.Values, back.Values);
        Assert.Equal(value.Blob, back.Blob);
    }

    [Fact]
    public void SerializeTo_Leaves_Destination_Untouched_On_Failure()
    {
        var writer = new ArrayBufferWriter<byte>();

        Assert.Throws<ScribeSerializationException>(
            () => ScribeSerializer.SerializeTo<SpanPacket>(null!, writer));

        Assert.Equal(0, writer.WrittenCount);
    }

    [Fact]
    public void Deserialize_From_Sliced_Memory()
    {
        var value = MakePacket(512);
        var bytes = ScribeSerializer.Serialize(value);

        var buffer = new byte[16 + bytes.Length];
        bytes.CopyTo(buffer, 16);

        var back = ScribeSerializer.Deserialize<SpanPacket>(buffer.AsMemory(16));
        Assert.Equal(42, back.Id);
        Assert.Equal(value.Blob, back.Blob);
    }

    [Fact]
    public void Deserialize_Truncated_Memory_Throws_EndOfStream()
    {
        var bytes = ScribeSerializer.Serialize(MakePacket(64));

        Assert.Throws<EndOfStreamException>(
            () => ScribeSerializer.Deserialize<SpanPacket>(bytes.AsMemory(0, bytes.Length - 1)));
    }

    [Fact]
    public void SerializeTo_ShortSpanWriter_Still_Roundtrips()
    {
        // A writer that hands out spans shorter than requested must still get
        // correct bytes (the serializer falls back to staged writing).
        var value = MakePacket(4096);
        var writer = new ShortSpanWriter(maxSpan: 8);

        ScribeSerializer.SerializeTo(value, writer);

        var back = ScribeSerializer.Deserialize<SpanPacket>(writer.WrittenArray);
        Assert.Equal(value.Id, back.Id);
        Assert.Equal(value.Name, back.Name);
        Assert.Equal(value.Values, back.Values);
        Assert.Equal(value.Blob, back.Blob);
    }

    [Fact]
    public void Serialize_LongUnicodeString_Roundtrips()
    {
        // >256 UTF-8 bytes of multi-byte characters: exercises the direct-span
        // and pooled UTF-8 payload paths (prefix is VarUInt32 by default).
        var value = MakePacket(16);
        value.Name = new string('é', 600) + "σρζ";

        var bytes = ScribeSerializer.Serialize(value);
        var back = ScribeSerializer.Deserialize<SpanPacket>(bytes);

        Assert.Equal(value.Name, back.Name);
        Assert.Equal(value.Blob, back.Blob);
    }

    [Fact]
    public void Generated_SpanEntryPoints_Match_ScribeSerializer()
    {
        // Source-generated ScribeSerialize/ScribeSerializeTo/ScribeDeserialize
        // run over the span contexts and stay byte-identical to the plans.
        var value = MakePacket(4096);
        var expected = ScribeSerializer.Serialize(value);

        Assert.Equal(expected, value.ScribeSerialize());

        var writer = new ArrayBufferWriter<byte>();
        value.ScribeSerializeTo(writer);
        Assert.Equal(expected, writer.WrittenSpan.ToArray());

        var back = SpanPacket.ScribeDeserialize(expected);
        Assert.Equal(value.Id, back.Id);
        Assert.Equal(value.Name, back.Name);
        Assert.Equal(value.Values, back.Values);
        Assert.Equal(value.Blob, back.Blob);

        var sliced = new byte[3 + expected.Length];
        expected.CopyTo(sliced, 3);
        var backMemory = SpanPacket.ScribeDeserializeMemory(sliced.AsMemory(3));
        Assert.Equal(value.Id, backMemory.Id);
        Assert.Equal(value.Blob, backMemory.Blob);
    }

    [Fact]
    public void SerializeToSpan_Roundtrips_And_Reports_Length()
    {
        var value = MakePacket(4096);
        var expected = ScribeSerializer.Serialize(value);

        var buffer = new byte[expected.Length + 16];
        var written = ScribeSerializer.SerializeToSpan(value, buffer.AsSpan());

        Assert.Equal(expected.Length, written);
        Assert.Equal(expected, buffer.AsSpan(0, written).ToArray());

        var back = ScribeSerializer.Deserialize<SpanPacket>(buffer.AsSpan(0, written));
        Assert.Equal(value.Id, back.Id);
        Assert.Equal(value.Blob, back.Blob);
    }

    [Fact]
    public void SerializeToSpan_TooSmall_Throws_And_Try_Returns_False()
    {
        var value = MakePacket(64);

        Assert.Throws<ArgumentException>(
            () => ScribeSerializer.SerializeToSpan(value, new byte[4].AsSpan()));

        var ok = ScribeSerializer.TrySerializeToSpan(value, new byte[4].AsSpan(), out var written);
        Assert.False(ok);
        Assert.Equal(0, written);
    }

    [Fact]
    public void GetSerializedSize_Matches_Serialize()
    {
        var value = MakePacket(4096);

        Assert.Equal(ScribeSerializer.Serialize(value).Length, ScribeSerializer.GetSerializedSize(value));
    }

    [Fact]
    public void Deserialize_From_Sliced_Span()
    {
        var value = MakePacket(512);
        var bytes = ScribeSerializer.Serialize(value);

        var buffer = new byte[16 + bytes.Length];
        bytes.CopyTo(buffer, 16);

        var back = ScribeSerializer.Deserialize<SpanPacket>(buffer.AsSpan(16));
        Assert.Equal(value.Id, back.Id);
        Assert.Equal(value.Blob, back.Blob);
    }

    [Fact]
    public void Generated_SerializeToSpan_And_DeserializeSpan_Roundtrip()
    {
        var value = MakePacket(4096);
        var expected = ScribeSerializer.Serialize(value);

        var buffer = new byte[expected.Length];
        var written = value.ScribeSerializeToSpan(buffer.AsSpan());

        Assert.Equal(expected.Length, written);
        Assert.Equal(expected, buffer);

        var back = SpanPacket.ScribeDeserializeSpan(buffer.AsSpan(0, written));
        Assert.Equal(value.Id, back.Id);
        Assert.Equal(value.Blob, back.Blob);
    }

    [Fact]
    public void Generated_SpanCursor_Nested_Generated_Roundtrip()
    {
        // Outer generated span-cursor code calls the nested generated
        // span-cursor writer directly (no ScribeSerializer hop).
        var value = new SpanOuterPacket { Inner = MakePacket(64), Tail = -7 };
        var expected = ScribeSerializer.Serialize(value);

        var buffer = new byte[expected.Length];
        var written = value.ScribeSerializeToSpan(buffer.AsSpan());

        Assert.Equal(expected.Length, written);
        Assert.Equal(expected, buffer);

        var back = SpanOuterPacket.ScribeDeserializeSpan(buffer.AsSpan(0, written));
        Assert.Equal(-7, back.Tail);
        Assert.Equal(42, back.Inner.Id);
        Assert.Equal("span-path", back.Inner.Name);
        Assert.Equal(value.Inner.Blob, back.Inner.Blob);
    }

    [Fact]
    public void Generated_SpanCursor_Nested_Plain_Fallback_Roundtrip()
    {
        // SpanPlainInner has no generated code: the outer span-cursor writer
        // must fall back to ScribeSerializer over the cursor, byte-identical
        // to the reflection serialization of the whole graph.
        var value = new SpanOuterPlainPacket
        {
            Inner = new SpanPlainInner { X = 5, Y = "plain" },
            Tail = 9,
        };
        var expected = ScribeSerializer.Serialize(value);

        var buffer = new byte[expected.Length];
        var written = value.ScribeSerializeToSpan(buffer.AsSpan());

        Assert.Equal(expected.Length, written);
        Assert.Equal(expected, buffer);

        var back = SpanOuterPlainPacket.ScribeDeserializeSpan(buffer.AsSpan(0, written));
        Assert.Equal(9, back.Tail);
        Assert.Equal(5, back.Inner.X);
        Assert.Equal("plain", back.Inner.Y);
    }

    private sealed class ShortSpanWriter(int maxSpan) : IBufferWriter<byte>
    {
        private byte[] _buffer = new byte[64];
        private int _written;

        internal byte[] WrittenArray => _buffer.AsSpan(0, _written).ToArray();

        public Span<byte> GetSpan(int sizeHint = 0)
        {
            var wanted = Math.Min(Math.Max(sizeHint, 1), maxSpan);
            EnsureCapacity(wanted);
            return _buffer.AsSpan(_written, wanted);
        }

        public Memory<byte> GetMemory(int sizeHint = 0)
        {
            var wanted = Math.Min(Math.Max(sizeHint, 1), maxSpan);
            EnsureCapacity(wanted);
            return _buffer.AsMemory(_written, wanted);
        }

        public void Advance(int count)
        {
            if ((uint)count > (uint)maxSpan)
            {
                throw new ArgumentOutOfRangeException(nameof(count), "Advance exceeds the span handed out by GetSpan.");
            }

            _written += count;
        }

        private void EnsureCapacity(int needed)
        {
            if (_written + needed <= _buffer.Length)
            {
                return;
            }

            var bigger = new byte[Math.Max(_buffer.Length * 2, _written + needed)];
            _buffer.AsSpan(0, _written).CopyTo(bigger);
            _buffer = bigger;
        }
    }
}
