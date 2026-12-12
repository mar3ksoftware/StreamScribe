namespace StreamScribe.Stream;

/// <summary>
/// Width-agnostic bit manipulation utilities for protocol work: carving small
/// flag/value fields out of packed integers and packing them back.
/// </summary>
/// <remarks>
/// <para>
/// Bit 0 is always the least significant bit of the storage unit, and counts run
/// upward from there. For example, "the first 2 bits" of a <c>uint</c> means
/// offset 0, width 2 (mask <c>0b11</c>).
/// </para>
/// <para>
/// Unlike the width-specific bitwise extensions (which validate positions with
/// debug-only assertions), every method here validates its arguments in all builds
/// and throws <see cref="ArgumentOutOfRangeException"/> on misuse.
/// </para>
/// </remarks>
public static class BitPack
{
    /// <summary>
    /// Returns a <c>uint</c> mask with the lowest <paramref name="count"/> bits set.
    /// </summary>
    /// <param name="count">Number of bits, from 0 to 32.</param>
    /// <returns>A mask such as <c>0b111</c> for <paramref name="count"/> 3.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="count"/> is outside 0..32.</exception>
    public static uint MaskUInt32(int count)
    {
        if (count < 0 || count > 32)
        {
            throw new ArgumentOutOfRangeException(nameof(count), count, "Count must be in 0..32.");
        }

        return count >= 32 ? uint.MaxValue : ((uint)1 << count) - 1;
    }

    /// <summary>
    /// Returns a <c>ulong</c> mask with the lowest <paramref name="count"/> bits set.
    /// </summary>
    /// <param name="count">Number of bits, from 0 to 64.</param>
    /// <returns>A mask with the lowest <paramref name="count"/> bits set.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="count"/> is outside 0..64.</exception>
    public static ulong MaskUInt64(int count)
    {
        if (count < 0 || count > 64)
        {
            throw new ArgumentOutOfRangeException(nameof(count), count, "Count must be in 0..64.");
        }

        return count >= 64 ? ulong.MaxValue : ((ulong)1 << count) - 1;
    }

    /// <summary>
    /// Extracts <paramref name="count"/> bits at <paramref name="offset"/> from a byte.
    /// </summary>
    /// <param name="raw">The packed value.</param>
    /// <param name="offset">Least-significant-bit-based offset, 0..7.</param>
    /// <param name="count">Number of bits, 1..8.</param>
    /// <returns>The extracted field, right-aligned.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The range is outside the 8-bit unit.</exception>
    public static byte GetBits(byte raw, int offset, int count)
    {
        CheckRange(8, offset, count);
        return (byte)((raw >> offset) & MaskUInt32(count));
    }

    /// <summary>
    /// Extracts <paramref name="count"/> bits at <paramref name="offset"/> from a 16-bit value.
    /// </summary>
    /// <param name="raw">The packed value.</param>
    /// <param name="offset">Least-significant-bit-based offset, 0..15.</param>
    /// <param name="count">Number of bits, 1..16.</param>
    /// <returns>The extracted field, right-aligned.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The range is outside the 16-bit unit.</exception>
    public static ushort GetBits(ushort raw, int offset, int count)
    {
        CheckRange(16, offset, count);
        return (ushort)((raw >> offset) & MaskUInt32(count));
    }

    /// <summary>
    /// Extracts <paramref name="count"/> bits at <paramref name="offset"/> from a 32-bit value.
    /// </summary>
    /// <param name="raw">The packed value.</param>
    /// <param name="offset">Least-significant-bit-based offset, 0..31.</param>
    /// <param name="count">Number of bits, 1..32.</param>
    /// <returns>The extracted field, right-aligned.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The range is outside the 32-bit unit.</exception>
    public static uint GetBits(uint raw, int offset, int count)
    {
        CheckRange(32, offset, count);
        return (raw >> offset) & MaskUInt32(count);
    }

    /// <summary>
    /// Extracts <paramref name="count"/> bits at <paramref name="offset"/> from a 64-bit value.
    /// </summary>
    /// <param name="raw">The packed value.</param>
    /// <param name="offset">Least-significant-bit-based offset, 0..63.</param>
    /// <param name="count">Number of bits, 1..64.</param>
    /// <returns>The extracted field, right-aligned.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The range is outside the 64-bit unit.</exception>
    public static ulong GetBits(ulong raw, int offset, int count)
    {
        CheckRange(64, offset, count);
        return (raw >> offset) & MaskUInt64(count);
    }

    /// <summary>
    /// Replaces <paramref name="count"/> bits at <paramref name="offset"/> in a byte.
    /// </summary>
    /// <param name="raw">The packed value.</param>
    /// <param name="offset">Least-significant-bit-based offset, 0..7.</param>
    /// <param name="count">Number of bits, 1..8.</param>
    /// <param name="field">The new field value; must fit in <paramref name="count"/> bits.</param>
    /// <returns>The packed value with the field replaced.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The range is invalid or the field does not fit.</exception>
    public static byte SetBits(byte raw, int offset, int count, byte field)
    {
        CheckRange(8, offset, count);
        CheckFits(field, count, nameof(field));
        var mask = (byte)MaskUInt32(count);
        return (byte)((raw & ~(mask << offset)) | ((field & mask) << offset));
    }

    /// <summary>
    /// Replaces <paramref name="count"/> bits at <paramref name="offset"/> in a 16-bit value.
    /// </summary>
    /// <param name="raw">The packed value.</param>
    /// <param name="offset">Least-significant-bit-based offset, 0..15.</param>
    /// <param name="count">Number of bits, 1..16.</param>
    /// <param name="field">The new field value; must fit in <paramref name="count"/> bits.</param>
    /// <returns>The packed value with the field replaced.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The range is invalid or the field does not fit.</exception>
    public static ushort SetBits(ushort raw, int offset, int count, ushort field)
    {
        CheckRange(16, offset, count);
        CheckFits(field, count, nameof(field));
        var mask = (ushort)MaskUInt32(count);
        return (ushort)((raw & ~(mask << offset)) | ((field & mask) << offset));
    }

    /// <summary>
    /// Replaces <paramref name="count"/> bits at <paramref name="offset"/> in a 32-bit value.
    /// </summary>
    /// <param name="raw">The packed value.</param>
    /// <param name="offset">Least-significant-bit-based offset, 0..31.</param>
    /// <param name="count">Number of bits, 1..32.</param>
    /// <param name="field">The new field value; must fit in <paramref name="count"/> bits.</param>
    /// <returns>The packed value with the field replaced.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The range is invalid or the field does not fit.</exception>
    public static uint SetBits(uint raw, int offset, int count, uint field)
    {
        CheckRange(32, offset, count);
        CheckFits(field, count, nameof(field));
        var mask = MaskUInt32(count);
        return (raw & ~(mask << offset)) | ((field & mask) << offset);
    }

    /// <summary>
    /// Replaces <paramref name="count"/> bits at <paramref name="offset"/> in a 64-bit value.
    /// </summary>
    /// <param name="raw">The packed value.</param>
    /// <param name="offset">Least-significant-bit-based offset, 0..63.</param>
    /// <param name="count">Number of bits, 1..64.</param>
    /// <param name="field">The new field value; must fit in <paramref name="count"/> bits.</param>
    /// <returns>The packed value with the field replaced.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The range is invalid or the field does not fit.</exception>
    public static ulong SetBits(ulong raw, int offset, int count, ulong field)
    {
        CheckRange(64, offset, count);
        CheckFits(field, count, nameof(field));
        var mask = MaskUInt64(count);
        return (raw & ~(mask << offset)) | ((field & mask) << offset);
    }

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

    /// <summary>
    /// Packs consecutive unsigned fields into a 32-bit value, first field at bit 0.
    /// </summary>
    /// <param name="fields">Field values and widths in pack order (least significant first).</param>
    /// <returns>The packed value.</returns>
    /// <exception cref="ArgumentOutOfRangeException">A width is invalid, the widths exceed 32 bits, or a value does not fit its width.</exception>
    public static uint PackUInt32(params (uint Value, int Width)[] fields)
    {
        ArgumentNullException.ThrowIfNull(fields);
        var packed = 0u;
        var offset = 0;
        foreach (var (value, width) in fields)
        {
            if (width < 1 || width > 32 || offset + width > 32)
            {
                throw new ArgumentOutOfRangeException(nameof(fields), $"Field width {width} at offset {offset} exceeds the 32-bit unit.");
            }

            CheckFits(value, width, nameof(fields));
            packed |= (value & MaskUInt32(width)) << offset;
            offset += width;
        }

        return packed;
    }

    /// <summary>
    /// Packs consecutive unsigned fields into a 64-bit value, first field at bit 0.
    /// </summary>
    /// <param name="fields">Field values and widths in pack order (least significant first).</param>
    /// <returns>The packed value.</returns>
    /// <exception cref="ArgumentOutOfRangeException">A width is invalid, the widths exceed 64 bits, or a value does not fit its width.</exception>
    public static ulong PackUInt64(params (ulong Value, int Width)[] fields)
    {
        ArgumentNullException.ThrowIfNull(fields);
        var packed = 0UL;
        var offset = 0;
        foreach (var (value, width) in fields)
        {
            if (width < 1 || width > 64 || offset + width > 64)
            {
                throw new ArgumentOutOfRangeException(nameof(fields), $"Field width {width} at offset {offset} exceeds the 64-bit unit.");
            }

            CheckFits(value, width, nameof(fields));
            packed |= (value & MaskUInt64(width)) << offset;
            offset += width;
        }

        return packed;
    }

    /// <summary>
    /// Unpacks consecutive unsigned fields from a 32-bit value, first width at bit 0.
    /// </summary>
    /// <param name="raw">The packed value.</param>
    /// <param name="widths">Field widths in unpack order (least significant first).</param>
    /// <returns>The extracted field values, right-aligned, in the same order.</returns>
    /// <exception cref="ArgumentOutOfRangeException">A width is invalid or the widths exceed 32 bits.</exception>
    public static uint[] UnpackUInt32(uint raw, params int[] widths)
    {
        ArgumentNullException.ThrowIfNull(widths);
        var values = new uint[widths.Length];
        var offset = 0;
        for (var i = 0; i < widths.Length; i++)
        {
            if (widths[i] < 1 || widths[i] > 32 || offset + widths[i] > 32)
            {
                throw new ArgumentOutOfRangeException(nameof(widths), $"Field width {widths[i]} at offset {offset} exceeds the 32-bit unit.");
            }

            values[i] = (raw >> offset) & MaskUInt32(widths[i]);
            offset += widths[i];
        }

        return values;
    }

    /// <summary>
    /// Unpacks consecutive unsigned fields from a 64-bit value, first width at bit 0.
    /// </summary>
    /// <param name="raw">The packed value.</param>
    /// <param name="widths">Field widths in unpack order (least significant first).</param>
    /// <returns>The extracted field values, right-aligned, in the same order.</returns>
    /// <exception cref="ArgumentOutOfRangeException">A width is invalid or the widths exceed 64 bits.</exception>
    public static ulong[] UnpackUInt64(ulong raw, params int[] widths)
    {
        ArgumentNullException.ThrowIfNull(widths);
        var values = new ulong[widths.Length];
        var offset = 0;
        for (var i = 0; i < widths.Length; i++)
        {
            if (widths[i] < 1 || widths[i] > 64 || offset + widths[i] > 64)
            {
                throw new ArgumentOutOfRangeException(nameof(widths), $"Field width {widths[i]} at offset {offset} exceeds the 64-bit unit.");
            }

            values[i] = (raw >> offset) & MaskUInt64(widths[i]);
            offset += widths[i];
        }

        return values;
    }

    private static void CheckRange(int unitBits, int offset, int count)
    {
        if (offset < 0 || offset >= unitBits)
        {
            throw new ArgumentOutOfRangeException(nameof(offset), offset, $"Offset must be in 0..{unitBits - 1}.");
        }

        if (count < 1 || count > unitBits || offset + count > unitBits)
        {
            throw new ArgumentOutOfRangeException(nameof(count), count, $"Count must be >= 1 with offset + count <= {unitBits}.");
        }
    }

    private static void CheckFits(ulong field, int count, string name)
    {
        if ((field & ~MaskUInt64(count)) != 0)
        {
            throw new ArgumentOutOfRangeException(name, field, $"Value does not fit in {count} bits.");
        }
    }

    private static void CheckSignedFits(long field, int count, string name)
    {
        if (count >= 64)
        {
            return;
        }

        var min = -(1L << (count - 1));
        var max = (1L << (count - 1)) - 1;
        if (field < min || field > max)
        {
            throw new ArgumentOutOfRangeException(name, field, $"Value does not fit in the signed {count}-bit range [{min}, {max}].");
        }
    }
}
