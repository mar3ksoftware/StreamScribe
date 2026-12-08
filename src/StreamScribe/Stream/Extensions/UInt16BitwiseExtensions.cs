using System.Diagnostics;

namespace StreamScribe.Stream.Extensions;

/// <summary>
///     Provides extension methods for performing bitwise operations on <see cref="ushort" /> values.
/// </summary>
public static class UInt16BitwiseExtensions
{

    /// <summary>
    ///     Clears the bit at the specified position in the given <see cref="ushort" /> value.
    /// </summary>
    /// <param name="this">The <see cref="ushort" /> value to modify.</param>
    /// <param name="position">The position of the bit to clear (0-based index).</param>
    /// <returns>The modified <see cref="ushort" /> value with the specified bit cleared.</returns>
    public static ushort ClearBit(this ushort @this, int position)
    {
        AssertPositionInRange(position);
        @this &= (ushort)~(1 << position);
        return @this;
    }

    /// <summary>
    ///     Clears the specified flag in the given <see cref="ushort" /> value.
    /// </summary>
    /// <param name="this">The <see cref="ushort" /> value to modify.</param>
    /// <param name="flag">The flag to clear.</param>
    /// <returns>The modified <see cref="ushort" /> value with the specified flag cleared.</returns>
    public static ushort ClearFlag(this ref ushort @this, ushort flag)
    {
        @this &= (ushort)~flag;
        return @this;
    }

    /// <summary>
    ///     Extracts a value from the specified position in the given <see cref="ushort" /> value.
    /// </summary>
    /// <param name="this">The <see cref="ushort" /> value to extract from.</param>
    /// <param name="position">The position of the value to extract (0-based index).</param>
    /// <param name="amount">The number of bits to extract.</param>
    /// <returns>The extracted value as a <see cref="ushort" />.</returns>
    public static ushort ExtractValue(this ushort @this, int position, int amount)
    {
        AssertPositionInRange(position);
        Debug.Assert(amount > 0);
        Debug.Assert(amount + position <= 16);
        return (ushort)(CreateMask(amount) & (@this >> position));
    }

    /// <summary>
    ///     Checks if the specified flag is set in the given <see cref="ushort" /> value.
    /// </summary>
    /// <param name="this">The <see cref="ushort" /> value to check.</param>
    /// <param name="flag">The flag to check.</param>
    /// <returns><c>true</c> if the flag is set; otherwise, <c>false</c>.</returns>
    public static bool HasFlag(this ushort @this, ushort flag)
    {
        return (@this & flag) == flag;
    }

    /// <summary>
    ///     Inserts a value at the specified position in the given <see cref="ushort" /> value.
    /// </summary>
    /// <param name="this">The <see cref="ushort" /> value to modify.</param>
    /// <param name="position">The position to insert the value (0-based index).</param>
    /// <param name="value">The value to insert.</param>
    /// <returns>The modified <see cref="ushort" /> value with the inserted value.</returns>
    public static ushort InsertValue(this ushort @this, int position, ushort value)
    {
        AssertPositionInRange(position);
        var shiftedValue = value << position;
        Debug.Assert(shiftedValue >> position == value);
        @this |= (ushort)shiftedValue;
        return @this;
    }

    /// <summary>
    ///     Checks if the bit at the specified position is set in the given <see cref="ushort" /> value.
    /// </summary>
    /// <param name="this">The <see cref="ushort" /> value to check.</param>
    /// <param name="position">The position of the bit to check (0-based index).</param>
    /// <returns><c>true</c> if the bit is set; otherwise, <c>false</c>.</returns>
    public static bool IsBitSet(this ushort @this, int position)
    {
        AssertPositionInRange(position);
        return (@this & (1 << position)) != 0;
    }

    /// <summary>
    ///     Sets the bit at the specified position in the given <see cref="ushort" /> value.
    /// </summary>
    /// <param name="this">The <see cref="ushort" /> value to modify.</param>
    /// <param name="position">The position of the bit to set (0-based index).</param>
    /// <returns>The modified <see cref="ushort" /> value with the specified bit set.</returns>
    public static ushort SetBit(this ushort @this, int position)
    {
        AssertPositionInRange(position);
        @this |= (ushort)(1 << position);
        return @this;
    }

    /// <summary>
    ///     Sets the specified flag in the given <see cref="ushort" /> value.
    /// </summary>
    /// <param name="this">The <see cref="ushort" /> value to modify.</param>
    /// <param name="flag">The flag to set.</param>
    /// <returns>The modified <see cref="ushort" /> value with the specified flag set.</returns>
    public static ushort SetFlag(this ushort @this, ushort flag)
    {
        @this |= flag;
        return @this;
    }

    [Conditional("DEBUG")]
    private static void AssertPositionInRange(int position)
    {
        Debug.Assert(position is >= 0 and < 16);
    }

    private static ushort CreateMask(int amount)
    {
        if (amount > 15)
            return 0;

        return (ushort)((1 << amount) - 1);
    }
}
