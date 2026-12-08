using System.Diagnostics;

namespace StreamScribe.Stream.Extensions;


/// <summary>
///     Provides extension methods for performing bitwise operations on <see cref="long" /> values.
/// </summary>
public static class Int64BitwiseExtensions
{
    /// <summary>
    ///     Clears the bit at the specified position in the given <see cref="long" /> value.
    /// </summary>
    /// <param name="this">The <see cref="long" /> value to modify.</param>
    /// <param name="position">The position of the bit to clear (0-based index).</param>
    /// <returns>The modified <see cref="long" /> value with the specified bit cleared.</returns>
    public static long ClearBit(this long @this, int position)
    {
        AssertPositionInRange(position);
        @this &= ~(1L << position);
        return @this;
    }

    /// <summary>
    ///     Clears the specified flag in the given <see cref="long" /> value.
    /// </summary>
    /// <param name="this">The <see cref="long" /> value to modify.</param>
    /// <param name="flag">The flag to clear.</param>
    /// <returns>The modified <see cref="long" /> value with the specified flag cleared.</returns>
    public static long ClearFlag(this ref long @this, long flag)
    {
        @this &= ~flag;
        return @this;
    }

    /// <summary>
    ///     Extracts a value from the specified position and amount of bits in the given <see cref="long" /> value.
    /// </summary>
    /// <param name="this">The <see cref="long" /> value to extract from.</param>
    /// <param name="position">The position of the first bit to extract (0-based index).</param>
    /// <param name="amount">The number of bits to extract.</param>
    /// <returns>The extracted value as a <see cref="long" />.</returns>
    public static long ExtractValue(this long @this, int position, int amount)
    {
        AssertPositionInRange(position);
        Debug.Assert(amount > 0);
        Debug.Assert(amount + position <= 64);
        return CreateMask(amount) & (@this >> position);
    }

    /// <summary>
    ///     Checks if the specified flag is set in the given <see cref="long" /> value.
    /// </summary>
    /// <param name="this">The <see cref="long" /> value to check   .</param>
    /// <param name="flag">The flag to check.</param>
    /// <returns><c>true</c> if the flag is set; otherwise, <c>false</c>.</returns>
    public static bool HasFlag(this long @this, long flag)
    {
        return (@this & flag) == flag;
    }

    /// <summary>
    ///     Inserts a value at the specified position in the given <see cref="long" /> value.
    /// </summary>
    /// <param name="this">The <see cref="long" /> value to modify.</param>
    /// <param name="position">The position at which to insert the value (0-based index).</param>
    /// <param name="value">The value to insert.</param>
    /// <returns>The modified <see cref="long" /> value with the specified value inserted.</returns>
    public static long InsertValue(this long @this, int position, long value)
    {
        AssertPositionInRange(position);
        var shiftedValue = value << position;
        Debug.Assert(shiftedValue >> position == value);
        @this |= shiftedValue;
        return @this;
    }

    /// <summary>
    ///     Checks if the bit at the specified position is set in the given <see cref="long" /> value.
    /// </summary>
    /// <param name="this">The <see cref="long" /> value to check.</param>
    /// <param name="position">The position of the bit to check (0-based index).</param>
    /// <returns><c>true</c> if the bit is set; otherwise, <c>false</c>.</returns>
    public static bool IsBitSet(this long @this, int position)
    {
        AssertPositionInRange(position);
        return (@this & (1L << position)) != 0;
    }

    /// <summary>
    ///     Sets the bit at the specified position in the given <see cref="long" /> value.
    /// </summary>
    /// <param name="this">The <see cref="long" /> value to modify.</param>
    /// <param name="position">The position of the bit to set (0-based index).</param>
    /// <returns>The modified <see cref="long" /> value with the specified bit set.</returns>
    public static long SetBit(this long @this, int position)
    {
        AssertPositionInRange(position);
        @this |= 1L << position;
        return @this;
    }

    /// <summary>
    ///     Sets the specified flag in the given <see cref="long" /> value.
    /// </summary>
    /// <param name="this">The <see cref="long" /> value to modify.</param>
    /// <param name="flag">The flag to set.</param>
    /// <returns>The modified <see cref="long" /> value with the specified flag set.</returns>
    public static long SetFlag(this long @this, long flag)
    {
        @this |= flag;
        return @this;
    }

    [Conditional("DEBUG")]
    private static void AssertPositionInRange(int position)
    {
        Debug.Assert(position is >= 0 and < 64);
    }

    private static long CreateMask(int amount)
    {
        if (amount > 63)
            return ~0L;

        return (1L << amount) - 1;
    }
}
