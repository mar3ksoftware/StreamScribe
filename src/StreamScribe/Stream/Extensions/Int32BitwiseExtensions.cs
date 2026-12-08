using System.Diagnostics;

namespace StreamScribe.Stream.Extensions;

/// <summary>
///     Provides extension methods for performing bitwise operations on 32-bit integers.
/// </summary>
public static class Int32BitwiseExtensions
{

    /// <summary>
    ///     Clears the bit at the specified position in the integer.
    /// </summary>
    /// <param name="this">The integer to modify.</param>
    /// <param name="position">The position of the bit to clear (0-based).</param>
    /// <returns>The modified integer with the specified bit cleared.</returns>
    public static int ClearBit(this int @this, int position)
    {
        AssertPositionInRange(position);
        @this &= ~(1 << position);
        return @this;
    }

    /// <summary>
    ///     Clears the specified flag in the given integer value.
    /// </summary>
    /// <param name="this">The integer value to modify.</param>
    /// <param name="flag">The flag to clear.</param>
    /// <returns>The modified integer value with the specified flag cleared.</returns>
    public static int ClearFlag(this ref int @this, int flag)
    {
        @this &= ~flag;
        return @this;
    }

    /// <summary>
    ///     Extracts a value from the given integer value by shifting and masking.
    /// </summary>
    /// <param name="this">The integer value to extract from.</param>
    /// <param name="position">The position to start extracting from (0-based index).</param>
    /// <param name="amount">The number of bits to extract.</param>
    /// <returns>The extracted value as an integer.</returns>
    public static int ExtractValue(this int @this, int position, int amount)
    {
        AssertPositionInRange(position);
        Debug.Assert(amount > 0);
        Debug.Assert(amount + position <= 32);
        return CreateMask(amount) & (@this >> position);
    }

    /// <summary>
    ///     Checks if the specified flag is set in the given integer value.
    /// </summary>
    /// <param name="this">The integer value to check.</param>
    /// <param name="flag">The flag to check.</param>
    /// <returns><c>true</c> if the flag is set; otherwise, <c>false</c>.</returns>
    public static bool HasFlag(this int @this, int flag)
    {
        return (@this & flag) == flag;
    }

    /// <summary>
    ///     Inserts a value into the given integer value at the specified position.
    /// </summary>
    /// <param name="this">The integer value to modify.</param>
    /// <param name="position">The position to insert the value at (0-based index).</param>
    /// <param name="value">The value to insert.</param>
    /// <returns>The modified integer value with the inserted value.</returns>
    public static int InsertValue(this int @this, int position, int value)
    {
        AssertPositionInRange(position);
        var shiftedValue = value << position;
        Debug.Assert(shiftedValue >> position == value);
        @this |= shiftedValue;
        return @this;
    }

    /// <summary>
    ///     Checks if the bit at the specified position is set in the given integer value.
    /// </summary>
    /// <param name="this">The integer value to check.</param>
    /// <param name="position">The position of the bit to check (0-based index).</param>
    /// <returns><c>true</c> if the bit is set; otherwise, <c>false</c>.</returns>
    public static bool IsBitSet(this int @this, int position)
    {
        AssertPositionInRange(position);
        return (@this & (1 << position)) != 0;
    }

    /// <summary>
    ///     Sets the bit at the specified position in the given integer value.
    /// </summary>
    /// <param name="this">The integer value to modify.</param>
    /// <param name="position">The position of the bit to set (0-based index).</param>
    /// <returns>The modified integer value with the bit set.</returns>
    public static int SetBit(this int @this, int position)
    {
        AssertPositionInRange(position);
        @this |= 1 << position;
        return @this;
    }

    /// <summary>
    ///     Clears the specified flag in the given integer value.
    /// </summary>
    /// <param name="this">The integer value to modify.</param>
    /// <param name="flag">The flag to clear.</param>
    /// <returns>The modified integer value with the specified flag cleared.</returns>
    public static int ClearFlag(this int @this, int flag)
    {
        @this |= flag;
        return @this;
    }

    [Conditional("DEBUG")]
    private static void AssertPositionInRange(int position)
    {
        Debug.Assert(position is >= 0 and < 32);
    }

    private static int CreateMask(int amount)
    {
        if (amount > 31)
            return ~0;

        return (1 << amount) - 1;
    }
}
