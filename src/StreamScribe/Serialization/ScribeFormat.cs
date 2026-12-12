namespace StreamScribe.Serialization;

/// <summary>
/// Selects a non-default binary encoding for an integral member marked with
/// <see cref="ScribeFieldAttribute"/>.
/// </summary>
/// <remarks>
/// <para>
/// By default, integral members use their natural fixed-width encoding
/// (<c>int</c> as 32-bit, <c>long</c> as 64-bit, and so on).
/// Set <see cref="ScribeFieldAttribute.Format"/> to pack values into 24/48-bit
/// fields or variable-length encodings instead.
/// </para>
/// <para>
/// A non-default format on any other member type fails plan validation with
/// <see cref="ScribeSerializationException"/>.
/// </para>
/// </remarks>
public enum ScribeFormat
{
    /// <summary>
    /// Natural fixed-width encoding implied by the member type.
    /// </summary>
    Default = 0,

    /// <summary>
    /// 24-bit unsigned integer. Valid for <c>int</c>, <c>uint</c> and enums based
    /// on them. Values must fit in 24 bits.
    /// </summary>
    UInt24 = 1,

    /// <summary>
    /// 24-bit signed integer. Valid for <c>int</c> and enums based on it.
    /// Values must fit in signed 24 bits.
    /// </summary>
    Int24 = 2,

    /// <summary>
    /// 48-bit unsigned integer. Valid for <c>int</c>, <c>uint</c>, <c>long</c>,
    /// <c>ulong</c> and enums based on them. Values must fit in 48 bits.
    /// </summary>
    UInt48 = 3,

    /// <summary>
    /// 48-bit signed integer. Valid for <c>int</c>, <c>long</c> and enums based
    /// on them. Values must fit in signed 48 bits.
    /// </summary>
    Int48 = 4,

    /// <summary>
    /// Unsigned LEB128 variable-length integer. Valid for <c>uint</c>,
    /// non-negative <c>int</c>, and enums based on them.
    /// </summary>
    VarUInt32 = 5,

    /// <summary>
    /// ZigZag plus LEB128 variable-length signed integer. Valid for <c>int</c>
    /// and enums based on it.
    /// </summary>
    VarInt32 = 6,

    /// <summary>
    /// 7-bit encoded integer (BinaryWriter-compatible). Valid for <c>int</c>
    /// and enums based on it.
    /// </summary>
    SevenBit = 7,
}
