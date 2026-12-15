using StreamScribe.Serialization;
using StreamScribe.Stream.Generic;

namespace StreamScribe.Tests.Serialization;

// Inspect tests: ScribeDebug.Inspect renders an annotated hex-dump (offsets,
// paths, decoded values) without throwing on truncated input.
[ScribeSerializable]
internal sealed class InspectNested
{
    [ScribeField(0)] public short X { get; set; }
}

[ScribeSerializable]
internal sealed class InspectPacket
{
    [ScribeField(0)] public int Id { get; set; }

    [ScribeField(1)] public string Name { get; set; } = "";

    [ScribeField(2)] public byte[] Blob { get; set; } = [];

    [ScribeField(3)] public List<int> Scores { get; set; } = new();

    [ScribeField(4)] public InspectNested Nested { get; set; } = new();

    [ScribeField(5)] public bool HasExtra { get; set; }

    [ScribeField(6, When = nameof(HasExtra))] public int Extra { get; set; }

    [ScribeField(7, Optional = true)] public int Maybe { get; set; }
}

[ScribeSerializable]
internal sealed class InspectFlags
{
    [ScribeField(0, BitOffset = 0, BitWidth = 1)] public bool A { get; set; }

    [ScribeField(0, BitOffset = 1, BitWidth = 3)] public int B { get; set; }
}

internal sealed class InspectDoubleConverter : ScribeConverter<int>
{
    protected override void WriteTyped(IWriteContext stream, int value, ScribeFieldAttribute field, Endian endian)
    {
        ScribeWire.WriteInt32(stream, value * 2, endian, ScribeFormat.Default, nameof(InspectDoubleConverter));
    }

    protected override int ReadTyped(IReadContext stream, ScribeFieldAttribute field, Endian endian)
    {
        return ScribeWire.ReadInt32(stream, endian, ScribeFormat.Default) / 2;
    }
}

[ScribeSerializable]
internal sealed class InspectConverted
{
    [ScribeField(0)]
    [ScribeConverter(typeof(InspectDoubleConverter))]
    public int Value { get; set; }
}

public sealed class ScribeInspectTests
{
    [Fact]
    public void Inspect_Primitives_Strings_Bytes_Collections_And_Nested()
    {
        var packet = new InspectPacket
        {
            Id = 42,
            Name = "hi",
            Blob = new byte[] { 1, 2, 3 },
            Scores = new List<int> { 7, 8 },
            Nested = new InspectNested { X = 9 },
            HasExtra = true,
            Extra = 5,
            Maybe = 6,
        };
        var dump = ScribeDebug.Inspect<InspectPacket>(ScribeSerializer.Serialize(packet));

        Assert.Contains("0000..0004  " + typeof(InspectPacket).FullName + ".Id : Int32 (Little) = 42  | 2a000000", dump);
        Assert.Contains(".Name : string (Utf8, prefix VarUInt32) = \"hi\"", dump);
        Assert.Contains(".Blob : bytes (prefix VarUInt32) = byte[3] 010203", dump);
        Assert.Contains(".Scores : list of Int32 [2]", dump);
        Assert.Contains(".Scores[0] : Int32 (Little) = 7", dump);
        Assert.Contains(".Scores[1] : Int32 (Little) = 8", dump);
        Assert.Contains("nested " + typeof(InspectNested).FullName, dump);
        Assert.Contains(".Nested.X : Int16 (Little) = 9", dump);
        Assert.Contains(".Extra : Int32 (Little) = 5", dump);
        Assert.Contains(".Maybe : Int32 (Little) = 6", dump);
    }

    [Fact]
    public void Inspect_When_And_Optional_Absent_Markers()
    {
        var packet = new InspectPacket { Id = 1, Name = "", HasExtra = false, Maybe = 6 };
        var full = ScribeSerializer.Serialize(packet);

        // Drop the trailing Optional int to simulate an older writer.
        var dump = ScribeDebug.Inspect<InspectPacket>(full[..^4]);

        Assert.Contains(".Extra : <absent: When 'HasExtra' was not true>", dump);
        Assert.Contains(".Maybe : <absent: end of input>", dump);
    }

    [Fact]
    public void Inspect_Truncated_And_Trailing_Markers()
    {
        var packet = new InspectPacket { Id = 42 };
        var full = ScribeSerializer.Serialize(packet);

        var cut = ScribeDebug.Inspect<InspectPacket>(full[..2]);
        Assert.Contains("<truncated: ", cut);

        byte[] extended = [.. full, 0xFF];
        var padded = ScribeDebug.Inspect<InspectPacket>(extended);
        Assert.Contains("trailing 1 byte(s) ignored", padded);
    }

    [Fact]
    public void Inspect_Union_Tag_And_Bit_Fields()
    {
        var circle = new BaselineCircle { Radius = 5 };
        var dump = ScribeDebug.Inspect<BaselineShape>(ScribeSerializer.Serialize<BaselineShape>(circle));
        Assert.Contains("union tag = 1 (" + typeof(BaselineCircle).FullName + ")", dump);
        Assert.Contains(".Radius : Int32 (Little) = 5", dump);

        var flags = new InspectFlags { A = true, B = 3 };
        var flagDump = ScribeDebug.Inspect<InspectFlags>(ScribeSerializer.Serialize(flags));
        Assert.Contains("bits 0+1 of 8 (Little) = True", flagDump);
        Assert.Contains("bits 1+3 of 8 (Little) = 3", flagDump);
    }

    [Fact]
    public void Inspect_Converter_Member()
    {
        var dump = ScribeDebug.Inspect<InspectConverted>(ScribeSerializer.Serialize(new InspectConverted { Value = 21 }));
        Assert.Contains("converter " + typeof(InspectDoubleConverter).FullName + " = 21", dump);
    }
}
