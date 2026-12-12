using System.Reflection;
using StreamScribe.Serialization;
using StreamScribe.Stream;
using StreamScribe.Stream.Generic;

namespace StreamScribe.Tests.Serialization;

// Golden wire vectors: frozen byte sequences every backend must reproduce
// exactly. If any vector changes, the wire format changed — bump the protocol
// version on purpose, never by accident.
//
// Derivations (all integers little-endian unless noted):
// G1: A=0x01020304 -> 04 03 02 01; B=0x0506 big-endian -> 05 06;
//     C=300 VarUInt32 (LEB128: 300 = 0b100101100 -> AC 02); D=-1 Int24 -> FF FF FF;
//     E="Hi" (VarUInt32 length 2 -> 02 48 69); F=true -> 01.
// G2: Numbers={1,2} (count 02 + LE ints); Words={"a","bc"} (U16 count 02 00,
//     each element U16-prefixed: 01 00 61, 02 00 62 63).
// G3: Kind=3 (bits 0-1), Flags=5 (bits 2-4): 3 | (5 << 2) = 0x17, one byte.
// G4: Length=3 (03 00 00 00); Payload AA BB CC; Tag={01,02} fixed 4 bytes
//     (01 02 00 00); Check=0x1234 LE + 2 pad bytes (34 12 00 00).
// G5: Length=3 + "abc" (61 62 63) + CRC32-IEEE of the 7 preceding bytes, LE.
// G6: full Name="Z" Level=7 (01 5A 07 00 00 00); short form drops the
//     trailing optional (01 5A -> Level defaults to 0).
// G8: Armed flag + conditional Yield: true -> 01 2A 00 00 00 (Yield=42);
//     false -> 00 (Yield skipped on write, default 0 on read).

[ScribeSerializable]
internal sealed partial class GoldenPrimitives
{
    [ScribeField(0)] public int A { get; set; }

    [ScribeField(1, Endian = Endian.Big)] public ushort B { get; set; }

    [ScribeField(2, Format = ScribeFormat.VarUInt32)] public uint C { get; set; }

    [ScribeField(3, Format = ScribeFormat.Int24)] public int D { get; set; }

    [ScribeField(4)] public string E { get; set; } = "";

    [ScribeField(5)] public bool F { get; set; }
}

[ScribeSerializable]
internal sealed partial class GoldenCollections
{
    [ScribeField(0)] public int[] Numbers { get; set; } = Array.Empty<int>();

    [ScribeField(1, LengthPrefix = ScribeLengthPrefix.U16)] public List<string> Words { get; set; } = new();
}

[ScribeSerializable]
internal sealed partial class GoldenBits
{
    [ScribeField(0, BitWidth = 2)] public uint Kind { get; set; }

    [ScribeField(0, BitOffset = 2, BitWidth = 3)] public uint Flags { get; set; }
}

[ScribeSerializable]
internal sealed partial class GoldenFraming
{
    [ScribeField(0)] public uint Length { get; set; }

    [ScribeField(1, CountFrom = nameof(Length))] public byte[] Payload { get; set; } = Array.Empty<byte>();

    [ScribeField(2, FixedLength = 4)] public byte[] Tag { get; set; } = Array.Empty<byte>();

    [ScribeField(3, PadAfter = 2)] public ushort Check { get; set; }
}

[ScribeSerializable]
internal sealed partial class GoldenCrc
{
    [ScribeField(0)] public uint Length { get; set; }

    [ScribeField(1, CountFrom = nameof(Length))] public byte[] Data { get; set; } = Array.Empty<byte>();

    [ScribeField(2)]
    [ScribeConverter(typeof(ScribeCrc32Converter))]
    public uint Checksum { get; set; }
}

[ScribeSerializable]
internal sealed partial class GoldenOptional
{
    [ScribeField(0)] public string Name { get; set; } = "";

    [ScribeField(1, Optional = true)] public int Level { get; set; }
}

[ScribeSerializable]
internal sealed partial class GoldenWhen
{
    [ScribeField(0)] public bool Armed { get; set; }

    [ScribeField(1, When = nameof(Armed))] public int Yield { get; set; }
}

public sealed class ScribeGoldenVectorsTests
{
    // Set SCRIBE_RECORD_VECTORS=1 to regenerate WireVectors/*.bin from the
    // canonical values below instead of asserting. Re-record only when the
    // wire format intentionally changes, and review the diff.
    private static bool RecordMode =>
        string.Equals(Environment.GetEnvironmentVariable("SCRIBE_RECORD_VECTORS"), "1", StringComparison.Ordinal);

    private static string VectorPath(string name) =>
        Path.Combine(AppContext.BaseDirectory, "WireVectors", name);

    private static void CheckWrite<T>(T value, string vector) where T : notnull
    {
        using var stream = StreamBuilder.CreateMutable();
        // ScribeWriteTo is internal by design (stays out of the public API),
        // so the lookup needs NonPublic.
        value.GetType().GetMethod("ScribeWriteTo", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public)!.Invoke(value, new object[] { stream });
        var generated = stream.ToArraySafe();
        var reflection = ScribeSerializer.Serialize(value);

        if (RecordMode)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(VectorPath(vector))!);
            File.WriteAllBytes(VectorPath(vector), generated);
            return;
        }

        var expected = File.ReadAllBytes(VectorPath(vector));
        Assert.Equal(expected, reflection);
        Assert.Equal(expected, generated);
    }

    private static void CheckRead<T>(Func<byte[], T> read, string vector, Action<T> assert)
    {
        assert(read(File.ReadAllBytes(VectorPath(vector))));
    }

    [Fact]
    public void G1_Primitives_Vector()
    {
        var value = new GoldenPrimitives { A = 0x01020304, B = 0x0506, C = 300, D = -1, E = "Hi", F = true };
        CheckWrite(value, "G1_Primitives.bin");
        if (RecordMode)
        {
            return;
        }

        CheckRead(b => ScribeSerializer.Deserialize<GoldenPrimitives>(b), "G1_Primitives.bin", copy =>
        {
            Assert.Equal(value.A, copy.A);
            Assert.Equal(value.B, copy.B);
            Assert.Equal(value.C, copy.C);
            Assert.Equal(value.D, copy.D);
            Assert.Equal(value.E, copy.E);
            Assert.Equal(value.F, copy.F);
        });
        using var read = StreamBuilder.CreateImmutable(File.ReadAllBytes(VectorPath("G1_Primitives.bin")));
        var generated = GoldenPrimitives.ScribeReadFrom(read);
        Assert.Equal(value.A, generated.A);
        Assert.Equal(value.E, generated.E);
        Assert.Equal(value.F, generated.F);
    }

    [Fact]
    public void G2_Collections_Vector()
    {
        var value = new GoldenCollections { Numbers = new[] { 1, 2 }, Words = new List<string> { "a", "bc" } };
        CheckWrite(value, "G2_Collections.bin");
        if (RecordMode)
        {
            return;
        }

        CheckRead(b => ScribeSerializer.Deserialize<GoldenCollections>(b), "G2_Collections.bin", copy =>
        {
            Assert.Equal(value.Numbers, copy.Numbers);
            Assert.Equal(value.Words, copy.Words);
        });
    }

    [Fact]
    public void G3_Bits_Vector()
    {
        var value = new GoldenBits { Kind = 3, Flags = 5 };
        CheckWrite(value, "G3_Bits.bin");
        if (RecordMode)
        {
            return;
        }

        CheckRead(b => ScribeSerializer.Deserialize<GoldenBits>(b), "G3_Bits.bin", copy =>
        {
            Assert.Equal(value.Kind, copy.Kind);
            Assert.Equal(value.Flags, copy.Flags);
        });
    }

    [Fact]
    public void G4_Framing_Vector()
    {
        var value = new GoldenFraming
        {
            Length = 3,
            Payload = new byte[] { 0xAA, 0xBB, 0xCC },
            Tag = new byte[] { 0x01, 0x02 },
            Check = 0x1234,
        };
        CheckWrite(value, "G4_Framing.bin");
        if (RecordMode)
        {
            return;
        }

        CheckRead(b => ScribeSerializer.Deserialize<GoldenFraming>(b), "G4_Framing.bin", copy =>
        {
            Assert.Equal(value.Payload, copy.Payload);
            Assert.Equal(new byte[] { 0x01, 0x02, 0x00, 0x00 }, copy.Tag);
            Assert.Equal(value.Check, copy.Check);
        });
    }

    [Fact]
    public void G5_Crc_Vector()
    {
        var value = new GoldenCrc { Length = 3, Data = new byte[] { (byte)'a', (byte)'b', (byte)'c' } };
        CheckWrite(value, "G5_Crc.bin");
        if (RecordMode)
        {
            return;
        }

        CheckRead(b => ScribeSerializer.Deserialize<GoldenCrc>(b), "G5_Crc.bin", copy =>
        {
            Assert.Equal(value.Data, copy.Data);
        });
    }

    [Fact]
    public void G6_Optional_Full_And_Short_Vectors()
    {
        var value = new GoldenOptional { Name = "Z", Level = 7 };
        CheckWrite(value, "G6_OptionalFull.bin");
        if (RecordMode)
        {
            // The short vector is the full vector without the trailing optional int.
            var full = File.ReadAllBytes(VectorPath("G6_OptionalFull.bin"));
            File.WriteAllBytes(VectorPath("G6_OptionalShort.bin"), full[..^4]);
            return;
        }

        CheckRead(b => ScribeSerializer.Deserialize<GoldenOptional>(b), "G6_OptionalFull.bin", copy =>
        {
            Assert.Equal("Z", copy.Name);
            Assert.Equal(7, copy.Level);
        });

        var shortCopy = ScribeSerializer.Deserialize<GoldenOptional>(File.ReadAllBytes(VectorPath("G6_OptionalShort.bin")));
        Assert.Equal("Z", shortCopy.Name);
        Assert.Equal(0, shortCopy.Level);
    }

    [Fact]
    public void G8_When_True_And_False_Vectors()
    {
        var armed = new GoldenWhen { Armed = true, Yield = 42 };
        CheckWrite(armed, "G8_WhenTrue.bin");
        var disarmed = new GoldenWhen { Armed = false, Yield = 42 };
        CheckWrite(disarmed, "G8_WhenFalse.bin");
        if (RecordMode)
        {
            return;
        }

        var armedCopy = ScribeSerializer.Deserialize<GoldenWhen>(File.ReadAllBytes(VectorPath("G8_WhenTrue.bin")));
        Assert.True(armedCopy.Armed);
        Assert.Equal(42, armedCopy.Yield);

        var disarmedCopy = ScribeSerializer.Deserialize<GoldenWhen>(File.ReadAllBytes(VectorPath("G8_WhenFalse.bin")));
        Assert.False(disarmedCopy.Armed);
        Assert.Equal(0, disarmedCopy.Yield);

        using var read = StreamBuilder.CreateImmutable(File.ReadAllBytes(VectorPath("G8_WhenFalse.bin")));
        Assert.Equal(0, GoldenWhen.ScribeReadFrom(read).Yield);
    }
}
