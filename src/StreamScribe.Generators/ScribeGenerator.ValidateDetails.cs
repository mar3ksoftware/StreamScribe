using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using System.Threading;
namespace StreamScribe.Generators;

public sealed partial class ScribeGenerator : IIncrementalGenerator
{
    private static bool ValidateConditionals(System.Collections.Generic.List<GenMember> members)
    {
        var indexByName = new System.Collections.Generic.Dictionary<string, int>(System.StringComparer.Ordinal);
        for (var i = 0; i < members.Count; i++)
        {
            // Duplicate member names are rejected by the analyzer (SS1012 path);
            // the generator only needs a lookup, first wins.
            if (!indexByName.ContainsKey(members[i].Name))
            {
                indexByName[members[i].Name] = i;
            }
        }

        for (var i = 0; i < members.Count; i++)
        {
            var member = members[i];
            if (member.When is null)
            {
                continue;
            }

            var parsed = ScribeModel.ParseWhenSyntax(member.When);
            if (parsed is null)
            {
                return false;
            }

            if (!indexByName.TryGetValue(parsed.Name, out var sourceIndex) || sourceIndex == i)
            {
                return false;
            }

            var source = members[sourceIndex];
            if (source.Options.Order >= member.Options.Order)
            {
                return false;
            }

            var sourceType = source.MemberType;
            var isBool = sourceType is not null && sourceType.SpecialType == SpecialType.System_Boolean;
            var isEnum = sourceType is not null && sourceType.TypeKind == TypeKind.Enum;
            var isIntegral = sourceType is not null && !isEnum && ScribeModel.IsIntegralCodec(sourceType);
            if (sourceType is null || (!isBool && !isEnum && !isIntegral))
            {
                return false;
            }

            if (source.Options.Optional)
            {
                return false;
            }

            string literal;
            var op = parsed.Op;
            if (isBool)
            {
                if (op == 0)
                {
                    literal = "true";
                }
                else if (parsed.Literal is null || !bool.TryParse(parsed.Literal, out var boolLiteral))
                {
                    return false;
                }
                else
                {
                    literal = boolLiteral ? "true" : "false";
                }
            }
            else
            {
                if (op == 0)
                {
                    // Bare enum/integral member: present when non-zero.
                    op = 2;
                }

                var lit = parsed.Literal ?? (op == 2 && parsed.Op == 0 ? "0" : null);
                if (lit is null)
                {
                    return false;
                }

                if (isEnum && TryEnumLiteral(sourceType, lit, out var enumLiteral))
                {
                    literal = enumLiteral;
                }
                else if (!ScribeModel.TryParseWhenInteger(lit, out literal))
                {
                    return false;
                }
            }

            member.WhenSourceName = parsed.Name;
            member.WhenOp = op;
            member.WhenLiteral = literal;
            member.WhenSourceDisplay = source.Facts.SelfDisplay;
            member.WhenSourceIsBool = isBool;

            if (member.IsBitField || member.Options.Optional)
            {
                return false;
            }

            foreach (var other in members)
            {
                if (other.CountFrom == member.Name)
                {
                    return false;
                }
            }

            if (member.CountFrom is not null)
            {
                if (!indexByName.TryGetValue(member.CountFrom, out var countIndex))
                {
                    return false;
                }

                if (members[countIndex].When is not null)
                {
                    return false;
                }
            }
        }

        return true;
    }

    private static bool ValidateMember(GenMember member)
    {
        var o = member.Options;
        if (member.IsBitField)
        {
            if (o.BitWidth < 1)
            {
                return false;
            }

            if (o.Format != 0 || o.Prefix != 0 || o.FixedLength != 0 || o.CountFrom is not null ||
                o.PadAfter != 0 || o.Optional || o.Encoding != 0 || o.When is not null || member.ConverterDisplay is not null || member.ConverterName is not null)
            {
                return false;
            }

            if (member.PrimitiveId == "char" || member.PrimitiveId.Length == 0)
            {
                return false;
            }

            if (member.PrimitiveId == "bool")
            {
                return o.BitWidth == 1;
            }

            if (member.CodecSymbol is null || !ScribeModel.IsIntegralCodec(member.CodecSymbol))
            {
                return false;
            }

            if (o.BitWidth > ScribeModel.CodecCapacity(member.CodecSymbol))
            {
                return false;
            }

            return o.BitOffset + o.BitWidth <= 64;
        }

        if (member.ConverterDisplay is not null || member.ConverterName is not null)
        {
            return o.Format == 0 && o.Prefix == 0 && o.FixedLength == 0 && o.CountFrom is null &&
                   o.Encoding == 0;
        }

        switch (member.Facts.Kind)
        {
            case ScribeKind.Primitive:
                if (o.CountFrom is not null || o.Prefix != 0 || o.FixedLength != 0 || o.Encoding != 0)
                {
                    return false;
                }

                return member.CodecSymbol is not null && ScribeModel.IsValidFormat(o.Format, member.CodecSymbol);
            case ScribeKind.String:
                if (o.Format != 0)
                {
                    return false;
                }

                return ValidateVariableFraming(o);
            case ScribeKind.Bytes:
                if (o.Format != 0 || o.Encoding != 0)
                {
                    return false;
                }

                return ValidateVariableFraming(o);
            case ScribeKind.Array:
            case ScribeKind.List:
                return ValidateCollection(member);
            case ScribeKind.Nested:
                return o.Format == 0 && o.Prefix == 0 && o.FixedLength == 0 && o.CountFrom is null &&
                       o.Encoding == 0;
            default:
                return false;
        }
    }

    private static bool ValidateVariableFraming(FieldOptions o)
    {
        if (o.FixedLength > 0)
        {
            // Explicit concrete prefixes are rejected alongside FixedLength.
            if (o.Prefix != 0 && o.Prefix != 1)
            {
                return false;
            }

            return o.CountFrom is null;
        }

        if (o.CountFrom is not null)
        {
            return o.Prefix == 0 || o.Prefix == 1;
        }

        return true;
    }

    private static bool ValidateCollection(GenMember member)
    {
        var o = member.Options;
        if (o.Encoding != 0)
        {
            return false;
        }

        var element = member.Facts.Element;
        if (element is null)
        {
            return false;
        }

        if (element.Kind == ScribeKind.String || element.Kind == ScribeKind.Nested)
        {
            if (o.Format != 0)
            {
                return false;
            }
        }
        else if (element.Kind == ScribeKind.Primitive)
        {
            if (member.ElementCodecSymbol is null ||
                !ScribeModel.IsValidFormat(o.Format, member.ElementCodecSymbol))
            {
                return false;
            }
        }
        else
        {
            return false;
        }

        if (o.FixedLength > 0)
        {
            if (element.Kind == ScribeKind.String && o.Prefix == 1)
            {
                return false;
            }

            return o.CountFrom is null;
        }

        if (o.CountFrom is not null)
        {
            return o.Prefix == 0 || o.Prefix == 1;
        }

        return true;
    }

    private static System.Collections.Generic.List<GenBitGroup>? BuildBitGroups(
        System.Collections.Generic.List<GenMember> members)
    {
        var groups = new System.Collections.Generic.List<GenBitGroup>();
        var byOrder = new System.Collections.Generic.Dictionary<int, System.Collections.Generic.List<GenMember>>();
        foreach (var member in members)
        {
            if (!member.IsBitField)
            {
                continue;
            }

            if (!byOrder.ContainsKey(member.Options.Order))
            {
                byOrder[member.Options.Order] = new System.Collections.Generic.List<GenMember>();
            }

            byOrder[member.Options.Order].Add(member);
        }

        foreach (var pair in byOrder)
        {
            var list = pair.Value;
            list.Sort(static (a, b) => a.Options.BitOffset.CompareTo(b.Options.BitOffset));

            var endian = list[0].ResolvedEndian;
            foreach (var m in list)
            {
                if (m.ResolvedEndian != endian)
                {
                    return null;
                }
            }

            for (var i = 1; i < list.Count; i++)
            {
                if (list[i].Options.BitOffset < list[i - 1].Options.BitOffset + list[i - 1].Options.BitWidth)
                {
                    return null;
                }
            }

            var highest = 0;
            foreach (var m in list)
            {
                var end = m.Options.BitOffset + m.Options.BitWidth;
                if (end > highest) highest = end;
            }

            if (highest > 64)
            {
                return null;
            }

            var storage = highest <= 8 ? 8 : highest <= 16 ? 16 : highest <= 32 ? 32 : 64;
            groups.Add(new GenBitGroup
            {
                Order = pair.Key,
                StorageBits = storage,
                ResolvedEndian = endian,
                EndianName = ScribeModel.EndianName(endian) ?? "Little",
                Members = list,
            });
        }

        return groups;
    }

    private static bool IsPartial(INamedTypeSymbol type)
    {
        var found = false;
        foreach (var reference in type.DeclaringSyntaxReferences)
        {
            var syntax = reference.GetSyntax();
            if (syntax is TypeDeclarationSyntax declaration)
            {
                found = true;
                var partial = false;
                foreach (var modifier in declaration.Modifiers)
                {
                    if (modifier.IsKind(SyntaxKind.PartialKeyword))
                    {
                        partial = true;
                        break;
                    }
                }

                if (!partial)
                {
                    return false;
                }
            }
            else
            {
                return false;
            }
        }

        return found;
    }
}
