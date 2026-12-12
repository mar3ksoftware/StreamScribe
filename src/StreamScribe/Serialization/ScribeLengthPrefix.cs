namespace StreamScribe.Serialization;

/// <summary>
/// Selects how the length of a variable-size member marked with
/// <see cref="ScribeFieldAttribute"/> is framed on the wire.
/// </summary>
/// <remarks>
/// <para>
/// Applies to <c>string</c>, <c>byte[]</c> and collection (<c>T[]</c> / <c>List</c>)
/// members. For collections the prefix stores the element count; <c>string</c>
/// elements inside a collection reuse the same prefix for their own lengths.
/// </para>
/// <para>
/// The class-level <see cref="ScribeSerializableAttribute.DefaultLengthPrefix"/>
/// provides the default; <see cref="ScribeFieldAttribute.LengthPrefix"/> overrides
/// it per member.
/// </para>
/// </remarks>
public enum ScribeLengthPrefix
{
    /// <summary>
    /// Inherit the class default, ultimately a variable-length unsigned LEB128 count.
    /// </summary>
    Default = 0,

    /// <summary>
    /// No length prefix. Requires <see cref="ScribeFieldAttribute.FixedLength"/>
    /// for <c>string</c>/<c>byte[]</c> members; for collections it is only valid
    /// with a fixed element count of fixed-size elements (or self-delimiting nested elements).
    /// </summary>
    None = 1,

    /// <summary>
    /// 1-byte length/count, maximum 255.
    /// </summary>
    U8 = 2,

    /// <summary>
    /// 2-byte length/count in the member endianness, maximum 65,535.
    /// </summary>
    U16 = 3,

    /// <summary>
    /// 4-byte length/count in the member endianness.
    /// </summary>
    U32 = 4,

    /// <summary>
    /// Variable-length unsigned LEB128 length/count. Compact for small lengths;
    /// this is the effective default.
    /// </summary>
    VarUInt32 = 5,
}
