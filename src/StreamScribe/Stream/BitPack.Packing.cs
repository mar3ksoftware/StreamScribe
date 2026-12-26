namespace StreamScribe.Stream;

public static partial class BitPack
{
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
