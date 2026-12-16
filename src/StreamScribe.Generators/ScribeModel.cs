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

/// <summary>
/// Symbol reading shared by the generator and the analyzer.
/// </summary>
internal static class ScribeModel
{
    internal const string SerializableName = "StreamScribe.Serialization.ScribeSerializableAttribute";
    internal const string FieldName = "StreamScribe.Serialization.ScribeFieldAttribute";
    internal const string IgnoreName = "StreamScribe.Serialization.ScribeIgnoreAttribute";
    internal const string ConverterName = "StreamScribe.Serialization.ScribeConverterAttribute";
    internal const string UnionCaseName = "StreamScribe.Serialization.ScribeUnionCaseAttribute";

    internal static bool HasAttribute(ISymbol symbol, string fullName)
    {
        return FindAttribute(symbol, fullName) is not null;
    }

    internal static AttributeData? FindAttribute(ISymbol symbol, string fullName)
    {
        foreach (var attr in symbol.GetAttributes())
        {
            var cls = attr.AttributeClass;
            if (cls is null)
            {
                continue;
            }

            if (cls.ToDisplayString() == fullName)
            {
                return attr;
            }
        }

        return null;
    }

    internal static int NamedInt(AttributeData attr, string name, int defaultValue)
    {
        foreach (var pair in attr.NamedArguments)
        {
            if (pair.Key == name && pair.Value.Value is int value)
            {
                return value;
            }
        }

        return defaultValue;
    }

    internal static bool NamedBool(AttributeData attr, string name, bool defaultValue)
    {
        foreach (var pair in attr.NamedArguments)
        {
            if (pair.Key == name && pair.Value.Value is bool value)
            {
                return value;
            }
        }

        return defaultValue;
    }

    internal static string? NamedString(AttributeData attr, string name)
    {
        foreach (var pair in attr.NamedArguments)
        {
            if (pair.Key == name)
            {
                return pair.Value.Value as string;
            }
        }

        return null;
    }

    internal static FieldOptions ReadFieldOptions(AttributeData attr)
    {
        var options = new FieldOptions();
        if (attr.ConstructorArguments.Length > 0 && attr.ConstructorArguments[0].Value is int order)
        {
            options.Order = order;
        }

        options.Order = NamedInt(attr, "Order", options.Order);
        options.Endian = NamedInt(attr, "Endian", 0);
        options.Format = NamedInt(attr, "Format", 0);
        options.Prefix = NamedInt(attr, "LengthPrefix", 0);
        options.FixedLength = NamedInt(attr, "FixedLength", 0);
        options.BitOffset = NamedInt(attr, "BitOffset", 0);
        options.BitWidth = NamedInt(attr, "BitWidth", 0);
        options.CountFrom = NamedString(attr, "CountFrom");
        options.When = NamedString(attr, "When");
        options.Optional = NamedBool(attr, "Optional", false);
        options.PadAfter = NamedInt(attr, "PadAfter", 0);
        options.Encoding = NamedInt(attr, "TextEncoding", 0);

        foreach (var pair in attr.NamedArguments)
        {
            if (pair.Key == "Endian")
            {
                options.HasEndian = true;
                break;
            }
        }

        return options;
    }

    internal static ClassOptions ReadClassOptions(AttributeData attr)
    {
        return new ClassOptions
        {
            DefaultEndian = NamedInt(attr, "DefaultEndian", 0),
            DefaultPrefix = NamedInt(attr, "DefaultLengthPrefix", 0),
        };
    }

    internal static string? ConverterTypeDisplay(AttributeData attr)
    {
        if (attr.ConstructorArguments.Length > 0 &&
            attr.ConstructorArguments[0].Value is ITypeSymbol type)
        {
            return type.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);
        }

        return null;
    }

    /// <summary>
    /// Reads the inline converter name from a <c>[ScribeConverter("name")]</c>
    /// attribute, or <c>null</c> for class converters.
    /// </summary>
    internal static string? ConverterNameDisplay(AttributeData attr)
    {
        if (attr.ConstructorArguments.Length > 0 &&
            attr.ConstructorArguments[0].Value is string name)
        {
            return name;
        }

        return null;
    }

    /// <summary>
    /// Reads the <c>[ScribeUnionCase]</c> attributes declared on a type.
    /// </summary>
    internal static System.Collections.Generic.List<(int Tag, ITypeSymbol CaseType, AttributeData Attr)> ReadUnionCases(
        INamedTypeSymbol type)
    {
        var result = new System.Collections.Generic.List<(int Tag, ITypeSymbol CaseType, AttributeData Attr)>();
        foreach (var attr in type.GetAttributes())
        {
            if (attr.AttributeClass is null ||
                attr.AttributeClass.ToDisplayString() != UnionCaseName)
            {
                continue;
            }

            if (attr.ConstructorArguments.Length >= 2 &&
                attr.ConstructorArguments[0].Value is int tag &&
                attr.ConstructorArguments[1].Value is ITypeSymbol caseType)
            {
                result.Add((tag, caseType, attr));
            }
        }

        return result;
    }

    internal static bool IsNullable(ITypeSymbol type)
    {
        if (type.OriginalDefinition is INamedTypeSymbol def &&
            def.ToDisplayString() == "System.Nullable<T>")
        {
            return true;
        }

        return false;
    }

    internal static bool IsList(ITypeSymbol type, out ITypeSymbol? element)
    {
        element = null;
        if (type is INamedTypeSymbol named &&
            named.OriginalDefinition.ToDisplayString() == "System.Collections.Generic.List<T>" &&
            named.TypeArguments.Length == 1)
        {
            element = named.TypeArguments[0];
            return true;
        }

        return false;
    }

    internal static bool IsSupportedPrimitive(ITypeSymbol type)
    {
        switch (type.SpecialType)
        {
            case SpecialType.System_Boolean:
            case SpecialType.System_Char:
            case SpecialType.System_SByte:
            case SpecialType.System_Byte:
            case SpecialType.System_Int16:
            case SpecialType.System_UInt16:
            case SpecialType.System_Int32:
            case SpecialType.System_UInt32:
            case SpecialType.System_Int64:
            case SpecialType.System_UInt64:
            case SpecialType.System_Single:
            case SpecialType.System_Double:
                return true;
        }

        if (type is INamedTypeSymbol named &&
            named.ContainingNamespace is not null &&
            named.ContainingNamespace.ToDisplayString() == "System" &&
            named.Arity == 0)
        {
            switch (named.Name)
            {
                case "Half":
                case "Guid":
                case "DateTime":
                case "TimeSpan":
                case "DateTimeOffset":
                case "Decimal":
                    return true;
            }
        }

        return false;
    }

    internal static bool IsIntegralCodec(ITypeSymbol codec)
    {
        switch (codec.SpecialType)
        {
            case SpecialType.System_SByte:
            case SpecialType.System_Byte:
            case SpecialType.System_Int16:
            case SpecialType.System_UInt16:
            case SpecialType.System_Int32:
            case SpecialType.System_UInt32:
            case SpecialType.System_Int64:
            case SpecialType.System_UInt64:
                return true;
        }

        return false;
    }

    internal static int CodecCapacity(ITypeSymbol codec)
    {
        switch (codec.SpecialType)
        {
            case SpecialType.System_SByte:
            case SpecialType.System_Byte:
                return 8;
            case SpecialType.System_Int16:
            case SpecialType.System_UInt16:
                return 16;
            case SpecialType.System_Int32:
            case SpecialType.System_UInt32:
                return 32;
            default:
                return 64;
        }
    }

    internal static bool IsValidFormat(int format, ITypeSymbol codec)
    {
        if (format == 0)
        {
            return true;
        }

        var special = codec.SpecialType;
        switch (format)
        {
            case 1: // UInt24
                return special == SpecialType.System_Int32 || special == SpecialType.System_UInt32;
            case 2: // Int24
                return special == SpecialType.System_Int32;
            case 3: // UInt48
                return special == SpecialType.System_Int32 || special == SpecialType.System_UInt32 ||
                       special == SpecialType.System_Int64 || special == SpecialType.System_UInt64;
            case 4: // Int48
                return special == SpecialType.System_Int32 || special == SpecialType.System_Int64;
            case 5: // VarUInt32
                return special == SpecialType.System_Int32 || special == SpecialType.System_UInt32;
            case 6: // VarInt32
                return special == SpecialType.System_Int32;
            case 7: // SevenBit
                return special == SpecialType.System_Int32;
            default:
                return false;
        }
    }

    internal static TypeFacts Classify(ITypeSymbol type)
    {
        var facts = new TypeFacts();
        if (type is IErrorTypeSymbol)
        {
            facts.Kind = ScribeKind.Unsupported;
            return facts;
        }

        facts.SelfDisplay = type.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);
        facts.SelfSymbol = type;

        if (type.SpecialType == SpecialType.System_String)
        {
            facts.Kind = ScribeKind.String;
            facts.CodecDisplay = facts.SelfDisplay;
            return facts;
        }

        if (type.TypeKind == TypeKind.Enum && type is INamedTypeSymbol enumType)
        {
            facts.Kind = ScribeKind.Primitive;
            facts.IsEnum = true;
            facts.CodecDisplay = enumType.EnumUnderlyingType?.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat) ?? facts.SelfDisplay;
            return facts;
        }

        if (IsSupportedPrimitive(type))
        {
            facts.Kind = ScribeKind.Primitive;
            facts.CodecDisplay = facts.SelfDisplay;
            return facts;
        }

        if (IsNullable(type))
        {
            facts.Kind = ScribeKind.Unsupported;
            return facts;
        }

        if (type is IArrayTypeSymbol array)
        {
            if (array.Rank != 1)
            {
                facts.Kind = ScribeKind.Unsupported;
                return facts;
            }

            if (array.ElementType.SpecialType == SpecialType.System_Byte)
            {
                facts.Kind = ScribeKind.Bytes;
                facts.CodecDisplay = facts.SelfDisplay;
                return facts;
            }

            var element = ClassifyElement(array.ElementType);
            if (element is null)
            {
                facts.Kind = ScribeKind.Unsupported;
                return facts;
            }

            facts.Kind = ScribeKind.Array;
            facts.Element = element;
            return facts;
        }

        if (IsList(type, out var listElement) && listElement is not null)
        {
            var element = ClassifyElement(listElement);
            if (element is null)
            {
                facts.Kind = ScribeKind.Unsupported;
                return facts;
            }

            facts.Kind = ScribeKind.List;
            facts.Element = element;
            return facts;
        }

        if ((type.TypeKind == TypeKind.Class || type.TypeKind == TypeKind.Struct) &&
            type is INamedTypeSymbol named &&
            HasAttribute(named, SerializableName) &&
            !named.IsAbstract && !named.IsGenericType)
        {
            facts.Kind = ScribeKind.Nested;
            facts.CodecDisplay = facts.SelfDisplay;
            return facts;
        }

        facts.Kind = ScribeKind.Unsupported;
        return facts;
    }

    internal static TypeFacts? ClassifyElement(ITypeSymbol element)
    {
        if (element is IErrorTypeSymbol)
        {
            return null;
        }

        if (element is IArrayTypeSymbol || IsList(element, out _) || IsNullable(element))
        {
            return null;
        }

        if (element.SpecialType == SpecialType.System_String)
        {
            return new TypeFacts
            {
                Kind = ScribeKind.String,
                SelfDisplay = element.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat),
                CodecDisplay = element.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat),
                SelfSymbol = element,
            };
        }

        if (element.TypeKind == TypeKind.Enum && element is INamedTypeSymbol enumType)
        {
            return new TypeFacts
            {
                Kind = ScribeKind.Primitive,
                IsEnum = true,
                SelfDisplay = element.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat),
                CodecDisplay = enumType.EnumUnderlyingType?.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat)
                    ?? element.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat),
                SelfSymbol = element,
            };
        }

        if (IsSupportedPrimitive(element))
        {
            var display = element.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);
            return new TypeFacts { Kind = ScribeKind.Primitive, SelfDisplay = display, CodecDisplay = display, SelfSymbol = element };
        }

        if ((element.TypeKind == TypeKind.Class || element.TypeKind == TypeKind.Struct) &&
            element is INamedTypeSymbol nested &&
            HasAttribute(nested, SerializableName) &&
            !nested.IsAbstract && !nested.IsGenericType)
        {
            var display = element.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);
            return new TypeFacts { Kind = ScribeKind.Nested, SelfDisplay = display, CodecDisplay = display, SelfSymbol = element };
        }

        return null;
    }

    /// <summary>
    /// Parses a <c>When</c> condition string ("Member", "Member == literal",
    /// "Member != literal"). Returns null for malformed text.
    /// </summary>
    internal static WhenSyntax? ParseWhenSyntax(string raw)
    {
        var text = raw.Trim();
        if (text.Length == 0)
        {
            return null;
        }

        var eq = text.IndexOf("==", System.StringComparison.Ordinal);
        var ne = text.IndexOf("!=", System.StringComparison.Ordinal);
        if (eq >= 0 && ne >= 0)
        {
            return null;
        }

        var syntax = new WhenSyntax();
        string name;
        if (eq >= 0 || ne >= 0)
        {
            var at = eq >= 0 ? eq : ne;
            syntax.Op = eq >= 0 ? 1 : 2;
            name = text.Substring(0, at).Trim();
            var rhs = text.Substring(at + 2).Trim();
            if (rhs.Length == 0 || rhs.IndexOfAny(new[] { ' ', '\t' }) >= 0)
            {
                return null;
            }

            syntax.Literal = rhs;
        }
        else
        {
            name = text;
        }

        if (name.Length == 0 || name.IndexOfAny(new[] { ' ', '\t', '.', '=', '!' }) >= 0)
        {
            return null;
        }

        syntax.Name = name;
        return syntax;
    }

    /// <summary>
    /// Parses a <c>When</c> integer literal (decimal or 0x hex) into canonical
    /// decimal text for emission and comparison.
    /// </summary>
    internal static bool TryParseWhenInteger(string text, out string canonical)
    {
        canonical = string.Empty;
        if (text.StartsWith("0x", System.StringComparison.OrdinalIgnoreCase))
        {
            if (!ulong.TryParse(text.Substring(2), System.Globalization.NumberStyles.HexNumber, System.Globalization.CultureInfo.InvariantCulture, out var hex))
            {
                return false;
            }

            canonical = hex.ToString(System.Globalization.CultureInfo.InvariantCulture);
            return true;
        }

        if (long.TryParse(text, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out var signed))
        {
            canonical = signed.ToString(System.Globalization.CultureInfo.InvariantCulture);
            return true;
        }

        if (ulong.TryParse(text, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out var unsigned))
        {
            canonical = unsigned.ToString(System.Globalization.CultureInfo.InvariantCulture);
            return true;
        }

        return false;
    }

    internal static string? EndianName(int value)
    {
        switch (value)
        {
            case 0: return "Little";
            case 1: return "Big";
            default: return null;
        }
    }

    internal static string? FormatName(int value)
    {
        switch (value)
        {
            case 0: return "Default";
            case 1: return "UInt24";
            case 2: return "Int24";
            case 3: return "UInt48";
            case 4: return "Int48";
            case 5: return "VarUInt32";
            case 6: return "VarInt32";
            case 7: return "SevenBit";
            default: return null;
        }
    }

    internal static string? PrefixName(int value)
    {
        switch (value)
        {
            case 0: return "Default";
            case 1: return "None";
            case 2: return "U8";
            case 3: return "U16";
            case 4: return "U32";
            case 5: return "VarUInt32";
            default: return null;
        }
    }

    internal static string? EncodingName(int value)
    {
        switch (value)
        {
            case 0: return "Utf8";
            case 1: return "Ascii";
            case 2: return "Latin1";
            case 3: return "Utf16";
            default: return null;
        }
    }
}
