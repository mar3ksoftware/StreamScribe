using StreamScribe.Chunk;
using StreamScribe.Stream;
using StreamScribe.Stream.Generic;

namespace StreamScribe.Tests.Stream;

public sealed class ScribeExtensionsTests
{
    private static IMutableStream NewStream() =>
        StreamBuilder.GetInstance().BuildMutableStream();

    private static IMutableStream Rewind(IMutableStream s)
    {
        s.MoveTo(0x00);
        return s;
    }

    [Fact]
    public void Endian_Dispatch_Matches_Legacy_Pairs()
    {
        var be = NewStream();
        be.WriteInt32(0x01020304, Endian.Big);
        be.WriteDouble(123.456, Endian.Big);
        Rewind(be);
        Assert.Equal(0x01020304, be.ReadInt32BigEndian());
        Assert.Equal(123.456, be.ReadDoubleBigEndian());

        var le = NewStream();
        le.WriteInt32(0x01020304, Endian.Little);
        le.WriteDouble(123.456, Endian.Little);
        Rewind(le);
        Assert.Equal(0x01020304, le.ReadInt32LittleEndian());
        Assert.Equal(123.456, le.ReadDoubleLittleEndian());

        // Endian-parameter reads decode the same bytes identically.
        var be2 = NewStream();
        be2.WriteInt32BigEndian(0x01020304);
        be2.MoveTo(0x00);
        Assert.Equal(0x01020304, be2.ReadInt32(Endian.Big));

        var le2 = NewStream();
        le2.WriteInt32LittleEndian(0x01020304);
        le2.MoveTo(0x00);
        Assert.Equal(0x01020304, le2.ReadInt32(Endian.Little));
    }

    [Fact]
    public void Native_Matches_Host_Order()
    {
        var s = NewStream();
        s.WriteNative(123456);
        s.WriteNative(98765432109876543UL);
        Rewind(s);
        Assert.Equal(123456, s.ReadInt32Native());
        Assert.Equal(98765432109876543UL, s.ReadUInt64Native());
    }

    [Theory]
    [InlineData(0u)]
    [InlineData(1u)]
    [InlineData(0xFFFFFFu)]
    [InlineData(0x123456u)]
    public void UInt24_Roundtrips_Both_Endians(uint value)
    {
        foreach (var endian in new[] { Endian.Big, Endian.Little })
        {
            var s = NewStream();
            s.WriteUInt24(value, endian);
            Rewind(s);
            Assert.Equal(value, s.ReadUInt24(endian));
        }
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(0x7FFFFF)]
    [InlineData(-0x800000)]
    public void Int24_Roundtrips_Both_Endians(int value)
    {
        foreach (var endian in new[] { Endian.Big, Endian.Little })
        {
            var s = NewStream();
            s.WriteInt24(value, endian);
            Rewind(s);
            Assert.Equal(value, s.ReadInt24(endian));
        }
    }

    [Theory]
    [InlineData(0UL)]
    [InlineData(0xFFFFFFFFFFFFUL)]
    [InlineData(0x123456789ABCUL)]
    public void UInt48_Roundtrips_Both_Endians(ulong value)
    {
        foreach (var endian in new[] { Endian.Big, Endian.Little })
        {
            var s = NewStream();
            s.WriteUInt48(value, endian);
            Rewind(s);
            Assert.Equal(value, s.ReadUInt48(endian));
        }
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(int.MaxValue)]
    [InlineData(int.MinValue)]
    public void SevenBit_Int_Roundtrips(int value)
    {
        var s = NewStream();
        s.Write7BitEncodedInt(value);
        Rewind(s);
        Assert.Equal(value, s.Read7BitEncodedInt());
    }

    [Theory]
    [InlineData(0u)]
    [InlineData(127u)]
    [InlineData(128u)]
    [InlineData(uint.MaxValue)]
    public void VarUInt32_Roundtrips(uint value)
    {
        var s = NewStream();
        s.WriteVarUInt32(value);
        Rewind(s);
        Assert.Equal(value, s.ReadVarUInt32());
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(64)]
    [InlineData(-8192)]
    [InlineData(int.MaxValue)]
    [InlineData(int.MinValue)]
    public void VarInt32_ZigZag_Roundtrips(int value)
    {
        var s = NewStream();
        s.WriteVarInt32(value);
        Rewind(s);
        Assert.Equal(value, s.ReadVarInt32());
    }

    [Theory]
    [InlineData("")]
    [InlineData("hello")]
    [InlineData("protocol v2")]
    public void Prefixed_Strings_Roundtrip(string value)
    {
        var s = NewStream();
        s.WriteStringU8(value).WriteStringU16(value).WriteStringU32(value);
        Rewind(s);
        Assert.Equal(value, s.ReadStringU8());
        Assert.Equal(value, s.ReadStringU16());
        Assert.Equal(value, s.ReadStringU32());
    }

    [Fact]
    public void Primitives_Roundtrip()
    {
        var s = NewStream();
        var guid = Guid.NewGuid();
        var utc = new DateTime(2026, 6, 1, 12, 0, 0, DateTimeKind.Utc);
        s.WriteBoolean(true).WriteBoolean(false)
         .WriteGuid(guid)
         .WriteDateTimeUtc(utc)
         .WriteHalf((Half)1.5f);
        Rewind(s);
        Assert.True(s.ReadBoolean());
        Assert.False(s.ReadBoolean());
        Assert.Equal(guid, s.ReadGuid());
        Assert.Equal(utc, s.ReadDateTimeUtc());
        Assert.Equal((Half)1.5f, s.ReadHalf());
    }

    [Fact]
    public void Try_Read_Returns_False_At_End()
    {
        var s = NewStream();
        Assert.False(s.TryReadUInt8(out _));
        s.WriteUInt8(0xAB);
        Rewind(s);
        Assert.True(s.TryReadUInt8(out var v));
        Assert.Equal(0xAB, v);
        Assert.False(s.TryReadUInt8(out _));
    }

    [Fact]
    public void Padding_Align_Skip_Work()
    {
        var s = NewStream();
        s.WriteUInt8(0x01).WritePadding(3).WriteUInt8(0xFF);
        Rewind(s);
        Assert.Equal(0x01, s.ReadUInt8());
        s.SkipBytes(3);
        Assert.Equal(0xFF, s.ReadUInt8());

        var a = NewStream();
        for (var i = 0; i < 8; i++) a.WriteUInt8((byte)i);
        a.MoveTo(1); // position 1, next 4-boundary is 4
        var skipped = ((IReadContext)a).AlignRead(4);
        Assert.Equal(3, skipped);
        Assert.Equal(4, a.Position);
    }

    [Fact]
    public void Slice_AsStream_Crc32_Work()
    {
        var s = NewStream();
        for (var i = 0; i < 10; i++) s.WriteUInt8((byte)i);
        var slice = s.Slice(2, 4);
        Assert.Equal(new byte[] { 2, 3, 4, 5 }, slice.ToArray());

        using var stream = s.AsStream();
        Assert.Equal(10, stream.Length);

        var e1 = NewStream();
        var e2 = NewStream();
        for (var i = 0; i < 16; i++) { e1.WriteUInt8((byte)i); e2.WriteUInt8((byte)i); }
        Assert.Equal(e1.Crc32(), e2.Crc32());

        e2.MoveTo(0x00);
        e2.WriteUInt8(0xFF);
        Assert.NotEqual(e1.Crc32(), e2.Crc32());
    }

    [Fact]
    public void Stream_Exposes_Length_Position_Remaining()
    {
        var s = NewStream();
        Assert.Equal(0, s.Length);
        s.WriteUInt16LittleEndian(0x1234);
        Assert.Equal(2, s.Length);
        Assert.Equal(2, s.Position);
        Assert.Equal(0, s.Remaining);
        s.MoveTo(0);
        Assert.Equal(0, s.Position);
        Assert.Equal(2, s.Remaining);
    }

    [Fact]
    public void Chunker_ZeroCopy_Slices_Share_Memory()
    {
        var source = Enumerable.Range(0, 100).Select(i => (byte)i).ToArray();
        var chunks = MemoryPartitioner.GenerateChunks(30, (ReadOnlyMemory<byte>)source).ToList();
        Assert.Equal(4, chunks.Count);
        Assert.Equal(90, chunks[3].Position);
        Assert.Equal(source[95], chunks[3].Data.Span[5]);
    }

    [Fact]
    public void Crc32C_Matches_Known_Vector()
    {
        var s = NewStream();
        foreach (var digit in "123456789"u8)
        {
            s.WriteUInt8(digit);
        }
        Assert.Equal(0xE3069283u, s.Crc32C());
        Assert.NotEqual(s.Crc32(), s.Crc32C());
    }

    [Fact]
    public void Span_Helpers_Work()
    {
        var s = NewStream();
        s.WriteBytes(new byte[] { 1, 2, 3 });
        Rewind(s);

        Span<byte> buf = stackalloc byte[5];
        Assert.Equal(3, s.ReadInto(buf));
        Assert.Equal(new byte[] { 1, 2, 3 }, buf[..3].ToArray());

        Rewind(s);
        Span<byte> exact = stackalloc byte[3];
        s.ReadExactly(exact);
        Assert.Equal(new byte[] { 1, 2, 3 }, exact.ToArray());
        Assert.Throws<EndOfStreamException>(() => s.ReadExactly(stackalloc byte[3]));

        s.MoveTo(s.Length);
        s.WriteSpan(new byte[] { 4, 5 });
        Assert.Equal(new byte[] { 1, 2, 3, 4, 5 }, s.ToArray());
    }
}
