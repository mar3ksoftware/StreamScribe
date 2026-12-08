using System.Diagnostics;

namespace StreamScribe.Stream.Extensions;

/// <summary>
///     Provides extension methods for performing bitwise operations on <see cref="uint" /> values.
/// </summary>
public static class UInt32BitwiseExtensions
{
    /// <summary>
    ///     Clears the bit at the specified position in the given <see cref="uint" /> value.
    /// </summary>
    /// <param name="this">The <see cref="uint" /> value to modify.</param>
    /// <param name="position">The position of the bit to clear (0-based index).</param>
    /// <returns>The modified <see cref="uint" /> value with the specified bit cleared.</returns>
    public static uint ClearBit(this uint @this, int position)
    {
        AssertPositionInRange(position);
        @this &= ~((uint)1 << position);
        return @this;
    }

    /// <summary>
    ///     Clears the specified flag in the given <see cref="uint" /> value.
    /// </summary>
    /// <param name="this">The <see cref="uint" /> value to modify.</param>
    /// <param name="flag">The flag to clear.</param>
    /// <returns>The modified <see cref="uint" /> value with the specified flag cleared.</returns>
    public static uint ClearFlag(this ref uint @this, uint flag)
    {
        @this &= ~flag;
        return @this;
    }

    /// <summary>
    ///     Extracts a value from the given <see cref="uint" /> value by shifting and masking.
    /// </summary>
    /// <param name="this">The <see cref="uint" /> value to extract from.</param>
    /// <param name="position">The position to start extracting from (0-based index).</param>
    /// <param name="amount">The number of bits to extract.</param>
    /// <returns>The extracted value.</returns>
    public static uint ExtractValue(this uint @this, int position, int amount)
    {
        AssertPositionInRange(position);
        Debug.Assert(amount > 0);
        Debug.Assert(amount + position <= 32);
        return CreateMask(amount) & (@this >> position);
    }

    /// <summary>
    ///     Checks if the specified flag is set in the given <see cref="uint" /> value.
    /// </summary>
    /// <param name="this">The <see cref="uint" /> value to check.</param>
    /// <param name="flag">The flag to check.</param>
    /// <returns><c>true</c> if the flag is set; otherwise, <c>false</c>.</returns>
    public static bool HasFlag(this uint @this, uint flag)
    {
        return (@this & flag) == flag;
    }

    /// <summary>
    ///     Inserts a value at the specified position in the given <see cref="uint" /> value.
    /// </summary>
    /// <param name="this">The <see cref="uint" /> value to modify.</param>
    /// <param name="position">The position to insert the value (0-based index).</param>
    /// <param name="value">The value to insert.</param>
    /// <returns>The modified <see cref="uint" /> value with the inserted value.</returns>
    public static uint InsertValue(this uint @this, int position, uint value)
    {
        AssertPositionInRange(position);
        var shiftedValue = value << position;
        Debug.Assert(shiftedValue >> position == value);
        @this |= shiftedValue;
        return @this;
    }

    /// <summary>
    ///     Checks if the bit at the specified position is set in the given <see cref="uint" /> value.
    /// </summary>
    /// <param name="this">The <see cref="uint" /> value to check.</param>
    /// <param name="position">The position of the bit to check (0-based index).</param>
    /// <returns><c>true</c> if the bit is set; otherwise, <c>false</c>.</returns>
    public static bool IsBitSet(this uint @this, int position)
    {
        AssertPositionInRange(position);
        return (@this & ((uint)1 << position)) != 0;
    }

    /// <summary>
    ///     Sets the bit at the specified position in the given <see cref="uint" /> value.
    /// </summary>
    /// <param name="this">The <see cref="uint" /> value to modify.</param>
    /// <param name="position">The position of the bit to set (0-based index).</param>
    /// <returns>The modified <see cref="uint" /> value with the specified bit set.</returns>
    public static uint SetBit(this uint @this, int position)
    {
        AssertPositionInRange(position);
        @this |= (uint)1 << position;
        return @this;
    }

    /// <summary>
    ///     Sets the specified flag in the given <see cref="uint" /> value.
    /// </summary>
    /// <param name="this">The <see cref="uint" /> value to modify.</param>
    /// <param name="flag">The flag to set.</param>
    /// <returns>The modified <see cref="uint" /> value with the specified flag set.</returns>
    public static uint SetFlag(this uint @this, uint flag)
    {
        @this |= flag;
        return @this;
    }

    [Conditional("DEBUG")]
    private static void AssertPositionInRange(int position)
    {
        Debug.Assert(position is >= 0 and < 32);
    }

    private static uint CreateMask(int amount)
    {
        if (amount > 31)
            return ~(uint)0;

        return ((uint)1 << amount) - 1;
    }
}
