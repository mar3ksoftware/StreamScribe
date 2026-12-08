using System.Diagnostics;

namespace StreamScribe.Stream.Extensions;

/// <summary>
/// Provides extension methods for performing bitwise operations on 8-bit signed integers (sbyte).
/// </summary>
public static class Int8BitwiseExtensions
{
    /// <summary>
    /// Clears the bit at the specified position in the given sbyte value.
    /// </summary>
    /// <param name="this">The sbyte value to modify.</param>
    /// <param name="position">The position of the bit to clear (0-7).</param>
    /// <returns>The modified sbyte value with the specified bit cleared.</returns>
    public static sbyte ClearBit(this sbyte @this, int position)
    {
        AssertPositionInRange(position);
        @this &= (sbyte)~(1 << position);
        return @this;
    }

    /// <summary>
    /// Clears the specified flag in the given sbyte value.
    /// </summary>
    /// <param name="this">The sbyte value to modify.</param>
    /// <param name="flag">The flag to clear.</param>
    /// <returns>The modified sbyte value with the specified flag cleared.</returns>
    public static sbyte ClearFlag(this ref sbyte @this, sbyte flag)
    {
        @this &= (sbyte)~flag;
        return @this;
    }

    /// <summary>
    /// Extracts a value from the specified position and amount of bits in the given sbyte value.
    /// </summary>
    /// <param name="this">The sbyte value to extract from.</param>
    /// <param name="position">The starting position of the bits to extract (0-7).</param>
    /// <param name="amount">The number of bits to extract (1-8).</param>
    /// <returns>The extracted value as an sbyte.</returns>
    public static sbyte ExtractValue(this sbyte @this, int position, int amount)
    {
        AssertPositionInRange(position);
        Debug.Assert(amount > 0);
        Debug.Assert(amount + position <= 8);
        return (sbyte)(CreateMask(amount) & (@this >> position));
    }

    /// <summary>
    /// Checks if the specified flag is set in the given sbyte value.
    /// </summary>
    /// <param name="this">The sbyte value to check.</param>
    /// <param name="flag">The flag to check.</param>
    /// <returns>True if the flag is set; otherwise, false.</returns>
    public static bool HasFlag(this sbyte @this, sbyte flag)
    {
        return (@this & flag) == flag;
    }

    /// <summary>
    /// Inserts a value at the specified position in the given sbyte value.
    /// </summary>
    /// <param name="this">The sbyte value to modify.</param>
    /// <param name="position">The position to insert the value (0-7).</param>
    /// <param name="value">The value to insert.</param>
    /// <returns>The modified sbyte value with the specified value inserted.</returns>
    public static sbyte InsertValue(this sbyte @this, int position, sbyte value)
    {
        AssertPositionInRange(position);
        var shiftedValue = value << position;
        Debug.Assert(shiftedValue >> position == value);
        @this |= (sbyte)shiftedValue;
        return @this;
    }

    /// <summary>
    /// Checks if the bit at the specified position is set in the given sbyte value.
    /// </summary>
    /// <param name="this">The sbyte value to check.</param>
    /// <param name="position">The position of the bit to check (0-7).</param>
    /// <returns>True if the bit is set; otherwise, false.</returns>
    public static bool IsBitSet(this sbyte @this, int position)
    {
        AssertPositionInRange(position);
        return (@this & (1 << position)) != 0;
    }

    /// <summary>
    /// Sets the bit at the specified position in the given sbyte value.
    /// </summary>
    /// <param name="this">The sbyte value to modify.</param>
    /// <param name="position">The position of the bit to set (0-7).</param>
    /// <returns>The modified sbyte value with the specified bit set.</returns>
    public static sbyte SetBit(this sbyte @this, int position)
    {
        AssertPositionInRange(position);
        @this |= (sbyte)(1 << position);
        return @this;
    }

    /// <summary>
    /// Sets the specified flag in the given sbyte value.
    /// </summary>
    /// <param name="this">The sbyte value to modify.</param>
    /// <param name="flag">The flag to set.</param>
    /// <returns>The modified sbyte value with the specified flag set.</returns>
    public static sbyte SetFlag(this sbyte @this, sbyte flag)
    {
        @this |= flag;
        return @this;
    }

    [Conditional("DEBUG")]
    private static void AssertPositionInRange(int position)
    {
        Debug.Assert(position is >= 0 and < 8);
    }

    private static sbyte CreateMask(int amount)
    {
        if (amount > 7)
            return 0;

        return (sbyte)((1 << amount) - 1);
    }
}
