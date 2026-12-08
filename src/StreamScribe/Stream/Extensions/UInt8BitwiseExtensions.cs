using System.Diagnostics;

namespace StreamScribe.Stream.Extensions;

/// <summary>
///     Provides extension methods for performing bitwise operations on <see cref="byte" /> values.
/// </summary>
public static class UInt8BitwiseExtensions
{

    /// <summary>
    ///     Clears the bit at the specified position in the given byte.
    /// </summary>
    /// <param name="this">The byte value to modify.</param>
    /// <param name="position">The position of the bit to clear (0-based).</param>
    /// <returns>The modified byte with the specified bit cleared.</returns>
    public static byte ClearBit(this byte @this, int position)
    {
        AssertPositionInRange(position);
        @this &= (byte)~(1 << position);
        return @this;
    }

    /// <summary>
    ///     Clears the specified flag in the given byte.
    /// </summary>
    /// <param name="this">The byte value to modify.</param>
    /// <param name="flag">The flag to clear.</param>
    /// <returns>The modified byte with the specified flag cleared.</returns>
    public static byte ClearFlag(this ref byte @this, byte flag)
    {
        @this &= (byte)~flag;
        return @this;
    }

    /// <summary>
    ///     Extracts a value from the specified position in the given byte.
    /// </summary>
    /// <param name="this">The byte value to extract from.</param>
    /// <param name="position">The position of the value to extract (0-based).</param>
    /// <param name="amount">The number of bits to extract.</param>
    public static byte ExtractValue(this byte @this, int position, int amount)
    {
        AssertPositionInRange(position);
        Debug.Assert(amount > 0);
        Debug.Assert(amount + position <= 8);
        return (byte)(CreateMask(amount) & (@this >> position));
    }

    /// <summary>
    ///     Checks if the specified flag is set in the given byte.
    /// </summary>
    /// <param name="this">The byte value to check.</param>
    /// <param name="flag">The flag to check.</param>
    /// <returns><c>true</c> if the flag is set; otherwise, <c>false</c>.</returns>
    public static bool HasFlag(this byte @this, byte flag)
    {
        return (@this & flag) == flag;
    }

    /// <summary>
    ///     Inserts a value at the specified position in the given byte.
    /// </summary>
    /// <param name="this">The byte value to modify.</param>
    /// <param name="position">The position to insert the value (0-based).</param>
    /// <param name="value">The value to insert.</param>
    /// <returns>The modified byte with the value inserted.</returns>
    public static byte InsertValue(this byte @this, int position, byte value)
    {
        AssertPositionInRange(position);
        var shiftedValue = value << position;
        Debug.Assert(shiftedValue >> position == value);
        @this |= (byte)shiftedValue;
        return @this;
    }

    /// <summary>
    ///     Checks if the specified bit is set in the given byte.
    /// </summary>
    /// <param name="this">The byte value to check.</param>
    /// <param name="position">The position of the bit to check (0-based).</param>
    /// <returns><c>true</c> if the bit is set; otherwise, <c>false</c>.</returns>
    public static bool IsBitSet(this byte @this, int position)
    {
        AssertPositionInRange(position);
        return (@this & (1 << position)) != 0;
    }

    /// <summary>
    ///     Sets the specified bit in the given byte.
    /// </summary>
    /// <param name="this">The byte value to modify.</param>
    /// <param name="position">The position of the bit to set (0-based).</param>
    /// <returns>The modified byte with the bit set.</returns>
    public static byte SetBit(this byte @this, int position)
    {
        AssertPositionInRange(position);
        @this |= (byte)(1 << position);
        return @this;
    }

    /// <summary>
    ///     Sets the specified flag in the given byte.
    /// </summary>
    /// <param name="this">The byte value to modify.</param>
    /// <param name="flag">The flag to set.</param>
    /// <returns>The modified byte with the flag set.</returns>
    public static byte SetFlag(this byte @this, byte flag)
    {
        @this |= flag;
        return @this;
    }

    [Conditional("DEBUG")]
    private static void AssertPositionInRange(int position)
    {
        Debug.Assert(position is >= 0 and < 8);
    }

    private static byte CreateMask(int amount)
    {
        if (amount > 7)
            return 0;

        return (byte)((1 << amount) - 1);
    }
}
