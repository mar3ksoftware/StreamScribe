using System.Reflection;
using StreamScribe.Serialization;
using StreamScribe.Stream;

namespace StreamScribe.Tests.Serialization;

[ScribeSerializable]
internal sealed partial class WhenPacket
{
    [ScribeField(0)] public bool HasPayload { get; set; }

    [ScribeField(1, When = nameof(HasPayload))] public int Payload { get; set; }

    [ScribeField(2)] public byte Trailer { get; set; }
}

[ScribeSerializable]
internal sealed partial class WhenChain
{
    [ScribeField(0)] public bool A { get; set; }

    [ScribeField(1, When = nameof(A))] public bool B { get; set; }

    [ScribeField(2, When = nameof(B))] public int C { get; set; }
}

[ScribeSerializable]
internal sealed partial class WhenBitFlag
{
    [ScribeField(0, BitWidth = 1)] public bool Flag { get; set; }

    [ScribeField(1, When = nameof(Flag))] public ushort Value { get; set; }
}

[ScribeSerializable]
internal sealed partial class WhenCounted
{
    [ScribeField(0)] public bool HasData { get; set; }

    [ScribeField(1)] public uint Length { get; set; }

    [ScribeField(2, When = nameof(HasData), CountFrom = nameof(Length))] public byte[] Data { get; set; } = Array.Empty<byte>();
}

public sealed class ScribeWhenTests
{
    private static byte[] GeneratedBytes<T>(T value)
    {
        using var stream = StreamBuilder.CreateMutable();
        typeof(T).GetMethod("ScribeWriteTo", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public)!
            .Invoke(value, new object[] { stream });
        return stream.ToArraySafe();
    }

    [Fact]
    public void Present_Member_Writes_And_Reads_On_Both_Backends()
    {
        var value = new WhenPacket { HasPayload = true, Payload = 42, Trailer = 7 };
        var reflection = ScribeSerializer.Serialize(value);
        Assert.Equal(reflection, GeneratedBytes(value));

        var reflectionBack = ScribeSerializer.Deserialize<WhenPacket>(reflection);
        Assert.True(reflectionBack.HasPayload);
        Assert.Equal(42, reflectionBack.Payload);
        Assert.Equal(7, reflectionBack.Trailer);

        using var read = StreamBuilder.CreateImmutable(reflection);
        var generatedBack = WhenPacket.ScribeReadFrom(read);
        Assert.Equal(42, generatedBack.Payload);
    }

    [Fact]
    public void Absent_Member_Is_Skipped_And_Defaults()
    {
        var value = new WhenPacket { HasPayload = false, Payload = 42, Trailer = 7 };
        var reflection = ScribeSerializer.Serialize(value);
        Assert.Equal(new byte[] { 0x00, 0x07 }, reflection);
        Assert.Equal(reflection, GeneratedBytes(value));

        var back = ScribeSerializer.Deserialize<WhenPacket>(reflection);
        Assert.False(back.HasPayload);
        Assert.Equal(0, back.Payload);
        Assert.Equal(7, back.Trailer);

        using var read = StreamBuilder.CreateImmutable(reflection);
        Assert.Equal(0, WhenPacket.ScribeReadFrom(read).Payload);
    }

    [Fact]
    public void Chains_Follow_Runtime_Flag_Values()
    {
        var all = new WhenChain { A = true, B = true, C = 9 };
        Assert.Equal(ScribeSerializer.Serialize(all), GeneratedBytes(all));

        var mid = new WhenChain { A = true, B = false, C = 9 };
        var midBytes = ScribeSerializer.Serialize(mid);
        Assert.Equal(midBytes, GeneratedBytes(mid));
        Assert.Equal(2, midBytes.Length);
        var midBack = ScribeSerializer.Deserialize<WhenChain>(midBytes);
        Assert.True(midBack.A);
        Assert.False(midBack.B);
        Assert.Equal(0, midBack.C);

        var none = new WhenChain { A = false, B = false, C = 9 };
        var noneBytes = ScribeSerializer.Serialize(none);
        Assert.Equal(new byte[] { 0x00 }, noneBytes);
        Assert.Equal(noneBytes, GeneratedBytes(none));
    }

    [Fact]
    public void Bit_Field_Can_Gate_A_Member()
    {
        var on = new WhenBitFlag { Flag = true, Value = 0x1234 };
        var onBytes = ScribeSerializer.Serialize(on);
        Assert.Equal(onBytes, GeneratedBytes(on));
        Assert.Equal(3, onBytes.Length);

        var off = new WhenBitFlag { Flag = false, Value = 0x1234 };
        var offBytes = ScribeSerializer.Serialize(off);
        Assert.Equal(new byte[] { 0x00 }, offBytes);
        Assert.Equal(offBytes, GeneratedBytes(off));

        var back = ScribeSerializer.Deserialize<WhenBitFlag>(offBytes);
        Assert.False(back.Flag);
        Assert.Equal(0, back.Value);
    }

    [Fact]
    public void Conditional_CountFrom_Unconditional_Source_Works()
    {
        var full = new WhenCounted { HasData = true, Length = 2, Data = new byte[] { 0xAA, 0xBB } };
        var fullBytes = ScribeSerializer.Serialize(full);
        Assert.Equal(new byte[] { 0x01, 0x02, 0x00, 0x00, 0x00, 0xAA, 0xBB }, fullBytes);
        Assert.Equal(fullBytes, GeneratedBytes(full));

        var back = ScribeSerializer.Deserialize<WhenCounted>(fullBytes);
        Assert.Equal(full.Data, back.Data);

        var empty = new WhenCounted { HasData = false, Length = 2, Data = new byte[] { 0xAA, 0xBB } };
        var emptyBytes = ScribeSerializer.Serialize(empty);
        Assert.Equal(new byte[] { 0x00, 0x02, 0x00, 0x00, 0x00 }, emptyBytes);
        Assert.Equal(emptyBytes, GeneratedBytes(empty));
        Assert.Null(ScribeSerializer.Deserialize<WhenCounted>(emptyBytes).Data);
    }

    [ScribeSerializable]
    private sealed class BadWhenMissing
    {
        [ScribeField(0)] public bool Flag { get; set; }

        [ScribeField(1, When = "Nope")] public int Value { get; set; }
    }

    [ScribeSerializable]
    private sealed class BadWhenType
    {
        [ScribeField(0)] public int Flag { get; set; }

        [ScribeField(1, When = nameof(Flag))] public int Value { get; set; }
    }

    [ScribeSerializable]
    private sealed class BadWhenBit
    {
        [ScribeField(0)] public bool Flag { get; set; }

        [ScribeField(0, BitWidth = 2, When = nameof(Flag))] public uint Value { get; set; }
    }

    [ScribeSerializable]
    private sealed class BadWhenOptional
    {
        [ScribeField(0)] public bool Flag { get; set; }

        [ScribeField(1, When = nameof(Flag), Optional = true)] public int Value { get; set; }
    }

    [ScribeSerializable]
    private sealed class BadWhenConditionalCount
    {
        [ScribeField(0)] public bool Flag { get; set; }

        [ScribeField(1, When = nameof(Flag))] public uint Length { get; set; }

        [ScribeField(2, CountFrom = nameof(Length))] public byte[] Data { get; set; } = Array.Empty<byte>();
    }

    public static IEnumerable<object[]> InvalidWhenModels()
    {
        yield return new object[] { new BadWhenMissing() };
        yield return new object[] { new BadWhenType() };
        yield return new object[] { new BadWhenBit() };
        yield return new object[] { new BadWhenOptional() };
        yield return new object[] { new BadWhenConditionalCount() };
    }

    [Theory]
    [MemberData(nameof(InvalidWhenModels))]
    public void Invalid_When_Models_Throw(object model)
    {
        using var stream = StreamBuilder.CreateMutable();
        Assert.Throws<ScribeSerializationException>(() => ScribeSerializer.Serialize(model, stream));
    }
}
