namespace StreamScribe.Stream;

public static partial class BitPack
{
    /// <summary>
    /// Extracts a signed (two's complement, sign-extended) field from a byte.
    /// </summary>
    /// <param name="raw">The packed value.</param>
    /// <param name="offset">Least-significant-bit-based offset, 0..7.</param>
    /// <param name="count">Number of bits, 1..8.</param>
    /// <returns>The sign-extended field value.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The range is outside the 8-bit unit.</exception>
    public static sbyte GetSignedBits(byte raw, int offset, int count)
    {
        CheckRange(8, offset, count);
        var field = (uint)(raw >> offset) & MaskUInt32(count);
        if (count < 8 && (field & ((uint)1 << (count - 1))) != 0)
        {
            field |= ~MaskUInt32(count);
        }

        return (sbyte)field;
    }

    /// <summary>
    /// Extracts a signed (two's complement, sign-extended) field from a 16-bit value.
    /// </summary>
    /// <param name="raw">The packed value.</param>
    /// <param name="offset">Least-significant-bit-based offset, 0..15.</param>
    /// <param name="count">Number of bits, 1..16.</param>
    /// <returns>The sign-extended field value.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The range is outside the 16-bit unit.</exception>
    public static short GetSignedBits(ushort raw, int offset, int count)
    {
        CheckRange(16, offset, count);
        var field = (uint)(raw >> offset) & MaskUInt32(count);
        if (count < 16 && (field & ((uint)1 << (count - 1))) != 0)
        {
            field |= ~MaskUInt32(count);
        }

        return (short)field;
    }

    /// <summary>
    /// Extracts a signed (two's complement, sign-extended) field from a 32-bit value.
    /// </summary>
    /// <param name="raw">The packed value.</param>
    /// <param name="offset">Least-significant-bit-based offset, 0..31.</param>
    /// <param name="count">Number of bits, 1..32.</param>
    /// <returns>The sign-extended field value.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The range is outside the 32-bit unit.</exception>
    public static int GetSignedBits(uint raw, int offset, int count)
    {
        CheckRange(32, offset, count);
        var field = (raw >> offset) & MaskUInt32(count);
        if (count < 32 && (field & ((uint)1 << (count - 1))) != 0)
        {
            field |= ~MaskUInt32(count);
        }

        return (int)field;
    }

    /// <summary>
    /// Extracts a signed (two's complement, sign-extended) field from a 64-bit value.
    /// </summary>
    /// <param name="raw">The packed value.</param>
    /// <param name="offset">Least-significant-bit-based offset, 0..63.</param>
    /// <param name="count">Number of bits, 1..64.</param>
    /// <returns>The sign-extended field value.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The range is outside the 64-bit unit.</exception>
    public static long GetSignedBits(ulong raw, int offset, int count)
    {
        CheckRange(64, offset, count);
        var field = (raw >> offset) & MaskUInt64(count);
        if (count < 64 && (field & ((ulong)1 << (count - 1))) != 0)
        {
            field |= ~MaskUInt64(count);
        }

        return (long)field;
    }

    /// <summary>
    /// Replaces a signed (two's complement) field in a byte.
    /// </summary>
    /// <param name="raw">The packed value.</param>
    /// <param name="offset">Least-significant-bit-based offset, 0..7.</param>
    /// <param name="count">Number of bits, 1..8.</param>
    /// <param name="field">The new field value; must fit in the signed <paramref name="count"/>-bit range.</param>
    /// <returns>The packed value with the field replaced.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The range is invalid or the field does not fit.</exception>
    public static byte SetSignedBits(byte raw, int offset, int count, sbyte field)
    {
        CheckRange(8, offset, count);
        CheckSignedFits(field, count, nameof(field));
        var mask = (byte)MaskUInt32(count);
        return (byte)((raw & ~(mask << offset)) | (((byte)field & mask) << offset));
    }

    /// <summary>
    /// Replaces a signed (two's complement) field in a 16-bit value.
    /// </summary>
    /// <param name="raw">The packed value.</param>
    /// <param name="offset">Least-significant-bit-based offset, 0..15.</param>
    /// <param name="count">Number of bits, 1..16.</param>
    /// <param name="field">The new field value; must fit in the signed <paramref name="count"/>-bit range.</param>
    /// <returns>The packed value with the field replaced.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The range is invalid or the field does not fit.</exception>
    public static ushort SetSignedBits(ushort raw, int offset, int count, short field)
    {
        CheckRange(16, offset, count);
        CheckSignedFits(field, count, nameof(field));
        var mask = (ushort)MaskUInt32(count);
        return (ushort)((raw & ~(mask << offset)) | (((ushort)field & mask) << offset));
    }

    /// <summary>
    /// Replaces a signed (two's complement) field in a 32-bit value.
    /// </summary>
    /// <param name="raw">The packed value.</param>
    /// <param name="offset">Least-significant-bit-based offset, 0..31.</param>
    /// <param name="count">Number of bits, 1..32.</param>
    /// <param name="field">The new field value; must fit in the signed <paramref name="count"/>-bit range.</param>
    /// <returns>The packed value with the field replaced.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The range is invalid or the field does not fit.</exception>
    public static uint SetSignedBits(uint raw, int offset, int count, int field)
    {
        CheckRange(32, offset, count);
        CheckSignedFits(field, count, nameof(field));
        var mask = MaskUInt32(count);
        return (raw & ~(mask << offset)) | (((uint)field & mask) << offset);
    }

    /// <summary>
    /// Replaces a signed (two's complement) field in a 64-bit value.
    /// </summary>
    /// <param name="raw">The packed value.</param>
    /// <param name="offset">Least-significant-bit-based offset, 0..63.</param>
    /// <param name="count">Number of bits, 1..64.</param>
    /// <param name="field">The new field value; must fit in the signed <paramref name="count"/>-bit range.</param>
    /// <returns>The packed value with the field replaced.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The range is invalid or the field does not fit.</exception>
    public static ulong SetSignedBits(ulong raw, int offset, int count, long field)
    {
        CheckRange(64, offset, count);
        CheckSignedFits(field, count, nameof(field));
        var mask = MaskUInt64(count);
        return (raw & ~(mask << offset)) | (((ulong)field & mask) << offset);
    }
}
