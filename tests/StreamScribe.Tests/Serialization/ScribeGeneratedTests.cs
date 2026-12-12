using StreamScribe.Serialization;
using StreamScribe.Stream;
using StreamScribe.Stream.Generic;

namespace StreamScribe.Tests.Serialization;

internal enum GenColor : uint
{
    Red = 1,
    Green = 2,
    Blue = 3,
}

[ScribeSerializable]
internal sealed partial class GenPrimitives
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

[ScribeSerializable]
internal sealed partial class GenFormats
{
    [ScribeField(0, Format = ScribeFormat.UInt24)] public int Rgb { get; set; }

    [ScribeField(1, Format = ScribeFormat.VarInt32)] public int Delta { get; set; }

    [ScribeField(2, Format = ScribeFormat.VarUInt32)] public uint Count { get; set; }

    [ScribeField(3)] public GenColor Favorite { get; set; }
}

[ScribeSerializable]
internal sealed partial class GenInner
{
    [ScribeField(0)] public int X { get; set; }

    [ScribeField(1)] public string Y { get; set; } = "";
}

[ScribeSerializable]
internal sealed partial class GenOuter
{
    [ScribeField(0)] public GenInner In { get; set; } = new GenInner();

    [ScribeField(1)] public int Z { get; set; }
}

[ScribeSerializable]
internal sealed partial class GenCollections
{
    [ScribeField(0)] public int[] Numbers { get; set; } = Array.Empty<int>();

    [ScribeField(1)] public List<string> Words { get; set; } = new List<string>();

    [ScribeField(2, FixedLength = 4)] public byte[] Tag { get; set; } = new byte[4];
}

[ScribeSerializable]
internal sealed partial class GenText
{
    [ScribeField(0)] public string Name { get; set; } = "";

    [ScribeField(1, FixedLength = 6)] public string Code { get; set; } = "";

    [ScribeField(2, TextEncoding = ScribeTextEncoding.Ascii)] public string Ascii { get; set; } = "";

    [ScribeField(3, TextEncoding = ScribeTextEncoding.Utf16)] public string Wide { get; set; } = "";
}

[ScribeSerializable]
internal sealed partial class GenCounted
{
    [ScribeField(0)] public int N { get; set; }

    [ScribeField(1, CountFrom = nameof(N))] public byte[] Payload { get; set; } = Array.Empty<byte>();

    [ScribeField(2)] public int Tail { get; set; }
}

[ScribeSerializable]
internal sealed partial class GenBits
{
    [ScribeField(0, BitWidth = 2)] public uint Kind { get; set; }

    [ScribeField(0, BitOffset = 2, BitWidth = 3)] public uint Flags { get; set; }

    [ScribeField(0, BitOffset = 5, BitWidth = 1)] public bool On { get; set; }

    [ScribeField(1)] public int After { get; set; }
}

[ScribeSerializable]
internal sealed partial class GenSignedBits
{
    [ScribeField(0, BitWidth = 5)] public int Delta { get; set; }

    [ScribeField(1, Format = ScribeFormat.Int48)] public long Big { get; set; }
}

[ScribeSerializable]
internal sealed partial class GenVersioned
{
    [ScribeField(0)] public int A { get; set; }

    [ScribeField(1, Optional = true)] public int B { get; set; }

    [ScribeField(2, Optional = true)] public string C { get; set; } = "";
}

[ScribeSerializable]
internal sealed partial class GenMisc
{
    [ScribeField(0)] public TimeSpan Span { get; set; }

    [ScribeField(1)] public DateTimeOffset Stamp { get; set; }

    [ScribeField(2)] public decimal Amount { get; set; }

    [ScribeField(3, PadAfter = 3)] public int Padded { get; set; }

    [ScribeField(4)] public byte End { get; set; }
}

[ScribeSerializable]
internal partial struct GenPoint
{
    [ScribeField(0)] public int X { get; set; }

    [ScribeField(1)] public int Y { get; set; }
}

internal sealed class AddOneConverter : ScribeConverter<int>
{
    protected override void WriteTyped(IWriteContext stream, int value, ScribeFieldAttribute field, Endian endian)
    {
        stream.WriteInt32(value + 1, endian);
    }

    protected override int ReadTyped(IReadContext stream, ScribeFieldAttribute field, Endian endian)
    {
        return stream.ReadInt32(endian) - 1;
    }
}

[ScribeSerializable]
internal sealed partial class GenConverted
{
    [ScribeField(0)] public int Plain { get; set; }

    [ScribeField(1)]
    [ScribeConverter(typeof(AddOneConverter))]
    public int Scrambled { get; set; }
}

public sealed class ScribeGeneratedTests
{
    [Fact]
    public void Primitives_Generated_Matches_Reflection()
    {
        var original = new GenPrimitives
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

        var expected = ScribeSerializer.Serialize(original);

        using var stream = StreamBuilder.CreateMutable();
        original.ScribeWriteTo(stream);
        Assert.Equal(expected, stream.ToArraySafe());

        using var read = StreamBuilder.CreateImmutable(expected);
        var copy = GenPrimitives.ScribeReadFrom(read);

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

    [Fact]
    public void Primitives_Generated_Matches_Reflection_Fuzz()
    {
        var rng = new Random(20261212);
        for (var i = 0; i < 200; i++)
        {
            var original = new GenPrimitives
            {
                U8 = (byte)rng.Next(256),
                I8 = (sbyte)(rng.Next(256) - 128),
                I16 = (short)(rng.Next(65536) - 32768),
                U16 = (ushort)rng.Next(65536),
                I32 = rng.Next(int.MinValue, int.MaxValue),
                U32 = (uint)(rng.NextDouble() * uint.MaxValue),
                I64 = (long)(rng.NextDouble() * long.MaxValue) * (rng.Next(2) == 0 ? -1 : 1),
                U64 = ulong.MaxValue - (ulong)i,
                F32 = (float)(rng.NextDouble() * 1000.0 - 500.0),
                F64 = rng.NextDouble() * 1000.0 - 500.0,
                Flag = rng.Next(2) == 0,
                Glyph = (char)rng.Next(32, 2000),
                H = (Half)(float)(rng.NextDouble() * 10.0 - 5.0),
                Id = Guid.NewGuid(),
                When = new DateTime(2020 + rng.Next(10), 1 + rng.Next(12), 1 + rng.Next(28), rng.Next(24), rng.Next(60), rng.Next(60), DateTimeKind.Utc),
            };

            var expected = ScribeSerializer.Serialize(original);
            using var stream = StreamBuilder.CreateMutable();
            original.ScribeWriteTo(stream);
            Assert.Equal(expected, stream.ToArraySafe());

            using var read = StreamBuilder.CreateImmutable(expected);
            var copy = GenPrimitives.ScribeReadFrom(read);
            Assert.Equal(original.U8, copy.U8);
            Assert.Equal(original.I32, copy.I32);
            Assert.Equal(original.U64, copy.U64);
            Assert.Equal(original.Flag, copy.Flag);
            Assert.Equal(original.Glyph, copy.Glyph);
            Assert.Equal(original.Id, copy.Id);
            Assert.Equal(original.When, copy.When);
        }
    }

    [Fact]
    public void Formats_And_Enums_Generated_Match()
    {
        var original = new GenFormats { Rgb = 0x123456, Delta = -1, Count = 300, Favorite = GenColor.Green };
        var expected = ScribeSerializer.Serialize(original);

        using var stream = StreamBuilder.CreateMutable();
        original.ScribeWriteTo(stream);
        var actual = stream.ToArraySafe();

        Assert.Equal(expected, actual);
        Assert.Equal(10, actual.Length);

        using var read = StreamBuilder.CreateImmutable(actual);
        var copy = GenFormats.ScribeReadFrom(read);
        Assert.Equal(original.Rgb, copy.Rgb);
        Assert.Equal(original.Delta, copy.Delta);
        Assert.Equal(original.Count, copy.Count);
        Assert.Equal(original.Favorite, copy.Favorite);
    }

    [Fact]
    public void Nested_Generated_Matches_Reflection()
    {
        var original = new GenOuter { In = new GenInner { X = -5, Y = "héllo" }, Z = 42 };
        var expected = ScribeSerializer.Serialize(original);

        using var stream = StreamBuilder.CreateMutable();
        original.ScribeWriteTo(stream);
        Assert.Equal(expected, stream.ToArraySafe());

        using var read = StreamBuilder.CreateImmutable(expected);
        var copy = GenOuter.ScribeReadFrom(read);
        Assert.Equal(original.In.X, copy.In.X);
        Assert.Equal(original.In.Y, copy.In.Y);
        Assert.Equal(original.Z, copy.Z);
    }

    [Fact]
    public void Collections_And_Fixed_Generated_Match()
    {
        var original = new GenCollections
        {
            Numbers = new[] { 1, -2, 300 },
            Words = new List<string> { "a", "bc", "" },
            Tag = new byte[] { 9, 8, 7, 6 },
        };
        var expected = ScribeSerializer.Serialize(original);

        using var stream = StreamBuilder.CreateMutable();
        original.ScribeWriteTo(stream);
        Assert.Equal(expected, stream.ToArraySafe());

        using var read = StreamBuilder.CreateImmutable(expected);
        var copy = GenCollections.ScribeReadFrom(read);
        Assert.Equal(original.Numbers, copy.Numbers);
        Assert.Equal(original.Words, copy.Words);
        Assert.Equal(original.Tag, copy.Tag);
    }

    [Fact]
    public void Text_Encodings_And_Fixed_Generated_Match()
    {
        var original = new GenText { Name = "héllo wörld", Code = "ABCDEFGH", Ascii = "abc123", Wide = "wide ☃" };
        var expected = ScribeSerializer.Serialize(original);

        using var stream = StreamBuilder.CreateMutable();
        original.ScribeWriteTo(stream);
        Assert.Equal(expected, stream.ToArraySafe());

        using var read = StreamBuilder.CreateImmutable(expected);
        var copy = GenText.ScribeReadFrom(read);
        Assert.Equal(original.Name, copy.Name);
        Assert.Equal("ABCDEF", copy.Code);
        Assert.Equal(original.Ascii, copy.Ascii);
        Assert.Equal(original.Wide, copy.Wide);
    }

    [Fact]
    public void CountFrom_Generated_Matches_Reflection()
    {
        var original = new GenCounted { N = 3, Payload = new byte[] { 10, 20, 30 }, Tail = -1 };
        var expected = ScribeSerializer.Serialize(original);

        using var stream = StreamBuilder.CreateMutable();
        original.ScribeWriteTo(stream);
        Assert.Equal(expected, stream.ToArraySafe());

        using var read = StreamBuilder.CreateImmutable(expected);
        var copy = GenCounted.ScribeReadFrom(read);
        Assert.Equal(original.N, copy.N);
        Assert.Equal(original.Payload, copy.Payload);
        Assert.Equal(original.Tail, copy.Tail);
    }

    [Fact]
    public void BitGroups_Generated_Match()
    {
        var original = new GenBits { Kind = 3, Flags = 5, On = true, After = -12345 };
        var expected = ScribeSerializer.Serialize(original);
        Assert.Equal(5, expected.Length);

        using var stream = StreamBuilder.CreateMutable();
        original.ScribeWriteTo(stream);
        Assert.Equal(expected, stream.ToArraySafe());

        using var read = StreamBuilder.CreateImmutable(expected);
        var copy = GenBits.ScribeReadFrom(read);
        Assert.Equal(original.Kind, copy.Kind);
        Assert.Equal(original.Flags, copy.Flags);
        Assert.Equal(original.On, copy.On);
        Assert.Equal(original.After, copy.After);
    }

    [Fact]
    public void SignedBits_And_Int48_Generated_Match()
    {
        var original = new GenSignedBits { Delta = -7, Big = -0x123456789ABL };
        var expected = ScribeSerializer.Serialize(original);

        using var stream = StreamBuilder.CreateMutable();
        original.ScribeWriteTo(stream);
        Assert.Equal(expected, stream.ToArraySafe());

        using var read = StreamBuilder.CreateImmutable(expected);
        var copy = GenSignedBits.ScribeReadFrom(read);
        Assert.Equal(original.Delta, copy.Delta);
        Assert.Equal(original.Big, copy.Big);
    }

    [Fact]
    public void Optional_Trailing_Generated_Matches()
    {
        var full = new GenVersioned { A = 1, B = 2, C = "new" };
        var expected = ScribeSerializer.Serialize(full);

        using var stream = StreamBuilder.CreateMutable();
        full.ScribeWriteTo(stream);
        Assert.Equal(expected, stream.ToArraySafe());

        using var readFull = StreamBuilder.CreateImmutable(expected);
        var copyFull = GenVersioned.ScribeReadFrom(readFull);
        Assert.Equal(1, copyFull.A);
        Assert.Equal(2, copyFull.B);
        Assert.Equal("new", copyFull.C);

        using var shortStream = StreamBuilder.CreateMutable();
        shortStream.WriteInt32(7, Endian.Little);
        using var readShort = StreamBuilder.CreateImmutable(shortStream.ToArraySafe());
        var copyShort = GenVersioned.ScribeReadFrom(readShort);
        Assert.Equal(7, copyShort.A);
        Assert.Equal(0, copyShort.B);
        Assert.Equal("", copyShort.C);
    }

    [Fact]
    public void Misc_Codecs_And_Padding_Generated_Match()
    {
        var original = new GenMisc
        {
            Span = TimeSpan.FromMinutes(90) + TimeSpan.FromTicks(123),
            Stamp = new DateTimeOffset(2026, 12, 12, 8, 30, 0, TimeSpan.FromHours(2)),
            Amount = 123456.789m,
            Padded = 99,
            End = 0xFE,
        };
        var expected = ScribeSerializer.Serialize(original);

        using var stream = StreamBuilder.CreateMutable();
        original.ScribeWriteTo(stream);
        Assert.Equal(expected, stream.ToArraySafe());

        using var read = StreamBuilder.CreateImmutable(expected);
        var copy = GenMisc.ScribeReadFrom(read);
        Assert.Equal(original.Span, copy.Span);
        Assert.Equal(original.Stamp, copy.Stamp);
        Assert.Equal(original.Amount, copy.Amount);
        Assert.Equal(original.Padded, copy.Padded);
        Assert.Equal(original.End, copy.End);
    }

    [Fact]
    public void Struct_Generated_Matches_Reflection()
    {
        var original = new GenPoint { X = -3, Y = 4 };
        var expected = ScribeSerializer.Serialize(original);

        using var stream = StreamBuilder.CreateMutable();
        original.ScribeWriteTo(stream);
        Assert.Equal(expected, stream.ToArraySafe());

        using var read = StreamBuilder.CreateImmutable(expected);
        var copy = GenPoint.ScribeReadFrom(read);
        Assert.Equal(original.X, copy.X);
        Assert.Equal(original.Y, copy.Y);
    }

    [Fact]
    public void Converters_Generated_Match()
    {
        var original = new GenConverted { Plain = 1, Scrambled = 41 };
        var expected = ScribeSerializer.Serialize(original);

        using var stream = StreamBuilder.CreateMutable();
        original.ScribeWriteTo(stream);
        var actual = stream.ToArraySafe();
        Assert.Equal(expected, actual);
        Assert.Equal(8, actual.Length);

        using var read = StreamBuilder.CreateImmutable(actual);
        var copy = GenConverted.ScribeReadFrom(read);
        Assert.Equal(1, copy.Plain);
        Assert.Equal(41, copy.Scrambled);
    }
}
