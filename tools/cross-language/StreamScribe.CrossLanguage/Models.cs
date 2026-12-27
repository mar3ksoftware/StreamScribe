// Cross-language integration adapter models (.NET port).
//
// Hand-written attribute POCOs mirroring the models in the shared
// conformance corpus (tests/StreamScribe.Tests/WireVectors/
// conformance-corpus.json, byte-identical in every port repo). The .NET
// library is attribute-driven (no generic row API), so the adapter converts
// corpus JSON rows onto these types by reflection and serializes with
// ScribeSerializer. Keep this file in sync with the corpus models.

using StreamScribe.Serialization;
using StreamScribe.Stream;
using StreamScribe.Stream.Generic;

namespace StreamScribe.CrossLanguage;

[ScribeSerializable]
internal sealed class AllScalars
{
    [ScribeField(0)] public bool Flag { get; set; }
    [ScribeField(1)] public byte U8 { get; set; }
    [ScribeField(2)] public sbyte I8 { get; set; }
    [ScribeField(3, Endian = Endian.Big)] public short I16 { get; set; }
    [ScribeField(4)] public ushort U16 { get; set; }
    [ScribeField(5)] public char Ch { get; set; }
    [ScribeField(6)] public int I32 { get; set; }
    [ScribeField(7)] public uint U32 { get; set; }
    [ScribeField(8)] public long I64 { get; set; }
    [ScribeField(9)] public ulong U64 { get; set; }
    [ScribeField(10)] public Half F16 { get; set; }
    [ScribeField(11)] public float F32 { get; set; }
    [ScribeField(12)] public double F64 { get; set; }
    [ScribeField(13)] public Guid Id { get; set; }
    [ScribeField(14)] public DateTime WhenTs { get; set; }
    [ScribeField(15)] public TimeSpan Span { get; set; }
    [ScribeField(16)] public DateTimeOffset Stamp { get; set; }
    [ScribeField(17)] public decimal Amount { get; set; }
    [ScribeField(18)] public string Name { get; set; } = "";
}

[ScribeSerializable]
internal sealed class Formats
{
    [ScribeField(0, Format = ScribeFormat.VarUInt32)] public uint A { get; set; }
    [ScribeField(1, Format = ScribeFormat.SevenBit)] public int B { get; set; }
    [ScribeField(2, Format = ScribeFormat.Int24)] public int C { get; set; }
    [ScribeField(3, Format = ScribeFormat.UInt24)] public uint D { get; set; }
    [ScribeField(4, Endian = Endian.Big)] public ushort E { get; set; }
    [ScribeField(5, Endian = Endian.Big)] public ulong F { get; set; }
    [ScribeField(6, Format = ScribeFormat.Int24, Endian = Endian.Big)] public int G { get; set; }
}

[ScribeSerializable]
internal sealed class StringsBytes
{
    [ScribeField(0)] public string S { get; set; } = "";
    [ScribeField(1, LengthPrefix = ScribeLengthPrefix.U8)] public string S8 { get; set; } = "";
    [ScribeField(2, LengthPrefix = ScribeLengthPrefix.U16)] public string S16 { get; set; } = "";
    [ScribeField(3)] public byte[] B { get; set; } = [];
    [ScribeField(4, LengthPrefix = ScribeLengthPrefix.U32)] public byte[] B32 { get; set; } = [];
    [ScribeField(5, FixedLength = 4)] public byte[] Tag { get; set; } = [];
    [ScribeField(6, TextEncoding = ScribeTextEncoding.Latin1)] public string Latin { get; set; } = "";
}

[ScribeSerializable]
internal sealed class Collections
{
    [ScribeField(0)] public int[] Numbers { get; set; } = [];
    [ScribeField(1, LengthPrefix = ScribeLengthPrefix.U16)] public string[] Words { get; set; } = [];
    // The library does not support jagged byte[][] members; the corpus
    // Blobs element is a plain bytes field, so model it with a wrapper
    // whose single field uses the default (VarUInt32) length prefix.
    // A model array element is written inline, so the bytes match the
    // corpus framing exactly.
    [ScribeField(2)] public BlobBox[] Blobs { get; set; } = [];
    [ScribeField(3)] public bool[] Flags { get; set; } = [];
    [ScribeField(4)] public Point[] Points { get; set; } = [];
}

[ScribeSerializable]
internal sealed class BlobBox
{
    [ScribeField(0, LengthPrefix = ScribeLengthPrefix.VarUInt32)] public byte[] Data { get; set; } = [];
}

[ScribeSerializable]
internal sealed class Point
{
    [ScribeField(0)] public int X { get; set; }
    [ScribeField(1)] public int Y { get; set; }
}

[ScribeSerializable]
internal sealed class Inner
{
    [ScribeField(0)] public int X { get; set; }
    [ScribeField(1)] public string S { get; set; } = "";
}

[ScribeSerializable]
internal sealed class Nested
{
    [ScribeField(0)] public Inner Inner { get; set; } = new();
    [ScribeField(1)] public Inner[] Items { get; set; } = [];
}

[ScribeSerializable]
internal sealed class BitsWhenOptional
{
    [ScribeField(0, BitWidth = 2)] public uint Kind { get; set; }
    [ScribeField(0, BitOffset = 2, BitWidth = 3)] public uint Flags { get; set; }
    [ScribeField(1)] public bool Armed { get; set; }
    [ScribeField(2, When = nameof(Armed))] public int Gated { get; set; }
    [ScribeField(3, When = nameof(Armed))] public string Note { get; set; } = "";
    [ScribeField(4)] public string Name { get; set; } = "";
    [ScribeField(5, Optional = true)] public int Level { get; set; }
    [ScribeField(6, Optional = true)] public double Score { get; set; }
}

internal enum ModeKind : byte
{
    Off = 0,
    On = 1,
    Turbo = 7,
}

[ScribeSerializable]
internal sealed class EnumModel
{
    [ScribeField(0)] public ModeKind Mode { get; set; }
    [ScribeField(1, When = "Mode == Turbo")] public string Extra { get; set; } = "";
}

[ScribeSerializable]
internal sealed class Framing
{
    [ScribeField(0)] public uint Length { get; set; }
    [ScribeField(1, CountFrom = nameof(Length))] public byte[] Payload { get; set; } = [];
    [ScribeField(2, FixedLength = 4)] public byte[] Tag { get; set; } = [];
    [ScribeField(3, PadAfter = 2)] public ushort Check { get; set; }
}

[ScribeSerializable]
internal sealed class CrcModel
{
    [ScribeField(0)] public uint Len { get; set; }
    [ScribeField(1, CountFrom = nameof(Len))] public byte[] Data { get; set; } = [];

    [ScribeField(2)]
    [ScribeConverter(typeof(ScribeCrc32Converter))]
    public uint Sum { get; set; }
}

[ScribeSerializable]
[ScribeUnionCase(1, typeof(Circle))]
[ScribeUnionCase(2, typeof(Label))]
[ScribeUnionCase(3, typeof(UnionPoint))]
internal abstract class ShapeUnion
{
}

[ScribeSerializable]
internal sealed class Circle : ShapeUnion
{
    [ScribeField(0)] public double Radius { get; set; }
}

[ScribeSerializable]
internal sealed class Label : ShapeUnion
{
    [ScribeField(0)] public string Text { get; set; } = "";
}

// Union case 3 in the corpus is named "Point", but a union case must
// derive from the union root, while Collections.Points uses the plain
// Point model. This derived twin carries the same X/Y payload.
[ScribeSerializable]
internal sealed class UnionPoint : ShapeUnion
{
    [ScribeField(0)] public int X { get; set; }
    [ScribeField(1)] public int Y { get; set; }
}

[ScribeSerializable]
internal sealed class UnionField
{
    [ScribeField(0)] public int Kind { get; set; }
    [ScribeField(1)] public ShapeUnion Shape { get; set; } = new Circle();
}

[ScribeSerializable]
internal sealed class L3
{
    [ScribeField(0)] public int V { get; set; }
}

[ScribeSerializable]
internal sealed class L2
{
    [ScribeField(0)] public L3 Child { get; set; } = new();
    [ScribeField(1)] public int N { get; set; }
}

[ScribeSerializable]
internal sealed class DeepNest
{
    [ScribeField(0)] public L2 Child { get; set; } = new();
}
