using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using System.Threading;
namespace StreamScribe.Generators;

public sealed partial class ScribeGenerator : IIncrementalGenerator
{
    private static bool FillTypeDetails(GenMember member)
    {
        var memberType = member.MemberType;
        if (memberType is null)
        {
            return false;
        }

        if (member.Facts.IsEnum && memberType is INamedTypeSymbol enumType)
        {
            member.CodecSymbol = enumType.EnumUnderlyingType;
        }
        else if (member.Facts.Kind == ScribeKind.Primitive)
        {
            member.CodecSymbol = memberType;
        }

        member.PrimitiveId = PrimitiveId(memberType, member.Facts);
        if (member.Facts.Kind == ScribeKind.Primitive && member.PrimitiveId.Length == 0)
        {
            return false;
        }

        if ((member.Facts.Kind == ScribeKind.Array || member.Facts.Kind == ScribeKind.List) &&
            member.Facts.Element is not null && member.Facts.Element.Kind == ScribeKind.Primitive)
        {
            member.ElementPrimitiveId = PrimitiveIdFromDisplay(member.Facts.Element.CodecDisplay, member.Facts.Element.IsEnum);
        }

        return true;
    }

    private static ITypeSymbol? GetElementSymbol(ITypeSymbol memberType)
    {
        if (memberType is IArrayTypeSymbol array)
        {
            return array.ElementType;
        }

        if (memberType is INamedTypeSymbol named &&
            named.OriginalDefinition.ToDisplayString() == "System.Collections.Generic.List<T>" &&
            named.TypeArguments.Length == 1)
        {
            return named.TypeArguments[0];
        }

        return null;
    }

    private static string PrimitiveId(ITypeSymbol type, TypeFacts facts)
    {
        if (facts.IsEnum)
        {
            return "enum";
        }

        switch (type.SpecialType)
        {
            case SpecialType.System_Boolean: return "bool";
            case SpecialType.System_Char: return "char";
            case SpecialType.System_SByte: return "sbyte";
            case SpecialType.System_Byte: return "byte";
            case SpecialType.System_Int16: return "short";
            case SpecialType.System_UInt16: return "ushort";
            case SpecialType.System_Int32: return "int";
            case SpecialType.System_UInt32: return "uint";
            case SpecialType.System_Int64: return "long";
            case SpecialType.System_UInt64: return "ulong";
            case SpecialType.System_Single: return "float";
            case SpecialType.System_Double: return "double";
        }

        if (type is INamedTypeSymbol named)
        {
            switch (named.Name)
            {
                case "Half": return "half";
                case "Guid": return "guid";
                case "DateTime": return "datetime";
                case "TimeSpan": return "timespan";
                case "DateTimeOffset": return "datetimeoffset";
                case "Decimal": return "decimal";
            }
        }

        return string.Empty;
    }

    private static string CanonicalCodecDisplay(string codecDisplay)
    {
        var d = codecDisplay.Trim();
        if (d.StartsWith("global::"))
        {
            d = d.Substring(8);
        }

        return d;
    }

    private static string PrimitiveIdFromDisplay(string codecDisplay, bool isEnum)
    {
        if (isEnum)
        {
            return "enum";
        }

        // NOTE: SymbolDisplayFormat.FullyQualifiedFormat sets UseSpecialTypes,
        // so special types arrive as C# keywords ("int") rather than
        // "global::System.Int32". Accept every spelling.
        var d = CanonicalCodecDisplay(codecDisplay);
        if (d == "bool" || d == "System.Boolean") return "bool";
        if (d == "char" || d == "System.Char") return "char";
        if (d == "sbyte" || d == "System.SByte") return "sbyte";
        if (d == "byte" || d == "System.Byte") return "byte";
        if (d == "short" || d == "System.Int16") return "short";
        if (d == "ushort" || d == "System.UInt16") return "ushort";
        if (d == "int" || d == "System.Int32") return "int";
        if (d == "uint" || d == "System.UInt32") return "uint";
        if (d == "long" || d == "System.Int64") return "long";
        if (d == "ulong" || d == "System.UInt64") return "ulong";
        if (d == "float" || d == "System.Single") return "float";
        if (d == "double" || d == "System.Double") return "double";
        if (d == "Half" || d == "System.Half") return "half";
        if (d == "Guid" || d == "System.Guid") return "guid";
        if (d == "DateTime" || d == "System.DateTime") return "datetime";
        if (d == "TimeSpan" || d == "System.TimeSpan") return "timespan";
        if (d == "DateTimeOffset" || d == "System.DateTimeOffset") return "datetimeoffset";
        if (d == "decimal" || d == "Decimal" || d == "System.Decimal") return "decimal";
        return string.Empty;
    }

    private static bool ValidateMembers(
        System.Collections.Generic.List<GenMember> members,
        ClassOptions classOptions)
    {
        foreach (var member in members)
        {
            if (member.Options.Order < 0 || member.Options.FixedLength < 0 || member.Options.PadAfter < 0)
            {
                return false;
            }

            if (member.Options.BitOffset < 0 || member.Options.BitWidth < 0)
            {
                return false;
            }
        }

        var byOrder = new System.Collections.Generic.Dictionary<int, System.Collections.Generic.List<GenMember>>();
        foreach (var member in members)
        {
            if (!byOrder.ContainsKey(member.Options.Order))
            {
                byOrder[member.Options.Order] = new System.Collections.Generic.List<GenMember>();
            }

            byOrder[member.Options.Order].Add(member);
        }

        foreach (var pair in byOrder)
        {
            var group = pair.Value;
            if (group.Count <= 1)
            {
                continue;
            }

            var bits = 0;
            foreach (var m in group)
            {
                if (m.IsBitField) bits++;
            }

            if (bits != 0 && bits != group.Count)
            {
                return false;
            }

            if (bits == 0)
            {
                return false;
            }
        }

        foreach (var member in members)
        {
            if (!ValidateMember(member))
            {
                return false;
            }
        }

        var indexByName = new System.Collections.Generic.Dictionary<string, int>(System.StringComparer.Ordinal);
        for (var i = 0; i < members.Count; i++)
        {
            indexByName[members[i].Name] = i;
        }

        for (var i = 0; i < members.Count; i++)
        {
            var member = members[i];
            if (member.CountFrom is null)
            {
                continue;
            }

            if (!indexByName.TryGetValue(member.CountFrom, out var sourceIndex))
            {
                return false;
            }

            var source = members[sourceIndex];
            if (source.Options.Order >= member.Options.Order)
            {
                return false;
            }

            if (source.Facts.Kind != ScribeKind.Primitive || source.CodecSymbol is null ||
                !ScribeModel.IsIntegralCodec(source.CodecSymbol))
            {
                return false;
            }
        }

        if (!ValidateConditionals(members))
        {
            return false;
        }

        var seenOptional = false;
        foreach (var member in members)
        {
            if (member.Options.Optional)
            {
                if (member.IsBitField)
                {
                    return false;
                }

                seenOptional = true;
            }
            else if (seenOptional)
            {
                return false;
            }
        }

        return true;
    }
}
