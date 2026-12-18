using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;
namespace StreamScribe.Generators;

public sealed partial class ScribeAnalyzer : DiagnosticAnalyzer
{
    private static void CheckBitMember(SymbolAnalysisContext context, INamedTypeSymbol type, Entry entry)
    {
        var label = type.ToDisplayString() + "." + entry.Symbol.Name;
        var location = AttrLocation(entry.Attr, entry.Symbol);
        var o = entry.Options;

        if (o.BitWidth < 1)
        {
            Report(context, BadBitField, location,
                $"Member '{label}' sets BitOffset without BitWidth. Bit fields need BitWidth >= 1.");
            return;
        }

        if (o.BitOffset < 0)
        {
            Report(context, BadBitField, location,
                $"Member '{label}' has BitOffset < 0. Offsets count from the least significant bit (0).");
            return;
        }

        if (o.Format != 0 || o.Prefix != 0 || o.FixedLength != 0 || o.CountFrom is not null ||
            o.PadAfter != 0 || o.Optional || o.Encoding != 0 || entry.ConverterDisplay is not null)
        {
            Report(context, BadBitField, location,
                $"Member '{label}' is a bit field, which takes no Format/LengthPrefix/FixedLength/CountFrom/PadAfter/Optional/TextEncoding/Converter options.");
            return;
        }

        if (entry.MemberType.SpecialType == SpecialType.System_Char)
        {
            Report(context, BadBitField, location,
                $"Member '{label}' is a char, which cannot be a bit field. Use an integral type, bool, or enum.");
            return;
        }

        if (entry.MemberType.SpecialType == SpecialType.System_Boolean)
        {
            if (o.BitWidth != 1)
            {
                Report(context, BadBitField, location,
                    $"Member '{label}' is a bool bit field, which must be exactly 1 bit wide.");
            }

            return;
        }

        var codec = CodecSymbol(entry);
        if (codec is null || !ScribeModel.IsIntegralCodec(codec))
        {
            Report(context, BadBitField, location,
                $"Member '{label}' has type '{entry.MemberType.ToDisplayString()}', which cannot be a bit field. Bit fields support byte/sbyte/short/ushort/int/uint/long/ulong, bool, and enums.");
            return;
        }

        if (o.BitWidth > ScribeModel.CodecCapacity(codec))
        {
            Report(context, BadBitField, location,
                $"Member '{label}' is {o.BitWidth} bits wide but '{entry.MemberType.Name}' holds at most {ScribeModel.CodecCapacity(codec)} bits.");
        }
        else if (o.BitOffset + o.BitWidth > 64)
        {
            Report(context, BadBitField, location,
                $"Member '{label}' reaches bit {o.BitOffset + o.BitWidth}, but one bit group holds at most 64 bits.");
        }
    }

    private static void CheckMemberOptions(SymbolAnalysisContext context, INamedTypeSymbol type, Entry entry)
    {
        var label = type.ToDisplayString() + "." + entry.Symbol.Name;
        var location = AttrLocation(entry.Attr, entry.Symbol);
        var o = entry.Options;

        if (entry.ConverterDisplay is not null || entry.ConverterName is not null)
        {
            if (o.Format != 0 || o.Prefix != 0 || o.FixedLength != 0 || o.CountFrom is not null || o.Encoding != 0)
            {
                Report(context, UnsupportedModel, location,
                    $"Member '{label}' uses a custom converter, which owns the member's bytes. Format/LengthPrefix/FixedLength/CountFrom/TextEncoding are not valid here.");
            }

            // The analyzer cannot validate registry names: they are runtime data
            // (see ScribeConverters.Register), so only the shape is checked here.
            // Unknown or mismatched names throw ScribeSerializationException when
            // the member serializes, from both backends.
            if (entry.ConverterName is not null)
            {
                if (entry.ConverterName.Length == 0)
                {
                    Report(context, UnsupportedModel, location,
                        $"Member '{label}' names an empty inline converter name.");
                }
            }
            else if (entry.ConverterDisplay is not null && entry.ConverterDisplay.Length == 0)
            {
                Report(context, UnsupportedModel, location,
                    $"Member '{label}' names an invalid converter type.");
            }

            return;
        }

        switch (entry.Facts.Kind)
        {
            case ScribeKind.Primitive:
                if (o.CountFrom is not null || o.Prefix != 0 || o.FixedLength != 0 || o.Encoding != 0)
                {
                    Report(context, UnsupportedModel, location,
                        $"Member '{label}' is fixed-size, so CountFrom/LengthPrefix/FixedLength/TextEncoding are not valid.");
                    return;
                }

                var codec = CodecSymbol(entry);
                if (codec is null || !ScribeModel.IsValidFormat(o.Format, codec))
                {
                    Report(context, UnsupportedModel, location,
                        $"Member '{label}' uses Format value {o.Format}, which is not valid for '{entry.MemberType.ToDisplayString()}'.");
                }

                break;
            case ScribeKind.String:
                if (o.Format != 0)
                {
                    Report(context, UnsupportedModel, location,
                        $"Member '{label}' is variable-size, so Format is not valid.");
                }

                CheckVariableFraming(context, type, entry);
                break;
            case ScribeKind.Bytes:
                if (o.Format != 0 || o.Encoding != 0)
                {
                    Report(context, UnsupportedModel, location,
                        $"Member '{label}' is variable-size, so Format/TextEncoding are not valid.");
                }

                CheckVariableFraming(context, type, entry);
                break;
            case ScribeKind.Array:
            case ScribeKind.List:
                CheckCollection(context, type, entry);
                break;
            case ScribeKind.Nested:
                if (o.Format != 0 || o.Prefix != 0 || o.FixedLength != 0 || o.CountFrom is not null || o.Encoding != 0)
                {
                    Report(context, UnsupportedModel, location,
                        $"Member '{label}' is a nested [ScribeSerializable] type, which takes no Format/LengthPrefix/FixedLength/CountFrom/TextEncoding options.");
                }

                break;
            default:
                if (entry.MemberType.TypeKind == TypeKind.Class || entry.MemberType.TypeKind == TypeKind.Struct)
                {
                    Report(context, NestedMissingAttribute, location, label, entry.MemberType.ToDisplayString());
                }
                else
                {
                    Report(context, UnsupportedModel, location,
                        $"Member '{label}' has unsupported type '{entry.MemberType.ToDisplayString()}'.");
                }

                break;
        }
    }

    private static void CheckVariableFraming(SymbolAnalysisContext context, INamedTypeSymbol type, Entry entry)
    {
        var label = type.ToDisplayString() + "." + entry.Symbol.Name;
        var location = AttrLocation(entry.Attr, entry.Symbol);
        var o = entry.Options;

        if (o.FixedLength > 0)
        {
            if ((o.Prefix != 0 && o.Prefix != 1) || o.CountFrom is not null)
            {
                Report(context, UnsupportedModel, location,
                    $"Member '{label}' has both FixedLength and a length prefix or CountFrom. Fixed-size members carry no prefix.");
            }

            return;
        }

        if (o.CountFrom is not null)
        {
            if (o.Prefix != 0 && o.Prefix != 1)
            {
                Report(context, UnsupportedModel, location,
                    $"Member '{label}' combines CountFrom with a length prefix. No prefix is written when the count comes from '{o.CountFrom}'.");
            }
        }
    }

    private static void CheckCollection(SymbolAnalysisContext context, INamedTypeSymbol type, Entry entry)
    {
        var label = type.ToDisplayString() + "." + entry.Symbol.Name;
        var location = AttrLocation(entry.Attr, entry.Symbol);
        var o = entry.Options;
        var element = entry.Facts.Element;

        if (o.Encoding != 0)
        {
            Report(context, UnsupportedModel, location,
                $"Member '{label}' sets TextEncoding, which is only valid for string members (and string collection elements).");
        }

        if (element is null)
        {
            Report(context, UnsupportedModel, location,
                $"Member '{label}' has unsupported collection elements. Supported elements: primitives, enums, string, and nested [ScribeSerializable] types.");
            return;
        }

        if (element.Kind == ScribeKind.String || element.Kind == ScribeKind.Nested)
        {
            if (o.Format != 0)
            {
                Report(context, UnsupportedModel, location,
                    $"Member '{label}' has collection elements of type '{element.SelfDisplay}', so Format is not valid.");
            }
        }

        if (o.FixedLength > 0)
        {
            if (element.Kind == ScribeKind.String && o.Prefix == 1)
            {
                Report(context, UnsupportedModel, location,
                    $"Member '{label}' has string elements, which need a LengthPrefix even with a fixed count.");
            }

            if (o.CountFrom is not null)
            {
                Report(context, UnsupportedModel, location,
                    $"Member '{label}' combines CountFrom with FixedLength. The count comes from '{o.CountFrom}'.");
            }

            return;
        }

        if (o.CountFrom is not null)
        {
            if (o.Prefix != 0 && o.Prefix != 1)
            {
                Report(context, UnsupportedModel, location,
                    $"Member '{label}' combines CountFrom with a length prefix. No prefix is written when the count comes from '{o.CountFrom}'.");
            }
        }
    }

    private static void CheckNestedAttributes(
        SymbolAnalysisContext context,
        INamedTypeSymbol type,
        System.Collections.Generic.List<Entry> entries)
    {
        foreach (var entry in entries)
        {
            if (entry.Facts.Kind == ScribeKind.Nested)
            {
                continue;
            }

            if (entry.Facts.Element is not null && entry.Facts.Element.Kind == ScribeKind.Nested)
            {
                continue;
            }

            if (entry.Facts.Kind != ScribeKind.Unsupported)
            {
                continue;
            }

            var memberType = entry.MemberType;
            if ((memberType.TypeKind == TypeKind.Class || memberType.TypeKind == TypeKind.Struct) &&
                memberType is INamedTypeSymbol &&
                !ScribeModel.IsNullable(memberType))
            {
                // Source-defined types are missing the attribute; BCL types such
                // as Dictionary<,> simply cannot be serialized.
                if (memberType.DeclaringSyntaxReferences.Length > 0)
                {
                    Report(context, NestedMissingAttribute, AttrLocation(entry.Attr, entry.Symbol),
                        type.ToDisplayString() + "." + entry.Symbol.Name, memberType.ToDisplayString());
                }
                else
                {
                    Report(context, UnsupportedModel, AttrLocation(entry.Attr, entry.Symbol),
                        $"Member '{type.ToDisplayString()}.{entry.Symbol.Name}' has unsupported type '{memberType.ToDisplayString()}'.");
                }
            }
            else if (!(memberType is IErrorTypeSymbol))
            {
                Report(context, UnsupportedModel, AttrLocation(entry.Attr, entry.Symbol),
                    $"Member '{type.ToDisplayString()}.{entry.Symbol.Name}' has unsupported type '{memberType.ToDisplayString()}'.");
            }
        }
    }

    private static void CheckGenerationFallback(
        SymbolAnalysisContext context,
        INamedTypeSymbol type,
        System.Collections.Generic.List<Entry> entries)
    {
        var hasBaseMembers = false;
        foreach (var entry in entries)
        {
            if (!entry.DeclaredHere)
            {
                hasBaseMembers = true;
                break;
            }
        }

        if (hasBaseMembers)
        {
            Report(context, BaseMembersFallback, type.Locations.Length > 0 ? type.Locations[0] : Location.None,
                type.ToDisplayString());
        }

        var blocker = NonPartialName(type);
        if (blocker is not null)
        {
            Report(context, MakePartial, type.Locations.Length > 0 ? type.Locations[0] : Location.None,
                type.ToDisplayString(), "or a containing type ('" + blocker + "') is not partial");
        }
        else if (type.IsGenericType)
        {
            Report(context, MakePartial, type.Locations.Length > 0 ? type.Locations[0] : Location.None,
                type.ToDisplayString(), "is generic");
        }
    }
}
