using System.Diagnostics;

namespace StreamScribe.Stream.Extensions;

/// <summary>
///     Provides extension methods for performing bitwise operations on <see cref="short" /> values.
/// </summary>
public static class Int16BitwiseExtensions
{
    /// <summary>
    ///     Clears the bit at the specified position in the given <see cref="short" /> value.
    /// </summary>
    /// <param name="this">The <see cref="short" /> value to modify.</param>
    /// <param name="position">The position of the bit to clear (0-based index).</param>
    /// <returns>The modified <see cref="short" /> value with the specified bit cleared.</returns>
    public static short ClearBit(this short @this, int position)
    {
        AssertPositionInRange(position);
        @this &= (short)~(1 << position);
        return @this;
    }

    /// <summary>
    ///     Clears the specified flag in the given <see cref="short" /> value.
    /// </summary>
    /// <param name="this">The <see cref="short" /> value to modify.</param>
    /// <param name="flag">The flag to clear.</param>
    /// <returns>The modified <see cref="short" /> value with the specified flag cleared.</returns>
    public static short ClearFlag(this ref short @this, short flag)
    {
        @this &= (short)~flag;
        return @this;
    }

    /// <summary>
    ///     Extracts a value from the given <see cref="short" /> value by shifting and masking.
    /// </summary>
    /// <param name="this">The <see cref="short" /> value to extract from.</param>
    /// <param name="position">The position to start extracting from (0-based index).</param>
    /// <param name="amount">The number of bits to extract.</param>
    /// <returns>The extracted value as a <see cref="short" />.</returns>
    public static short ExtractValue(this short @this, int position, int amount)
    {
        AssertPositionInRange(position);
        Debug.Assert(amount > 0);
        Debug.Assert(amount + position <= 16);
        return (short)(CreateMask(amount) & (@this >> position));
    }

    /// <summary>
    ///     Checks if the specified flag is set in the given <see cref="short" /> value.
    /// </summary>
    /// <param name="this">The <see cref="short" /> value to check.</param>
    /// <param name="flag">The flag to check.</param>
    /// <returns><c>true</c> if the flag is set; otherwise, <c>false</c>.</returns>
    public static bool HasFlag(this short @this, short flag)
    {
        return (@this & flag) == flag;
    }

    /// <summary>
    ///     Inserts a value into the given <see cref="short" /> value at the specified position.
    /// </summary>
    /// <param name="this">The <see cref="short" /> value to modify.</param>
    /// <param name="position">The position to insert the value at (0-based index).</param>
    /// <param name="value">The value to insert.</param>
    /// <returns>The modified <see cref="short" /> value with the inserted value.</returns>
    public static short InsertValue(this short @this, int position, short value)
    {
        AssertPositionInRange(position);
        var shiftedValue = value << position;
        Debug.Assert(shiftedValue >> position == value);
        @this |= (short)shiftedValue;
        return @this;
    }

    /// <summary>
    ///     Checks if the bit at the specified position is set in the given <see cref="short" /> value.
    /// </summary>
    /// <param name="this">The <see cref="short" /> value to check.</param>
    /// <param name="position">The position of the bit to check (0-based index).</param>
    /// <returns><c>true</c> if the bit is set; otherwise, <c>false</c>.</returns>
    public static bool IsBitSet(this short @this, int position)
    {
        AssertPositionInRange(position);
        return (@this & (1 << position)) != 0;
    }

    /// <summary>
    ///     Sets the bit at the specified position in the given <see cref="short" /> value.
    /// </summary>
    /// <param name="this">The <see cref="short" /> value to modify.</param>
    /// <param name="position">The position of the bit to set (0-based index).</param>
    /// <returns>The modified <see cref="short" /> value with the bit set.</returns>
    public static short SetBit(this short @this, int position)
    {
        AssertPositionInRange(position);
        @this |= (short)(1 << position);
        return @this;
    }

    /// <summary>
    ///     Sets the specified flag in the given <see cref="short" /> value.
    /// </summary>
    /// <param name="this">The <see cref="short" /> value to modify.</param>
    /// <param name="flag">The flag to set.</param>
    /// <returns>The modified <see cref="short" /> value with the flag set.</returns>
    public static short SetFlag(this short @this, short flag)
    {
        @this |= flag;
        return @this;
    }

    [Conditional("DEBUG")]
    private static void AssertPositionInRange(int position)
    {
        Debug.Assert(position is >= 0 and < 16);
    }

    private static short CreateMask(int amount)
    {
        if (amount > 15)
            return 0;

        return (short)((1 << amount) - 1);
    }
}
