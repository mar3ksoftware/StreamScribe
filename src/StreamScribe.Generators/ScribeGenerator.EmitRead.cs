using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using System.Threading;
namespace StreamScribe.Generators;

public sealed partial class ScribeGenerator : IIncrementalGenerator
{
    private static void EmitReadBody(GenType model, System.Text.StringBuilder sb, string indent, System.Collections.Generic.HashSet<ISymbol> emittedTypes, bool cursor)
    {
        sb.AppendLine(indent + "options ??= " + SO + ".Default;");
        sb.AppendLine(indent + SW + ".EnterDepth(options, 0, \"" + model.FullDisplay + "\");");
        sb.AppendLine(indent + "var __result = new " + model.Name + "();");

        var bitByOrder = new System.Collections.Generic.Dictionary<int, GenBitGroup>();
        foreach (var group in model.BitGroups)
        {
            bitByOrder[group.Order] = group;
        }

        var index = 0;
        while (index < model.Members.Count)
        {
            var member = model.Members[index];
            if (member.IsBitField)
            {
                var group = bitByOrder[member.Options.Order];
                EmitReadBitGroup(group, sb, indent, cursor);
                while (index < model.Members.Count && model.Members[index].Options.Order == member.Options.Order)
                {
                    index++;
                }
            }
            else
            {
                if (member.Options.Optional)
                {
                    sb.AppendLine(indent + (cursor ? "if (s.Remaining == 0) { goto __scribe_done; }" : "if (s is " + ISC + " __o" + index + " && __o" + index + ".Remaining == 0) { goto __scribe_done; }"));
                }

                EmitReadMember(member, index, sb, indent, emittedTypes, cursor);
                index++;
            }
        }

        if (model.HasOptional)
        {
            sb.AppendLine(indent + "__scribe_done: ;");
        }

        sb.AppendLine(indent + "return __result;");
    }

    private static void EmitReadMember(GenMember member, int index, System.Text.StringBuilder sb, string indent, System.Collections.Generic.HashSet<ISymbol> emittedTypes, bool cursor)
    {
        if (member.When is not null)
        {
            var target = "__result.@" + member.Name;
            sb.AppendLine(indent + "if (" + WhenConditionExpr(member, "__result") + ")");
            sb.AppendLine(indent + "{");
            EmitReadMemberCore(member, index, sb, indent + "    ", emittedTypes, cursor);
            sb.AppendLine(indent + "}");
            sb.AppendLine(indent + "else");
            sb.AppendLine(indent + "{");
            sb.AppendLine(indent + "    " + target + " = default!;");
            sb.AppendLine(indent + "}");
            return;
        }

        EmitReadMemberCore(member, index, sb, indent, emittedTypes, cursor);
    }

    private static void EmitReadMemberCore(GenMember member, int index, System.Text.StringBuilder sb, string indent, System.Collections.Generic.HashSet<ISymbol> emittedTypes, bool cursor)
    {
        var target = "__result.@" + member.Name;
        if (member.ConverterDisplay is not null)
        {
            sb.AppendLine(indent + target + " = (" + member.Facts.SelfDisplay + ")" + SW + ".ReadConverted(" + RefS(cursor) + "s, " + EndianExpr(member) + ", typeof(" + member.ConverterDisplay + "), typeof(" + member.Facts.SelfDisplay + "), \"" + member.Name + "\")!;");
        }
        else if (member.ConverterName is not null)
        {
            sb.AppendLine(indent + target + " = (" + member.Facts.SelfDisplay + ")" + SW + ".ReadConvertedNamed(" + RefS(cursor) + "s, " + EndianExpr(member) + ", \"" + EscapeLiteral(member.ConverterName) + "\", typeof(" + member.Facts.SelfDisplay + "), \"" + member.Name + "\", " + FieldAttributeExpr(member.Options) + ")!;");
        }
        else
        {
            switch (member.Facts.Kind)
            {
                case ScribeKind.Primitive:
                    sb.AppendLine(indent + target + " = " + ReadPrimitiveExpr(member, "s", cursor) + ";");
                    break;
                case ScribeKind.String:
                    sb.AppendLine(indent + target + " = " + SW + ".ReadString(" + RefS(cursor) + "s, " + EndianExpr(member) + ", " + PrefixExpr(member) + ", " + member.Options.FixedLength + ", " + EncodingExpr(member) + ", options, " + ReadCountExpr(member, "__result") + ", \"" + member.Name + "\");");
                    break;
                case ScribeKind.Bytes:
                    sb.AppendLine(indent + target + " = " + SW + ".ReadBytes(" + RefS(cursor) + "s, " + EndianExpr(member) + ", " + PrefixExpr(member) + ", " + member.Options.FixedLength + ", options, " + ReadCountExpr(member, "__result") + ", \"" + member.Name + "\");");
                    break;
                case ScribeKind.Array:
                case ScribeKind.List:
                    EmitReadCollection(member, index, sb, indent, emittedTypes, cursor);
                    break;
                case ScribeKind.Nested:
                    if (IsEmitted(emittedTypes, member.Facts.SelfSymbol))
                    {
                        sb.AppendLine(indent + target + " = " + member.Facts.SelfDisplay + (cursor ? ".ScribeReadFromSpan(ref s, options);" : ".ScribeReadFrom(s, options);"));
                    }
                    else
                    {
                        sb.AppendLine(indent + target + " = " + SS + ".Deserialize<" + member.Facts.SelfDisplay + ">(" + RefS(cursor) + "s, options);");
                    }
                    break;
            }
        }

        if (member.Options.PadAfter > 0)
        {
            sb.AppendLine(indent + SE + ".SkipBytes(" + RefS(cursor) + "s, " + member.Options.PadAfter + ");");
        }
    }

    private static string ReadCountExpr(GenMember member, string receiver)
    {
        if (member.CountFrom is null)
        {
            return "-1";
        }

        return SW + ".ToCount(" + receiver + ".@" + member.CountFrom + ", \"" + member.Name + "\")";
    }

    private static string ReadPrimitiveExpr(GenMember member, string stream, bool cursor)
    {
        var e = EndianExpr(member);
        var f = FormatExpr(member);
        if (member.Facts.IsEnum)
        {
            var read = ReadCodecExpr(member, stream, cursor);
            return "(" + member.Facts.SelfDisplay + ")(" + read + ")";
        }

        switch (member.PrimitiveId)
        {
            case "bool": return SE + ".ReadBoolean(" + RefS(cursor) + stream + ")";
            case "char": return "(char)" + SE + ".ReadUInt16(" + RefS(cursor) + stream + ", " + e + ")";
            case "sbyte": return stream + ".ReadInt8()";
            case "byte": return stream + ".ReadUInt8()";
            case "short": return SE + ".ReadInt16(" + RefS(cursor) + stream + ", " + e + ")";
            case "ushort": return SE + ".ReadUInt16(" + RefS(cursor) + stream + ", " + e + ")";
            case "int": return SW + ".ReadInt32(" + RefS(cursor) + stream + ", " + e + ", " + f + ")";
            case "uint": return SW + ".ReadUInt32(" + RefS(cursor) + stream + ", " + e + ", " + f + ")";
            case "long": return SW + ".ReadInt64(" + RefS(cursor) + stream + ", " + e + ", " + f + ")";
            case "ulong": return SW + ".ReadUInt64(" + RefS(cursor) + stream + ", " + e + ", " + f + ")";
            case "float": return SE + ".ReadSingle(" + RefS(cursor) + stream + ", " + e + ")";
            case "double": return SE + ".ReadDouble(" + RefS(cursor) + stream + ", " + e + ")";
            case "half": return SE + ".ReadHalf(" + RefS(cursor) + stream + ", " + e + ")";
            case "guid": return SE + ".ReadGuid(" + RefS(cursor) + stream + ")";
            case "datetime": return SE + ".ReadDateTimeUtc(" + RefS(cursor) + stream + ", " + e + ")";
            case "timespan": return "new global::System.TimeSpan(" + SE + ".ReadInt64(" + RefS(cursor) + stream + ", " + e + "))";
            case "datetimeoffset": return SW + ".ReadDateTimeOffset(" + RefS(cursor) + stream + ", " + e + ")";
            default: return SW + ".ReadDecimal(" + RefS(cursor) + stream + ", " + e + ")";
        }
    }

    private static string ReadCodecExpr(GenMember member, string stream, bool cursor)
    {
        var e = EndianExpr(member);
        var f = FormatExpr(member);
        switch (member.CodecSymbol?.SpecialType)
        {
            case SpecialType.System_Byte: return stream + ".ReadUInt8()";
            case SpecialType.System_SByte: return stream + ".ReadInt8()";
            case SpecialType.System_Int16: return SE + ".ReadInt16(" + RefS(cursor) + stream + ", " + e + ")";
            case SpecialType.System_UInt16: return SE + ".ReadUInt16(" + RefS(cursor) + stream + ", " + e + ")";
            case SpecialType.System_Int32: return SW + ".ReadInt32(" + RefS(cursor) + stream + ", " + e + ", " + f + ")";
            case SpecialType.System_UInt32: return SW + ".ReadUInt32(" + RefS(cursor) + stream + ", " + e + ", " + f + ")";
            case SpecialType.System_Int64: return SW + ".ReadInt64(" + RefS(cursor) + stream + ", " + e + ", " + f + ")";
            default: return SW + ".ReadUInt64(" + RefS(cursor) + stream + ", " + e + ", " + f + ")";
        }
    }

    private static void EmitReadCollection(GenMember member, int index, System.Text.StringBuilder sb, string indent, System.Collections.Generic.HashSet<ISymbol> emittedTypes, bool cursor)
    {
        var isArray = member.Facts.Kind == ScribeKind.Array;
        var element = member.Facts.Element;
        if (element is null)
        {
            return;
        }

        var itemType = element.SelfDisplay;
        if (member.Options.FixedLength > 0)
        {
            sb.AppendLine(indent + "int __c" + index + " = " + member.Options.FixedLength + ";");
            sb.AppendLine(indent + SW + ".CheckLengthLimit(__c" + index + ", options, \"" + member.Name + "\");");
        }
        else if (member.CountFrom is not null)
        {
            sb.AppendLine(indent + "int __c" + index + " = " + SW + ".ToCount(__result.@" + member.CountFrom + ", \"" + member.Name + "\");");
            sb.AppendLine(indent + SW + ".CheckLengthLimit(__c" + index + ", options, \"" + member.Name + "\");");
        }
        else
        {
            sb.AppendLine(indent + "int __c" + index + " = " + SW + ".ReadCountPrefix(" + RefS(cursor) + "s, " + PrefixExpr(member) + ", " + EndianExpr(member) + ", options, \"" + member.Name + "\");");
        }

        var bulkReadMethod = BulkArrayMethod(member, element, read: true);
        if (bulkReadMethod is not null)
        {
            var endianArg = bulkReadMethod == "ReadBooleanArray" || bulkReadMethod == "ReadSByteArray" || bulkReadMethod == "ReadByteElements"
                ? string.Empty
                : ", " + EndianExpr(member);
            if (isArray)
            {
                sb.AppendLine(indent + "__result.@" + member.Name + " = " + SW + "." + bulkReadMethod + "(" + RefS(cursor) + "s, __c" + index + endianArg + ");");
            }
            else
            {
                sb.AppendLine(indent + "__result.@" + member.Name + " = new global::System.Collections.Generic.List<" + itemType + ">(" + SW + "." + bulkReadMethod + "(" + RefS(cursor) + "s, __c" + index + endianArg + "));");
            }
        }
        else if (isArray)
        {
            sb.AppendLine(indent + "var __a" + index + " = new " + itemType + "[__c" + index + "];");
            sb.AppendLine(indent + "for (int __i" + index + " = 0; __i" + index + " < __c" + index + "; __i" + index + "++)");
            sb.AppendLine(indent + "{");
            sb.AppendLine(indent + "    __a" + index + "[__i" + index + "] = " + ReadElementExpr(member, element, "s", emittedTypes, cursor) + ";");
            sb.AppendLine(indent + "}");
            sb.AppendLine(indent + "__result.@" + member.Name + " = __a" + index + ";");
        }
        else
        {
            sb.AppendLine(indent + "var __l" + index + " = new global::System.Collections.Generic.List<" + itemType + ">(__c" + index + ");");
            sb.AppendLine(indent + "for (int __i" + index + " = 0; __i" + index + " < __c" + index + "; __i" + index + "++)");
            sb.AppendLine(indent + "{");
            sb.AppendLine(indent + "    __l" + index + ".Add(" + ReadElementExpr(member, element, "s", emittedTypes, cursor) + ");");
            sb.AppendLine(indent + "}");
            sb.AppendLine(indent + "__result.@" + member.Name + " = __l" + index + ";");
        }
    }

    private static string ReadElementExpr(GenMember member, TypeFacts element, string stream, System.Collections.Generic.HashSet<ISymbol> emittedTypes, bool cursor)
    {
        var e = EndianExpr(member);
        if (element.Kind == ScribeKind.String)
        {
            return SW + ".ReadStringElement(" + RefS(cursor) + stream + ", " + e + ", " + PrefixExpr(member) + ", " + EncodingExpr(member) + ", options, \"" + member.Name + "\")";
        }

        if (element.Kind == ScribeKind.Nested)
        {
            return IsEmitted(emittedTypes, element.SelfSymbol)
                ? element.SelfDisplay + (cursor ? ".ScribeReadFromSpan(ref " + stream + ", options)" : ".ScribeReadFrom(" + stream + ", options)")
                : SS + ".Deserialize<" + element.SelfDisplay + ">(" + RefS(cursor) + stream + ", options)";
        }

        var primitiveId = member.ElementPrimitiveId;
        var f = FormatExpr(member);
        if (element.IsEnum)
        {
            string read;
            switch (PrimitiveIdFromDisplay(element.CodecDisplay, false))
            {
                case "int": read = SW + ".ReadInt32(" + RefS(cursor) + stream + ", " + e + ", " + f + ")"; break;
                case "uint": read = SW + ".ReadUInt32(" + RefS(cursor) + stream + ", " + e + ", " + f + ")"; break;
                case "long": read = SW + ".ReadInt64(" + RefS(cursor) + stream + ", " + e + ", " + f + ")"; break;
                case "ulong": read = SW + ".ReadUInt64(" + RefS(cursor) + stream + ", " + e + ", " + f + ")"; break;
                case "short": read = SE + ".ReadInt16(" + RefS(cursor) + stream + ", " + e + ")"; break;
                case "ushort": read = SE + ".ReadUInt16(" + RefS(cursor) + stream + ", " + e + ")"; break;
                case "sbyte": read = stream + ".ReadInt8()"; break;
                default: read = stream + ".ReadUInt8()"; break;
            }

            return "(" + element.SelfDisplay + ")(" + read + ")";
        }

        switch (primitiveId)
        {
            case "bool": return SE + ".ReadBoolean(" + RefS(cursor) + stream + ")";
            case "char": return "(char)" + SE + ".ReadUInt16(" + RefS(cursor) + stream + ", " + e + ")";
            case "sbyte": return stream + ".ReadInt8()";
            case "byte": return stream + ".ReadUInt8()";
            case "short": return SE + ".ReadInt16(" + RefS(cursor) + stream + ", " + e + ")";
            case "ushort": return SE + ".ReadUInt16(" + RefS(cursor) + stream + ", " + e + ")";
            case "int": return SW + ".ReadInt32(" + RefS(cursor) + stream + ", " + e + ", " + f + ")";
            case "uint": return SW + ".ReadUInt32(" + RefS(cursor) + stream + ", " + e + ", " + f + ")";
            case "long": return SW + ".ReadInt64(" + RefS(cursor) + stream + ", " + e + ", " + f + ")";
            case "ulong": return SW + ".ReadUInt64(" + RefS(cursor) + stream + ", " + e + ", " + f + ")";
            case "float": return SE + ".ReadSingle(" + RefS(cursor) + stream + ", " + e + ")";
            case "double": return SE + ".ReadDouble(" + RefS(cursor) + stream + ", " + e + ")";
            case "half": return SE + ".ReadHalf(" + RefS(cursor) + stream + ", " + e + ")";
            case "guid": return SE + ".ReadGuid(" + RefS(cursor) + stream + ")";
            case "datetime": return SE + ".ReadDateTimeUtc(" + RefS(cursor) + stream + ", " + e + ")";
            case "timespan": return "new global::System.TimeSpan(" + SE + ".ReadInt64(" + RefS(cursor) + stream + ", " + e + "))";
            case "datetimeoffset": return SW + ".ReadDateTimeOffset(" + RefS(cursor) + stream + ", " + e + ")";
            default: return SW + ".ReadDecimal(" + RefS(cursor) + stream + ", " + e + ")";
        }
    }

    private static void EmitReadBitGroup(GenBitGroup group, System.Text.StringBuilder sb, string indent, bool cursor)
    {
        sb.AppendLine(indent + "{");
        var inner = indent + "    ";
        sb.AppendLine(inner + "ulong __p" + group.Order + " = " + SW + ".ReadBitUnit(" + RefS(cursor) + "s, " + group.StorageBits + ", " + EndianExpr(group) + ");");
        foreach (var member in group.Members)
        {
            var isEnum = member.Facts.IsEnum ? "true" : "false";
            sb.AppendLine(inner + "__result.@" + member.Name + " = (" + member.Facts.SelfDisplay + ")" + SW + ".DecodeBits(__p" + group.Order + ", " + member.Options.BitOffset + ", " + member.Options.BitWidth + ", typeof(" + member.Facts.CodecDisplay + "), " + isEnum + ", typeof(" + member.Facts.SelfDisplay + "), \"" + member.Name + "\");");
        }

        sb.AppendLine(indent + "}");
    }
}
