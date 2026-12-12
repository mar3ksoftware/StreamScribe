using StreamScribe.Stream.Generic;

namespace StreamScribe.Serialization;

/// <summary>
/// Marks a class or struct as serializable by <see cref="ScribeSerializer"/>.
/// </summary>
/// <remarks>
/// <para>
/// Only the instance fields and properties explicitly marked with
/// <see cref="ScribeFieldAttribute"/> participate, in ascending
/// <see cref="ScribeFieldAttribute.Order"/> order; declaration order is irrelevant.
/// Members without <see cref="ScribeFieldAttribute"/> are ignored.
/// </para>
/// <para>
/// Nested member types must carry this attribute as well. The annotated type needs
/// a parameterless constructor (it may be private); structs always qualify.
/// </para>
/// </remarks>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Struct, Inherited = true, AllowMultiple = false)]
public sealed class ScribeSerializableAttribute : Attribute
{
    /// <summary>
    /// Gets or sets the default byte order for all members that do not specify
    /// <see cref="ScribeFieldAttribute.Endian"/> explicitly.
    /// Defaults to <see cref="Endian.Little"/>.
    /// </summary>
    public Endian DefaultEndian { get; set; } = Endian.Little;

    /// <summary>
    /// Gets or sets the default length framing for variable-size members that leave
    /// <see cref="ScribeFieldAttribute.LengthPrefix"/> at
    /// <see cref="ScribeLengthPrefix.Default"/>. Keep
    /// <see cref="ScribeLengthPrefix.Default"/> for compact variable-length counts.
    /// </summary>
    public ScribeLengthPrefix DefaultLengthPrefix { get; set; } = ScribeLengthPrefix.Default;
}
