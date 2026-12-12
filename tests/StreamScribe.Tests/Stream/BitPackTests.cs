using StreamScribe.Stream;

namespace StreamScribe.Tests.Stream;

public sealed class BitPackTests
{
    [Fact]
    public void Get_Set_Roundtrip_UInt32()
    {
        uint raw = 0;
        raw = BitPack.SetBits(raw, 0, 2, 0b11);
        raw = BitPack.SetBits(raw, 2, 3, 0b101);
        raw = BitPack.SetBits(raw, 5, 27, 0x123u);
        Assert.Equal(0b11u, BitPack.GetBits(raw, 0, 2));
        Assert.Equal(0b101u, BitPack.GetBits(raw, 2, 3));
        Assert.Equal(0x123u, BitPack.GetBits(raw, 5, 27));
    }

    [Fact]
    public void Set_Replaces_Existing_Bits()
    {
        var raw = BitPack.SetBits(0xFFu, 0, 8, 0u);
        Assert.Equal(0u, raw);
        raw = BitPack.SetBits(0b1111u, 0, 2, 0b00u);
        Assert.Equal(0b1100u, raw);
    }

    [Fact]
    public void Signed_Roundtrip()
    {
        var raw = BitPack.SetSignedBits(0u, 0, 4, -3);
        Assert.Equal(-3, BitPack.GetSignedBits(raw, 0, 4));
        raw = BitPack.SetSignedBits(raw, 4, 4, 7);
        Assert.Equal(7, BitPack.GetSignedBits(raw, 4, 4));
        Assert.Equal(-3, BitPack.GetSignedBits(raw, 0, 4));
    }

    [Fact]
    public void Pack_Unpack_Roundtrip()
    {
        var packed = BitPack.PackUInt32((2, 2), (5, 3), (0x123, 27));
        Assert.Equal(0x2476u, packed);
        Assert.Equal(new uint[] { 2, 5, 0x123 }, BitPack.UnpackUInt32(packed, 2, 3, 27));
    }

    [Fact]
    public void Byte_And_Ulong_Widths_Work()
    {
        byte b = BitPack.SetBits((byte)0, 6, 2, (byte)0b10);
        Assert.Equal(0b10000000, b);
        Assert.Equal(0b10, BitPack.GetBits(b, 6, 2));

        ulong g = BitPack.SetBits(0UL, 60, 4, 0xAuL);
        Assert.Equal(0xAuL, BitPack.GetBits(g, 60, 4));
        Assert.Equal(-1L, BitPack.GetSignedBits(ulong.MaxValue, 0, 64));
    }

    [Fact]
    public void Out_Of_Range_Throws()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => BitPack.GetBits(0u, 31, 2));
        Assert.Throws<ArgumentOutOfRangeException>(() => BitPack.SetBits(0u, 0, 2, 4u));
        Assert.Throws<ArgumentOutOfRangeException>(() => BitPack.SetSignedBits(0u, 0, 4, 8));
        Assert.Throws<ArgumentOutOfRangeException>(() => BitPack.PackUInt32((1, 31), (1, 2)));
        Assert.Throws<ArgumentOutOfRangeException>(() => BitPack.MaskUInt32(33));
    }
}
