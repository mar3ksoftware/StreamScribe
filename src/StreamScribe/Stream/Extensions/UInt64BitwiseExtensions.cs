using System.Diagnostics;

namespace StreamScribe.Stream.Extensions;

/// <summary>
///     Provides extension methods for performing bitwise operations on <see cref="ulong" /> values.
/// </summary>
public static class UInt64BitwiseExtensions
{
    /// <summary>
    ///     Clears the bit at the specified position in the given <see cref="ulong" /> value.
    /// </summary>
    /// <param name="this">The <see cref="ulong" /> value to modify.</param>
    /// <param name="position">The position of the bit to clear (0-based index).</param>
    /// <returns>The modified <see cref="ulong" /> value with the specified bit cleared.</returns>
    public static ulong ClearBit(this ulong @this, int position)
    {
        AssertPositionInRange(position);
        @this &= ~(1UL << position);
        return @this;
    }

    /// <summary>
    ///     Clears the specified flag in the given <see cref="ulong" /> value.
    /// </summary>
    /// <param name="this">The <see cref="ulong" /> value to modify.</param>
    /// <param name="flag">The flag to clear.</param>
    /// <returns>The modified <see cref="ulong" /> value with the specified flag cleared.</returns>
    public static ulong ClearFlag(this ref ulong @this, ulong flag)
    {
        @this &= ~flag;
        return @this;
    }

    /// <summary>
    ///     Extracts a value from the specified position in the given <see cref="ulong" /> value.
    /// </summary>
    /// <param name="this">The <see cref="ulong" /> value to extract from.</param>
    /// <param name="position">The position of the value to extract (0-based index).</param>
    /// <param name="amount">The number of bits to extract.</param>
    /// <returns>The extracted value as a <see cref="ulong" />.</returns>
    public static ulong ExtractValue(this ulong @this, int position, int amount)
    {
        AssertPositionInRange(position);
        Debug.Assert(amount > 0);
        Debug.Assert(amount + position <= 64);
        return CreateMask(amount) & (@this >> position);
    }

    /// <summary>
    ///     Checks if the specified flag is set in the given <see cref="ulong" /> value.
    /// </summary>
    /// <param name="this">The <see cref="ulong" /> value to check.</param>
    /// <param name="flag">The flag to check.</param>
    /// <returns><c>true</c> if the flag is set; otherwise, <c>false</c>.</returns>
    public static bool HasFlag(this ulong @this, ulong flag)
    {
        return (@this & flag) == flag;
    }

    /// <summary>
    ///     Inserts a value at the specified position in the given <see cref="ulong" /> value.
    /// </summary>
    /// <param name="this">The <see cref="ulong" /> value to modify.</param>
    /// <param name="position">The position to insert the value (0-based index).</param>
    /// <param name="value">The value to insert.</param>
    /// <returns>The modified <see cref="ulong" /> value with the inserted value.</returns>
    public static ulong InsertValue(this ulong @this, int position, ulong value)
    {
        AssertPositionInRange(position);
        var shiftedValue = value << position;
        Debug.Assert(shiftedValue >> position == value);
        @this |= shiftedValue;
        return @this;
    }

    /// <summary>
    ///     Checks if the bit at the specified position is set in the given <see cref="ulong" /> value.
    /// </summary>
    /// <param name="this">The <see cref="ulong" /> value to check.</param>
    /// <param name="position">The position of the bit to check (0-based index).</param>
    /// <returns><c>true</c> if the bit is set; otherwise, <c>false</c>.</returns>
    public static bool IsBitSet(this ulong @this, int position)
    {
        AssertPositionInRange(position);
        return (@this & (1UL << position)) != 0;
    }

    /// <summary>
    ///     Sets the bit at the specified position in the given <see cref="ulong" /> value.
    /// </summary>
    /// <param name="this">The <see cref="ulong" /> value to modify.</param>
    /// <param name="position">The position of the bit to set (0-based index).</param>
    /// <returns>The modified <see cref="ulong" /> value with the bit set.</returns>
    public static ulong SetBit(this ulong @this, int position)
    {
        AssertPositionInRange(position);
        @this |= 1UL << position;
        return @this;
    }

    /// <summary>
    ///     Sets the specified flag in the given <see cref="ulong" /> value.
    /// </summary>
    /// <param name="this">The <see cref="ulong" /> value to modify.</param>
    /// <param name="flag">The flag to set.</param>
    /// <returns>The modified <see cref="ulong" /> value with the flag set.</returns>
    public static ulong SetFlag(this ulong @this, ulong flag)
    {
        @this |= flag;
        return @this;
    }

    [Conditional("DEBUG")]
    private static void AssertPositionInRange(int position)
    {
        Debug.Assert(position is >= 0 and < 64);
    }

    private static ulong CreateMask(int amount)
    {
        if (amount > 63)
            return ~0UL;

        return (1UL << amount) - 1;
    }
}
