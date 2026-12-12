using StreamScribe.Serialization;
using StreamScribe.Stream;
using StreamScribe.Stream.Generic;

namespace StreamScribe.Tests.Serialization;

public sealed class ScribeSerializerTests
{
    [ScribeSerializable]
    private sealed class PrimitivesPacket
    {
        [ScribeField(0)] public byte U8 { get; set; }
        [ScribeField(1)] public sbyte I8 { get; set; }
        [ScribeField(2)] public short I16 { get; set; }
        [ScribeField(3)] public ushort U16 { get; set; }
        [ScribeField(4)] public int I32 { get; set; }
        [ScribeField(5)] public uint U32 { get; set; }
        [ScribeField(6)] public long I64 { get; set; }
        [ScribeField(7)] public ulong U64 { get; set; }
        [ScribeField(8)] public float F32 { get; set; }
        [ScribeField(9)] public double F64 { get; set; }
        [ScribeField(10)] public bool Flag { get; set; }
        [ScribeField(11)] public char Glyph { get; set; }
        [ScribeField(12)] public Half H { get; set; }
        [ScribeField(13)] public Guid Id { get; set; }
        [ScribeField(14)] public DateTime When { get; set; }
    }

    [Fact]
    public void Primitives_Roundtrip()
    {
        var original = new PrimitivesPacket
        {
            U8 = 0xAB,
            I8 = -12,
            I16 = -32000,
            U16 = 65000,
            I32 = -123456789,
            U32 = 3000000000u,
            I64 = -987654321012345678L,
            U64 = 12345678901234567890UL,
            F32 = 1.5f,
            F64 = -123.456,
            Flag = true,
            Glyph = 'ß',
            H = (Half)2.5f,
            Id = Guid.NewGuid(),
            When = new DateTime(2026, 6, 1, 12, 0, 0, DateTimeKind.Utc),
        };

        var copy = ScribeSerializer.Deserialize<PrimitivesPacket>(ScribeSerializer.Serialize(original));

        Assert.Equal(original.U8, copy.U8);
        Assert.Equal(original.I8, copy.I8);
        Assert.Equal(original.I16, copy.I16);
        Assert.Equal(original.U16, copy.U16);
        Assert.Equal(original.I32, copy.I32);
        Assert.Equal(original.U32, copy.U32);
        Assert.Equal(original.I64, copy.I64);
        Assert.Equal(original.U64, copy.U64);
        Assert.Equal(original.F32, copy.F32);
        Assert.Equal(original.F64, copy.F64);
        Assert.Equal(original.Flag, copy.Flag);
        Assert.Equal(original.Glyph, copy.Glyph);
        Assert.Equal(original.H, copy.H);
        Assert.Equal(original.Id, copy.Id);
        Assert.Equal(original.When, copy.When);
    }

    [ScribeSerializable(DefaultEndian = Endian.Big)]
    private sealed class EndianPacket
    {
        [ScribeField(1)] public int Second { get; set; }

        [ScribeField(0, Endian = Endian.Little)] public int First { get; set; }
    }

    [Fact]
    public void Order_And_Endian_Are_Honored_On_The_Wire()
    {
        var original = new EndianPacket { First = 0x01020304, Second = 0x05060708 };

        var bytes = ScribeSerializer.Serialize(original);

        // First (little-endian override) then Second (big-endian class default).
        Assert.Equal(new byte[] { 0x04, 0x03, 0x02, 0x01, 0x05, 0x06, 0x07, 0x08 }, bytes);

        var copy = ScribeSerializer.Deserialize<EndianPacket>(new ReadOnlyMemory<byte>(bytes));
        Assert.Equal(original.First, copy.First);
        Assert.Equal(original.Second, copy.Second);
    }

    private enum Color : uint
    {
        Red = 1,
        Green = 2,
        Blue = 3,
    }

    [ScribeSerializable]
    private sealed class FormatPacket
    {
        [ScribeField(0, Format = ScribeFormat.UInt24)] public int Rgb { get; set; }

        [ScribeField(1, Format = ScribeFormat.VarInt32)] public int Delta { get; set; }

        [ScribeField(2, Format = ScribeFormat.VarUInt32)] public uint Count { get; set; }

        [ScribeField(3)] public Color Favorite { get; set; }
    }

    [Fact]
    public void Formats_And_Enums_Roundtrip_With_Compact_Wire_Size()
    {
        var original = new FormatPacket { Rgb = 0x123456, Delta = -1, Count = 300, Favorite = Color.Green };

        var bytes = ScribeSerializer.Serialize(original);

        // 3 (UInt24 LE) + 1 (ZigZag(-1) = 1) + 2 (VarUInt32(300)) + 4 (enum as UInt32 LE).
        Assert.Equal(10, bytes.Length);
        Assert.Equal(new byte[] { 0x56, 0x34, 0x12, 0x01, 0xAC, 0x02, 0x02, 0x00, 0x00, 0x00 }, bytes);

        var copy = ScribeSerializer.Deserialize<FormatPacket>(bytes);
        Assert.Equal(original.Rgb, copy.Rgb);
        Assert.Equal(original.Delta, copy.Delta);
        Assert.Equal(original.Count, copy.Count);
        Assert.Equal(original.Favorite, copy.Favorite);
    }

    [ScribeSerializable]
    private sealed class StringPacket
    {
        [ScribeField(0)] public string Default { get; set; } = "";

        [ScribeField(1, LengthPrefix = ScribeLengthPrefix.U8)] public string Tiny { get; set; } = "";

        [ScribeField(2, LengthPrefix = ScribeLengthPrefix.U16, Endian = Endian.Big)] public string Medium { get; set; } = "";

        [ScribeField(3, FixedLength = 8)] public string Tag { get; set; } = "";
    }

    [Fact]
    public void Strings_Roundtrip_All_Framings()
    {
        var original = new StringPacket
        {
            Default = "héllo wörld",
            Tiny = "abc",
            Medium = "",
            Tag = "0123456789-truncated",
        };

        var copy = ScribeSerializer.Deserialize<StringPacket>(ScribeSerializer.Serialize(original));

        Assert.Equal(original.Default, copy.Default);
        Assert.Equal(original.Tiny, copy.Tiny);
        Assert.Equal(original.Medium, copy.Medium);
        Assert.Equal("01234567", copy.Tag);
    }

    [ScribeSerializable]
    private sealed class CollectionPacket
    {
        [ScribeField(0)] public int[] Scores { get; set; } = Array.Empty<int>();

        [ScribeField(1)] public List<string> Names { get; set; } = new();

        [ScribeField(2)] public byte[] Blob { get; set; } = Array.Empty<byte>();

        [ScribeField(3, FixedLength = 3)] public int[] Triple { get; set; } = Array.Empty<int>();
    }

    [Fact]
    public void Collections_Roundtrip()
    {
        var original = new CollectionPacket
        {
            Scores = new[] { -1, 0, 42, int.MaxValue, int.MinValue },
            Names = new List<string> { "a", "", "xyz" },
            Blob = new byte[] { 1, 2, 3, 4, 5 },
            Triple = new[] { 7, 8, 9 },
        };

        var copy = ScribeSerializer.Deserialize<CollectionPacket>(ScribeSerializer.Serialize(original));

        Assert.Equal(original.Scores, copy.Scores);
        Assert.Equal(original.Names, copy.Names);
        Assert.Equal(original.Blob, copy.Blob);
        Assert.Equal(original.Triple, copy.Triple);
    }

    [Fact]
    public void Fixed_Count_Mismatch_Throws()
    {
        var bad = new CollectionPacket { Triple = new[] { 1, 2 } };
        Assert.Throws<ScribeSerializationException>(() => ScribeSerializer.Serialize(bad));
    }

    [ScribeSerializable]
    public struct Position
    {
        [ScribeField(0)] public float X { get; set; }

        [ScribeField(1)] public float Y { get; set; }
    }

    [ScribeSerializable]
    private sealed class NestedPacket
    {
        [ScribeField(0)] public int Id { get; set; }

        [ScribeField(1)] public Position At { get; set; }

        [ScribeField(2)] public List<Position> Trail { get; set; } = new();
    }

    [Fact]
    public void Nested_Types_And_Structs_Roundtrip()
    {
        var original = new NestedPacket
        {
            Id = 42,
            At = new Position { X = 1.5f, Y = -2.5f },
            Trail = new List<Position> { new() { X = 0, Y = 0 }, new() { X = 3, Y = 4 } },
        };

        var copy = ScribeSerializer.Deserialize<NestedPacket>(ScribeSerializer.Serialize(original));

        Assert.Equal(original.Id, copy.Id);
        Assert.Equal(original.At.X, copy.At.X);
        Assert.Equal(original.At.Y, copy.At.Y);
        Assert.Equal(2, copy.Trail.Count);
        Assert.Equal(3f, copy.Trail[1].X);
    }

    [ScribeSerializable]
    private sealed class FieldPacket
    {
        [ScribeField(0)] public int Health;

        [ScribeField(1)] private int Mana { get; set; }

        public int GetMana()
        {
            return Mana;
        }

        public void SetMana(int value)
        {
            Mana = value;
        }
    }

    [Fact]
    public void Fields_And_NonPublic_Members_Work()
    {
        var original = new FieldPacket { Health = 100 };
        original.SetMana(55);

        var copy = ScribeSerializer.Deserialize<FieldPacket>(ScribeSerializer.Serialize(original));

        Assert.Equal(100, copy.Health);
        Assert.Equal(55, copy.GetMana());
    }

    [Fact]
    public void Stream_Extensions_Roundtrip()
    {
        var original = new EndianPacket { First = 1, Second = 2 };

        using var stream = StreamBuilder.CreateMutable();
        stream.WriteObject(original);
        stream.MoveTo(0);
        var copy = stream.ReadObject<EndianPacket>();

        Assert.Equal(original.First, copy.First);
        Assert.Equal(original.Second, copy.Second);
    }

    private sealed class NotAnnotated
    {
        [ScribeField(0)] public int X { get; set; }
    }

    [ScribeSerializable]
    private sealed class DuplicateOrder
    {
        [ScribeField(0)] public int A { get; set; }

        [ScribeField(0)] public int B { get; set; }
    }

    [ScribeSerializable]
    private sealed class MissingOrder
    {
        [ScribeField] public int A { get; set; }
    }

    [ScribeSerializable]
    private sealed class UnsupportedType
    {
        [ScribeField(0)] public Dictionary<string, int> Lookup { get; set; } = new();
    }

    [ScribeSerializable]
    private sealed class NullNestedHolder
    {
        [ScribeField(0)] public NestedPacket? Child { get; set; }
    }

    [Fact]
    public void Invalid_Models_Throw_ScribeSerializationException()
    {
        using var s1 = StreamBuilder.CreateMutable();
        Assert.Throws<ScribeSerializationException>(() => ScribeSerializer.Serialize(new NotAnnotated(), s1));

        using var s2 = StreamBuilder.CreateMutable();
        Assert.Throws<ScribeSerializationException>(() => ScribeSerializer.Serialize(new DuplicateOrder(), s2));

        using var s3 = StreamBuilder.CreateMutable();
        Assert.Throws<ScribeSerializationException>(() => ScribeSerializer.Serialize(new MissingOrder(), s3));

        using var s4 = StreamBuilder.CreateMutable();
        Assert.Throws<ScribeSerializationException>(() => ScribeSerializer.Serialize(new UnsupportedType(), s4));
    }

    [Fact]
    public void Null_Nested_Member_Throws()
    {
        using var stream = StreamBuilder.CreateMutable();
        Assert.Throws<ScribeSerializationException>(() => stream.WriteObject(new NullNestedHolder()));
    }

    [Fact]
    public void Truncated_Input_Throws_EndOfStream()
    {
        var bytes = ScribeSerializer.Serialize(new EndianPacket { First = 1, Second = 2 });
        Assert.Throws<EndOfStreamException>(() => ScribeSerializer.Deserialize<EndianPacket>(bytes[..3]));
    }

    [ScribeSerializable]
    private sealed class FlagHeader
    {
        [ScribeField(0, BitWidth = 2)] public uint Kind { get; set; }

        [ScribeField(0, BitOffset = 2, BitWidth = 3)] public uint Flags { get; set; }

        [ScribeField(0, BitOffset = 5, BitWidth = 27)] public uint Length { get; set; }

        [ScribeField(1)] public byte Next { get; set; }
    }

    [Fact]
    public void Bit_Fields_Pack_Into_One_Unit_With_Exact_Wire_Bytes()
    {
        var original = new FlagHeader { Kind = 2, Flags = 5, Length = 0x123, Next = 0xFF };

        var bytes = ScribeSerializer.Serialize(original);

        // 2 | (5 << 2) | (0x123 << 5) = 0x2476, little-endian, then Next.
        Assert.Equal(new byte[] { 0x76, 0x24, 0x00, 0x00, 0xFF }, bytes);

        var copy = ScribeSerializer.Deserialize<FlagHeader>(bytes);
        Assert.Equal(original.Kind, copy.Kind);
        Assert.Equal(original.Flags, copy.Flags);
        Assert.Equal(original.Length, copy.Length);
        Assert.Equal(original.Next, copy.Next);
    }

    private enum Mode : byte
    {
        Off = 0,
        On = 1,
        Auto = 2,
    }

    [ScribeSerializable]
    private sealed class MixedBits
    {
        [ScribeField(0, BitWidth = 1)] public bool Enabled { get; set; }

        [ScribeField(0, BitOffset = 1, BitWidth = 2)] public Mode Mode { get; set; }

        [ScribeField(0, BitOffset = 3, BitWidth = 4)] public int Delta { get; set; }
    }

    [Fact]
    public void Bit_Fields_Support_Bool_Enum_And_Signed()
    {
        var original = new MixedBits { Enabled = true, Mode = Mode.Auto, Delta = -3 };

        var copy = ScribeSerializer.Deserialize<MixedBits>(ScribeSerializer.Serialize(original));

        Assert.True(copy.Enabled);
        Assert.Equal(Mode.Auto, copy.Mode);
        Assert.Equal(-3, copy.Delta);
    }

    [ScribeSerializable]
    private sealed class BigEndianBits
    {
        [ScribeField(0, Endian = Endian.Big, BitWidth = 10)] public uint High { get; set; }

        [ScribeField(0, Endian = Endian.Big, BitOffset = 10, BitWidth = 6)] public uint Low { get; set; }
    }

    [Fact]
    public void Bit_Groups_Honor_Endianness()
    {
        var original = new BigEndianBits { High = 0x2AA, Low = 0x15 };

        var bytes = ScribeSerializer.Serialize(original);

        // 10 + 6 bits = 16-bit unit: 0x2AA | (0x15 << 10) = 0x56AA, big-endian.
        Assert.Equal(new byte[] { 0x56, 0xAA }, bytes);

        var copy = ScribeSerializer.Deserialize<BigEndianBits>(bytes);
        Assert.Equal(original.High, copy.High);
        Assert.Equal(original.Low, copy.Low);
    }

    [ScribeSerializable]
    private sealed class OverlappingBits
    {
        [ScribeField(0, BitWidth = 4)] public uint A { get; set; }

        [ScribeField(0, BitOffset = 2, BitWidth = 4)] public uint B { get; set; }
    }

    [ScribeSerializable]
    private sealed class MixedRawAndBits
    {
        [ScribeField(0)] public uint Raw { get; set; }

        [ScribeField(0, BitWidth = 2)] public uint Kind { get; set; }
    }

    [ScribeSerializable]
    private sealed class WideBool
    {
        [ScribeField(0, BitWidth = 2)] public bool Flag { get; set; }
    }

    [ScribeSerializable]
    private sealed class OffsetWithoutWidth
    {
        [ScribeField(0, BitOffset = 2)] public uint Kind { get; set; }
    }

    [Fact]
    public void Invalid_Bit_Models_Throw()
    {
        using var s1 = StreamBuilder.CreateMutable();
        Assert.Throws<ScribeSerializationException>(() => ScribeSerializer.Serialize(new OverlappingBits(), s1));

        using var s2 = StreamBuilder.CreateMutable();
        Assert.Throws<ScribeSerializationException>(() => ScribeSerializer.Serialize(new MixedRawAndBits(), s2));

        using var s3 = StreamBuilder.CreateMutable();
        Assert.Throws<ScribeSerializationException>(() => ScribeSerializer.Serialize(new WideBool(), s3));

        using var s4 = StreamBuilder.CreateMutable();
        Assert.Throws<ScribeSerializationException>(() => ScribeSerializer.Serialize(new OffsetWithoutWidth(), s4));
    }

    [Fact]
    public void Bit_Field_Value_Overflow_Throws()
    {
        using var stream = StreamBuilder.CreateMutable();
        Assert.Throws<ScribeSerializationException>(
            () => ScribeSerializer.Serialize(new FlagHeader { Kind = 4, Flags = 0, Length = 0, Next = 0 }, stream));
    }

    [ScribeSerializable]
    private sealed class ExtraCodecsPacket
    {
        [ScribeField(0)] public TimeSpan Duration { get; set; }

        [ScribeField(1)] public DateTimeOffset Stamp { get; set; }

        [ScribeField(2)] public decimal Amount { get; set; }
    }

    [Fact]
    public void Extra_Codecs_Roundtrip()
    {
        var original = new ExtraCodecsPacket
        {
            Duration = TimeSpan.FromMilliseconds(12345.678),
            Stamp = new DateTimeOffset(2026, 6, 1, 12, 30, 0, TimeSpan.FromHours(2)),
            Amount = 123456.789m,
        };

        var copy = ScribeSerializer.Deserialize<ExtraCodecsPacket>(ScribeSerializer.Serialize(original));

        Assert.Equal(original.Duration, copy.Duration);
        Assert.Equal(original.Stamp, copy.Stamp);
        Assert.Equal(original.Amount, copy.Amount);
    }

    [ScribeSerializable]
    private sealed class CountedPacket
    {
        [ScribeField(0)] public byte BlobLength { get; set; }

        [ScribeField(1, CountFrom = nameof(BlobLength))] public byte[] Blob { get; set; } = Array.Empty<byte>();

        [ScribeField(2)] public ushort ItemCount { get; set; }

        [ScribeField(3, CountFrom = nameof(ItemCount))] public List<int> Items { get; set; } = new();
    }

    [Fact]
    public void CountFrom_Roundtrip_And_Mismatch_Throws()
    {
        var original = new CountedPacket
        {
            BlobLength = 3,
            Blob = new byte[] { 9, 8, 7 },
            ItemCount = 2,
            Items = new List<int> { -1, 42 },
        };

        var bytes = ScribeSerializer.Serialize(original);

        // No length prefixes on the wire: 1 + 3 + 2 + 8 = 14 bytes.
        Assert.Equal(14, bytes.Length);

        var copy = ScribeSerializer.Deserialize<CountedPacket>(bytes);
        Assert.Equal(original.Blob, copy.Blob);
        Assert.Equal(original.Items, copy.Items);

        var bad = new CountedPacket
        {
            BlobLength = 2,
            Blob = new byte[] { 9, 8, 7 },
            ItemCount = 0,
            Items = new List<int>(),
        };
        using var stream = StreamBuilder.CreateMutable();
        Assert.Throws<ScribeSerializationException>(() => ScribeSerializer.Serialize(bad, stream));
    }

    [ScribeSerializable]
    private sealed class V1Packet
    {
        [ScribeField(0)] public int Id { get; set; }
    }

    [ScribeSerializable]
    private sealed class V2Packet
    {
        [ScribeField(0)] public int Id { get; set; }

        [ScribeField(1, Optional = true)] public int Score { get; set; } = -1;

        [ScribeField(2, Optional = true)] public string Tag { get; set; } = "default";
    }

    [Fact]
    public void Optional_Members_Enable_Version_Tolerance()
    {
        var oldBytes = ScribeSerializer.Serialize(new V1Packet { Id = 7 });
        var upgraded = ScribeSerializer.Deserialize<V2Packet>(oldBytes);
        Assert.Equal(7, upgraded.Id);
        Assert.Equal(-1, upgraded.Score);
        Assert.Equal("default", upgraded.Tag);

        var newBytes = ScribeSerializer.Serialize(new V2Packet { Id = 7, Score = 42, Tag = "hi" });
        var downgraded = ScribeSerializer.Deserialize<V1Packet>(newBytes);
        Assert.Equal(7, downgraded.Id);
    }

    [ScribeSerializable]
    private sealed class BadOptionalOrder
    {
        [ScribeField(0, Optional = true)] public int A { get; set; }

        [ScribeField(1)] public int B { get; set; }
    }

    [Fact]
    public void Non_Trailing_Optional_Throws()
    {
        using var stream = StreamBuilder.CreateMutable();
        Assert.Throws<ScribeSerializationException>(() => ScribeSerializer.Serialize(new BadOptionalOrder(), stream));
    }

    [ScribeSerializable]
    private sealed class PaddedPacket
    {
        [ScribeField(0, PadAfter = 3)] public byte Marker { get; set; }

        [ScribeField(1)] public byte After { get; set; }
    }

    [Fact]
    public void PadAfter_Writes_Zeros_And_Skips_On_Read()
    {
        var bytes = ScribeSerializer.Serialize(new PaddedPacket { Marker = 0xAA, After = 0xBB });
        Assert.Equal(new byte[] { 0xAA, 0x00, 0x00, 0x00, 0xBB }, bytes);

        var copy = ScribeSerializer.Deserialize<PaddedPacket>(bytes);
        Assert.Equal(0xAA, copy.Marker);
        Assert.Equal(0xBB, copy.After);
    }

    [ScribeSerializable]
    private sealed class EncodedPacket
    {
        [ScribeField(0, TextEncoding = ScribeTextEncoding.Latin1)] public string Latin { get; set; } = "";

        [ScribeField(1, TextEncoding = ScribeTextEncoding.Utf16, Endian = Endian.Big)] public string Wide { get; set; } = "";
    }

    [Fact]
    public void Text_Encodings_Roundtrip_With_Exact_Wire_Bytes()
    {
        var original = new EncodedPacket { Latin = "héllo", Wide = "AB" };

        var bytes = ScribeSerializer.Serialize(original);

        // Latin1 "héllo" is 5 bytes; Utf16-BE "AB" is 4 bytes; both VarUInt32-prefixed.
        Assert.Equal(new byte[] { 0x05, 0x68, 0xE9, 0x6C, 0x6C, 0x6F, 0x04, 0x00, 0x41, 0x00, 0x42 }, bytes);

        var copy = ScribeSerializer.Deserialize<EncodedPacket>(bytes);
        Assert.Equal(original.Latin, copy.Latin);
        Assert.Equal(original.Wide, copy.Wide);
    }

    [ScribeSerializable]
    private sealed class ChecksummedPacket
    {
        [ScribeField(0)] public int Id { get; set; }

        [ScribeField(1)] public uint Length { get; set; }

        [ScribeField(2, CountFrom = nameof(Length))] public byte[] Data { get; set; } = Array.Empty<byte>();

        [ScribeField(3)]
        [ScribeConverter(typeof(ScribeCrc32Converter))]
        public uint Checksum { get; set; }
    }

    [Fact]
    public void Crc32_Converter_Validates_Checksum()
    {
        var original = new ChecksummedPacket { Id = 1, Length = 3, Data = new byte[] { 10, 20, 30 } };

        var bytes = ScribeSerializer.Serialize(original);
        var copy = ScribeSerializer.Deserialize<ChecksummedPacket>(bytes);
        Assert.Equal(original.Id, copy.Id);
        Assert.Equal(original.Data, copy.Data);

        bytes[6] ^= 0xFF;
        Assert.Throws<ScribeSerializationException>(() => ScribeSerializer.Deserialize<ChecksummedPacket>(bytes));
    }

    [Fact]
    public void Length_Limit_Turns_Hostile_Prefix_Into_Exception()
    {
        using var tampered = StreamBuilder.CreateMutable();
        tampered.WriteVarUInt32(2_000_000);
        tampered.MoveTo(0);

        Assert.Throws<ScribeSerializationException>(
            () => tampered.ReadObject<CollectionPacket>(new ScribeSerializerOptions { MaxArrayLength = 1_000_000 }));
    }

    [Fact]
    public void Depth_Limit_Is_Enforced()
    {
        var original = new NestedPacket
        {
            Id = 1,
            At = new Position(),
            Trail = new List<Position> { new() },
        };
        var bytes = ScribeSerializer.Serialize(original);

        Assert.Throws<ScribeSerializationException>(
            () => ScribeSerializer.Deserialize<NestedPacket>(bytes, new ScribeSerializerOptions { MaxDepth = 1 }));

        var ok = ScribeSerializer.Deserialize<NestedPacket>(bytes);
        Assert.Equal(1, ok.Id);
        Assert.Single(ok.Trail);
    }

    [Fact]
    public void DumpLayout_Describes_Wire_Format()
    {
        var layout = ScribeDebug.DumpLayout<FlagHeader>();
        Assert.Contains("[0]", layout);
        Assert.Contains("Kind", layout);
        Assert.Contains("bits 0+2", layout);
    }
}
