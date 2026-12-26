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
public static partial class BitPack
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
}
