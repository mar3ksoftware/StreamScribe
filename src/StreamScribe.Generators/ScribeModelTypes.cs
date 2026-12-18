// Shared structural reading for the source generator and the analyzer.
// Everything here works on symbols only and never throws: invalid or incomplete
// models yield Unsupported kinds and the callers fall back to runtime diagnostics.
using Microsoft.CodeAnalysis;

namespace StreamScribe.Generators;

/// <summary>
/// How a member (or collection element) is encoded on the wire.
/// </summary>
internal enum ScribeKind
{
    /// <summary>Not supported; the caller falls back to the reflection serializer.</summary>
    Unsupported,
    /// <summary>Fixed-size primitive, enum, Half, Guid, DateTime, TimeSpan, DateTimeOffset or decimal.</summary>
    Primitive,
    /// <summary>Variable-size string.</summary>
    String,
    /// <summary>Variable-size byte buffer.</summary>
    Bytes,
    /// <summary>Single-dimensional array.</summary>
    Array,
    /// <summary>System.Collections.Generic.List of T.</summary>
    List,
    /// <summary>Nested [ScribeSerializable] type.</summary>
    Nested,
}

/// <summary>
/// Classification of one member or collection element type.
/// </summary>
internal sealed class TypeFacts
{
    internal ScribeKind Kind;
    internal bool IsEnum;
    internal string CodecDisplay = "global::System.Int32";
    internal string SelfDisplay = "global::System.Int32";
    internal ITypeSymbol? SelfSymbol;
    internal TypeFacts? Element;
}

/// <summary>
/// Parsed <c>When</c> condition: "Member", "Member == literal" or
/// "Member != literal" (Op 0 = bare, 1 = ==, 2 = !=).
/// </summary>
internal sealed class WhenSyntax
{
    internal string Name = string.Empty;
    internal int Op;
    internal string? Literal;
}

/// <summary>
/// Attribute options for one [ScribeField] member.
/// </summary>
internal sealed class FieldOptions
{
    internal int Order = -1;
    internal int Endian;
    internal bool HasEndian;
    internal int Format;
    internal int Prefix;
    internal int FixedLength;
    internal int BitOffset;
    internal int BitWidth;
    internal string? CountFrom;
    internal string? When;
    internal bool Optional;
    internal int PadAfter;
    internal int Encoding;

    internal bool IsBitField => BitOffset != 0 || BitWidth != 0;
}

/// <summary>
/// Attribute options for one [ScribeSerializable] type.
/// </summary>
internal sealed class ClassOptions
{
    internal int DefaultEndian;
    internal int DefaultPrefix;
}
