using StreamScribe.Serialization;
using StreamScribe.Stream;

namespace StreamScribe.Tests.Serialization;

// Richer When conditions: "Member == literal" / "Member != literal" over enum
// and integral members (bare bool keeps working, see ScribeWhenTests). The
// wire contract is unchanged for bare-bool conditions; these forms must agree
// byte-for-byte across the reflection and generated backends.
internal enum GateMode
{
    Off = 0,
    Fast = 1,
    Slow = 2,
}

[ScribeSerializable]
internal sealed partial class WhenEnumPacket
{
    [ScribeField(0)] public GateMode Mode { get; set; }

    [ScribeField(1, When = "Mode == Fast")] public int FastField { get; set; }

    [ScribeField(2, When = "Mode != Off")] public int ActiveField { get; set; }

    [ScribeField(3, When = "Mode")] public byte Trailer { get; set; }
}

[ScribeSerializable]
internal sealed partial class WhenIntPacket
{
    [ScribeField(0)] public uint Count { get; set; }

    [ScribeField(1, When = "Count != 0")] public string Label { get; set; } = "";

    [ScribeField(2, When = "Count == 3")] public int Three { get; set; }
}

// Hash-only fixtures: identical shapes, different condition literals.
[ScribeSerializable]
internal sealed class WhenHashA
{
    [ScribeField(0)] public int Mode { get; set; }

    [ScribeField(1, When = "Mode == 1")] public int Value { get; set; }
}

[ScribeSerializable]
internal sealed class WhenHashB
{
    [ScribeField(0)] public int Mode { get; set; }

    [ScribeField(1, When = "Mode == 2")] public int Value { get; set; }
}

[ScribeSerializable]
internal sealed class WhenBadEnumLiteral
{
    [ScribeField(0)] public GateMode Mode { get; set; }

    [ScribeField(1, When = "Mode == Bogus")] public int Value { get; set; }
}

[ScribeSerializable]
internal sealed class WhenBadSourceType
{
    [ScribeField(0)] public string Text { get; set; } = "";

    [ScribeField(1, When = "Text == 1")] public int Value { get; set; }
}

[ScribeSerializable]
internal sealed class WhenBadBoolLiteral
{
    [ScribeField(0)] public bool Flag { get; set; }

    [ScribeField(1, When = "Flag == 1")] public int Value { get; set; }
}

[ScribeSerializable]
internal sealed class WhenBadSyntax
{
    [ScribeField(0)] public bool Flag { get; set; }

    [ScribeField(1, When = "Flag === true")] public int Value { get; set; }
}

public sealed class ScribeWhenExpressionTests
{
    private static byte[] GeneratedBytes(WhenEnumPacket value)
    {
        using var stream = StreamBuilder.CreateMutable();
        value.ScribeWriteTo(stream);
        return stream.ToArraySafe();
    }

    [Fact]
    public void Enum_Gates_Roundtrip_On_Both_Backends()
    {
        var fast = new WhenEnumPacket { Mode = GateMode.Fast, FastField = 11, ActiveField = 22, Trailer = 7 };
        var fastBytes = ScribeSerializer.Serialize(fast);
        Assert.Equal(fastBytes, GeneratedBytes(fast));

        var back = ScribeSerializer.Deserialize<WhenEnumPacket>(fastBytes);
        Assert.Equal(GateMode.Fast, back.Mode);
        Assert.Equal(11, back.FastField);
        Assert.Equal(22, back.ActiveField);
        Assert.Equal(7, back.Trailer);

        using (var read = StreamBuilder.CreateImmutable(fastBytes))
        {
            var generatedBack = WhenEnumPacket.ScribeReadFrom(read);
            Assert.Equal(11, generatedBack.FastField);
            Assert.Equal(22, generatedBack.ActiveField);
            Assert.Equal(7, generatedBack.Trailer);
        }

        // Slow: FastField absent (default 0), ActiveField + Trailer present.
        var slow = new WhenEnumPacket { Mode = GateMode.Slow, FastField = 11, ActiveField = 33, Trailer = 9 };
        var slowBytes = ScribeSerializer.Serialize(slow);
        Assert.Equal(slowBytes, GeneratedBytes(slow));
        var slowBack = ScribeSerializer.Deserialize<WhenEnumPacket>(slowBytes);
        Assert.Equal(0, slowBack.FastField);
        Assert.Equal(33, slowBack.ActiveField);
        Assert.Equal(9, slowBack.Trailer);
    }

    [Fact]
    public void Enum_Off_Skips_All_Conditionals()
    {
        var off = new WhenEnumPacket { Mode = GateMode.Off, FastField = 11, ActiveField = 22, Trailer = 7 };
        var bytes = ScribeSerializer.Serialize(off);
        Assert.Equal(new byte[] { 0, 0, 0, 0 }, bytes);
        Assert.Equal(bytes, GeneratedBytes(off));

        var back = ScribeSerializer.Deserialize<WhenEnumPacket>(bytes);
        Assert.Equal(GateMode.Off, back.Mode);
        Assert.Equal(0, back.FastField);
        Assert.Equal(0, back.ActiveField);
        Assert.Equal(0, back.Trailer);
    }

    [Fact]
    public void Int_Gates_Follow_Literals()
    {
        var three = ScribeSerializer.Deserialize<WhenIntPacket>(
            ScribeSerializer.Serialize(new WhenIntPacket { Count = 3, Label = "x", Three = 30 }));
        Assert.Equal("x", three.Label);
        Assert.Equal(30, three.Three);

        var five = ScribeSerializer.Deserialize<WhenIntPacket>(
            ScribeSerializer.Serialize(new WhenIntPacket { Count = 5, Label = "y", Three = 30 }));
        Assert.Equal("y", five.Label);
        Assert.Equal(0, five.Three);

        var zero = ScribeSerializer.Deserialize<WhenIntPacket>(
            ScribeSerializer.Serialize(new WhenIntPacket { Count = 0, Label = "z", Three = 30 }));
        // Count == 0: Label is absent, so it reads back as the CLR default
        // (null for string), overriding the "= \"\"" initializer — the same
        // absent-member semantics as bare-bool When on both backends.
        Assert.Null(zero.Label);
        Assert.Equal(0, zero.Three);

        // Byte parity includes the generated backend for the int model too.
        var packet = new WhenIntPacket { Count = 3, Label = "x", Three = 30 };
        using var stream = StreamBuilder.CreateMutable();
        packet.ScribeWriteTo(stream);
        Assert.Equal(ScribeSerializer.Serialize(packet), stream.ToArraySafe());

        using var read = StreamBuilder.CreateImmutable(ScribeSerializer.Serialize(packet));
        var generatedBack = WhenIntPacket.ScribeReadFrom(read);
        Assert.Equal("x", generatedBack.Label);
        Assert.Equal(30, generatedBack.Three);
    }

    [Fact]
    public void Invalid_Conditions_Throw_On_Reflection()
    {
        Assert.Throws<ScribeSerializationException>(
            () => ScribeSerializer.Serialize(new WhenBadEnumLiteral { Mode = GateMode.Fast, Value = 1 }));
        Assert.Throws<ScribeSerializationException>(
            () => ScribeSerializer.Serialize(new WhenBadSourceType { Text = "a", Value = 1 }));
        Assert.Throws<ScribeSerializationException>(
            () => ScribeSerializer.Serialize(new WhenBadBoolLiteral { Flag = true, Value = 1 }));
        Assert.Throws<ScribeSerializationException>(
            () => ScribeSerializer.Serialize(new WhenBadSyntax { Flag = true, Value = 1 }));
    }

    [Fact]
    public void LayoutHash_Includes_Condition_Literal()
    {
        Assert.NotEqual(ScribeDebug.LayoutHash<WhenHashA>(), ScribeDebug.LayoutHash<WhenHashB>());
        Assert.Contains("Mode == 1", ScribeDebug.DumpLayout<WhenHashA>());
        Assert.Contains("Mode == 2", ScribeDebug.DumpLayout<WhenHashB>());
    }
}
