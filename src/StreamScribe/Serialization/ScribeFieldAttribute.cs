using StreamScribe.Stream.Generic;

namespace StreamScribe.Serialization;

/// <summary>
/// Marks an instance field or property as a serialized member of a
/// <see cref="ScribeSerializableAttribute"/> type and describes its wire encoding.
/// </summary>
/// <remarks>
/// <para>
/// Members serialize in ascending <see cref="Order"/> order, so every attributed
/// member in a type hierarchy needs a unique value greater than or equal to zero.
/// Both <c>[ScribeField(0)]</c> and <c>[ScribeField(Order = 0)]</c> spellings work.
/// </para>
/// <para>
/// Fields and properties are equally supported, including non-public ones, as long
/// as properties expose both a getter and a setter (either may be private) and
/// fields are not read-only. Static members, indexers and init-only properties
/// fail plan validation with <see cref="ScribeSerializationException"/>.
/// </para>
/// </remarks>
[AttributeUsage(AttributeTargets.Field | AttributeTargets.Property, Inherited = true, AllowMultiple = false)]
public sealed class ScribeFieldAttribute : Attribute
{
    /// <summary>
    /// Initializes a new instance of the <see cref="ScribeFieldAttribute"/> class.
    /// Set <see cref="Order"/> via the property syntax.
    /// </summary>
    public ScribeFieldAttribute()
    {
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="ScribeFieldAttribute"/> class
    /// with the given wire position.
    /// </summary>
    /// <param name="order">Zero-based wire position, unique within the type hierarchy.</param>
    public ScribeFieldAttribute(int order)
    {
        Order = order;
    }

    /// <summary>
    /// Gets or sets the zero-based wire position of the member. Members serialize in
    /// ascending order. Must be unique within the type hierarchy and greater than
    /// or equal to zero; the default of -1 means "not set" and fails validation.
    /// </summary>
    public int Order { get; set; } = -1;

    private Endian _endian = Endian.Little;
    private bool _hasEndian;

    /// <summary>
    /// Gets or sets the byte order used for this member (multi-byte primitives and
    /// U16/U32 length prefixes). When never assigned, the class-level
    /// <see cref="ScribeSerializableAttribute.DefaultEndian"/> applies instead.
    /// </summary>
    public Endian Endian
    {
        get => _endian;
        set { _endian = value; _hasEndian = true; }
    }

    /// <summary>
    /// Gets whether <see cref="Endian"/> was explicitly assigned. Used by the
    /// serializer to fall back to the class default. Not part of the public contract.
    /// </summary>
    internal bool HasEndian => _hasEndian;

    /// <summary>
    /// Gets or sets a non-default encoding for integral members
    /// (24/48-bit packing or variable-length integers). Must stay
    /// <see cref="ScribeFormat.Default"/> for every other member type.
    /// </summary>
    public ScribeFormat Format { get; set; } = ScribeFormat.Default;

    /// <summary>
    /// Gets or sets the length framing for <c>string</c>, <c>byte[]</c> and
    /// collection (<c>T[]</c> / <c>List</c>) members. Must stay
    /// <see cref="ScribeLengthPrefix.Default"/> for fixed-size and nested members.
    /// </summary>
    public ScribeLengthPrefix LengthPrefix { get; set; } = ScribeLengthPrefix.Default;

    /// <summary>
    /// Gets or sets a fixed size: exact UTF-8 byte count for <c>string</c> and
    /// <c>byte[]</c> members (short payloads are zero-padded, long ones truncated),
    /// or exact element count for collection members (no count prefix is written).
    /// The default of 0 means length-prefixed mode. Not valid for bit fields.
    /// </summary>
    public int FixedLength { get; set; }

    /// <summary>
    /// Gets or sets the bit offset of a bit field within its storage unit, counting
    /// from the least significant bit (0). Members sharing the same
    /// <see cref="Order"/> form one storage unit; gaps between fields are reserved
    /// bits written as zero and ignored when reading. Requires <see cref="BitWidth"/>.
    /// </summary>
    public int BitOffset { get; set; }

    /// <summary>
    /// Gets or sets the bit width of a bit field. Setting this (to a value of 1 or
    /// more) turns the member into a bit field packed together with the other
    /// members sharing its <see cref="Order"/> value. The storage unit is the
    /// smallest of 8/16/32/64 bits covering all fields; signed member types use
    /// two's complement, <c>bool</c> fields must be exactly 1 bit wide.
    /// The default of 0 means the member occupies its whole unit.
    /// </summary>
    /// <example>
    /// <code>
    /// [ScribeField(0, BitWidth = 2)] public uint Kind { get; set; }          // bits 0-1
    /// [ScribeField(0, BitOffset = 2, BitWidth = 3)] public uint Flags { get; set; } // bits 2-4
    /// </code>
    /// </example>
    public int BitWidth { get; set; }

    /// <summary>
    /// Gates this member's presence on the wire with a condition over an earlier
    /// member: <c>When = "HasAddress"</c> (a <c>bool</c> that must be <c>true</c>),
    /// <c>When = "Mode == Fast"</c> or <c>When = "Count != 0"</c>. When the condition
    /// is not satisfied this member is skipped entirely (no bytes are written); on
    /// read it keeps its default value (<c>null</c> for nested reference types).
    /// Useful for protocol blocks that only exist for a mode or flag value.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Grammar: <c>Member</c>, <c>Member == literal</c> or <c>Member != literal</c>.
    /// The referenced member must have a strictly lower <see cref="Order"/> value
    /// (so it is always decoded before this member), must itself always be present
    /// (not <see cref="Optional"/>), and must be a <c>bool</c>, enum or integral
    /// member. A bare name means <c>true</c> for <c>bool</c> and non-zero for
    /// enum/integral members. Enum literals may be member names
    /// (<c>"Mode == Fast"</c>) or numbers; integral literals are decimal or
    /// <c>0x</c> hexadecimal. Conditions chain: a condition member may itself be
    /// conditional. A conditional member cannot be a bit field, cannot be
    /// <see cref="Optional"/>, and cannot serve as a <see cref="CountFrom"/>
    /// source; its <see cref="CountFrom"/> source, if any, must be unconditional.
    /// </para>
    /// </remarks>
    /// <example>
    /// <code>
    /// [ScribeField(0)] public bool HasAddress { get; set; }
    /// [ScribeField(1, When = nameof(HasAddress))] public string Address { get; set; } = "";
    /// </code>
    /// </example>
    public string? When { get; set; }

    /// <summary>
    /// Gets or sets the name of an earlier integral member holding this member's
    /// count. No length prefix is written; on read the count comes from the decoded
    /// source value, on write the payload must match it. For <c>string</c> members
    /// the count is the encoded byte count, for collections the element count.
    /// The source must have a lower <see cref="Order"/> value.
    /// Only valid for <c>string</c>, <c>byte[]</c> and collection members.
    /// </summary>
    public string? CountFrom { get; set; }

    /// <summary>
    /// Gets or sets whether the member may be absent at the end of the stream.
    /// Trailing optional members are left at their defaults when the input ends,
    /// which keeps new readers compatible with old data (and old readers simply
    /// ignore trailing bytes). All members after the first optional one must also
    /// be optional. Not valid for bit fields.
    /// </summary>
    public bool Optional { get; set; }

    /// <summary>
    /// Gets or sets the number of reserved zero bytes written after this member
    /// (skipped when reading). Useful for protocol padding and reserved areas.
    /// Not valid for bit fields.
    /// </summary>
    public int PadAfter { get; set; }

    /// <summary>
    /// Gets or sets the character encoding for <c>string</c> members (and
    /// <c>string</c> collection elements). Lengths stay encoded-byte counts;
    /// <see cref="Endian"/> also selects the UTF-16 byte order. Defaults to
    /// <see cref="ScribeTextEncoding.Utf8"/>.
    /// </summary>
    public ScribeTextEncoding TextEncoding { get; set; } = ScribeTextEncoding.Utf8;
}
