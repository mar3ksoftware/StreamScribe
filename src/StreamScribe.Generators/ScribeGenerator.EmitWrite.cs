using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using System.Threading;
namespace StreamScribe.Generators;

public sealed partial class ScribeGenerator : IIncrementalGenerator
{
    private static void EmitWriteUnionBody(GenType model, System.Text.StringBuilder sb, string indent, System.Collections.Generic.HashSet<ISymbol> emittedTypes, bool cursor)
    {
        sb.AppendLine(indent + "switch (this)");
        sb.AppendLine(indent + "{");
        foreach (var c in model.UnionCases)
        {
            sb.AppendLine(indent + "    case " + c.CaseDisplay + " c" + c.Tag + ":");
            sb.AppendLine(indent + "        " + SW + ".WriteUInt32(" + RefS(cursor) + "s, " + c.Tag + "u, " + UnionEndian + ", " + VarUInt32Format + ", \"" + model.Name + "\");");
            sb.AppendLine(indent + "        " + (IsEmitted(emittedTypes, c.CaseSymbol) ? "c" + c.Tag + (cursor ? ".ScribeWriteToSpan(ref s);" : ".ScribeWriteTo(s);") : SS + ".Serialize(c" + c.Tag + ", " + RefS(cursor) + "s);"));
            sb.AppendLine(indent + "        break;");
        }

        sb.AppendLine(indent + "    default:");
        sb.AppendLine(indent + "        throw new " + SX + "(\"Cannot serialize '\" + this.GetType().FullName + \"' as union '" + model.FullDisplay + "': no [ScribeUnionCase] matches this runtime type.\");");
        sb.AppendLine(indent + "}");
    }

    private static void EmitReadUnionBody(GenType model, System.Text.StringBuilder sb, string indent, System.Collections.Generic.HashSet<ISymbol> emittedTypes, bool cursor)
    {
        sb.AppendLine(indent + "var tag = " + SW + ".ReadUInt32(" + RefS(cursor) + "s, " + UnionEndian + ", " + VarUInt32Format + ");");
        sb.AppendLine(indent + "switch (tag)");
        sb.AppendLine(indent + "{");
        foreach (var c in model.UnionCases)
        {
            sb.AppendLine(indent + "    case " + c.Tag + "u:");
            sb.AppendLine(indent + "        return " + (IsEmitted(emittedTypes, c.CaseSymbol) ? c.CaseDisplay + (cursor ? ".ScribeReadFromSpan(ref s, options);" : ".ScribeReadFrom(s, options);") : SS + ".Deserialize<" + c.CaseDisplay + ">(" + RefS(cursor) + "s, options);"));
        }

        sb.AppendLine(indent + "    default:");
        sb.AppendLine(indent + "        throw new " + SX + "(\"Unknown union tag '\" + tag + \"' for '" + model.FullDisplay + "'. The peer speaks a newer protocol version.\");");
        sb.AppendLine(indent + "}");
    }

    private static void EmitWriteBody(GenType model, System.Text.StringBuilder sb, string indent, System.Collections.Generic.HashSet<ISymbol> emittedTypes, bool cursor)
    {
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
                EmitWriteBitGroup(group, sb, indent, cursor);
                while (index < model.Members.Count && model.Members[index].Options.Order == member.Options.Order)
                {
                    index++;
                }
            }
            else
            {
                EmitWriteMember(member, index, sb, indent, emittedTypes, cursor);
                index++;
            }
        }
    }

    private static void EmitWriteMember(GenMember member, int index, System.Text.StringBuilder sb, string indent, System.Collections.Generic.HashSet<ISymbol> emittedTypes, bool cursor)
    {
        if (member.When is not null)
        {
            sb.AppendLine(indent + "if (" + WhenConditionExpr(member, "this") + ")");
            sb.AppendLine(indent + "{");
            EmitWriteMemberCore(member, index, sb, indent + "    ", emittedTypes, cursor);
            sb.AppendLine(indent + "}");
            return;
        }

        EmitWriteMemberCore(member, index, sb, indent, emittedTypes, cursor);
    }

    private static void EmitWriteMemberCore(GenMember member, int index, System.Text.StringBuilder sb, string indent, System.Collections.Generic.HashSet<ISymbol> emittedTypes, bool cursor)
    {
        var v = "this.@" + member.Name;
        if (member.ConverterDisplay is not null)
        {
            sb.AppendLine(indent + SW + ".WriteConverted(" + RefS(cursor) + "s, " + v + ", " + EndianExpr(member) + ", typeof(" + member.ConverterDisplay + "), typeof(" + member.Facts.SelfDisplay + "), \"" + member.Name + "\");");
        }
        else if (member.ConverterName is not null)
        {
            sb.AppendLine(indent + SW + ".WriteConvertedNamed(" + RefS(cursor) + "s, " + v + ", " + EndianExpr(member) + ", \"" + EscapeLiteral(member.ConverterName) + "\", typeof(" + member.Facts.SelfDisplay + "), \"" + member.Name + "\", " + FieldAttributeExpr(member.Options) + ");");
        }
        else
        {
            switch (member.Facts.Kind)
            {
                case ScribeKind.Primitive:
                    sb.AppendLine(indent + WritePrimitiveExpr(member, v, "s", cursor) + ";");
                    break;
                case ScribeKind.String:
                    sb.AppendLine(indent + SW + ".WriteString(" + RefS(cursor) + "s, " + v + ", " + EndianExpr(member) + ", " + PrefixExpr(member) + ", " + member.Options.FixedLength + ", " + EncodingExpr(member) + ", " + WriteCountExpr(member, "this") + ", \"" + member.Name + "\");");
                    break;
                case ScribeKind.Bytes:
                    sb.AppendLine(indent + SW + ".WriteBytes(" + RefS(cursor) + "s, " + v + ", " + EndianExpr(member) + ", " + PrefixExpr(member) + ", " + member.Options.FixedLength + ", " + WriteCountExpr(member, "this") + ", \"" + member.Name + "\");");
                    break;
                case ScribeKind.Array:
                case ScribeKind.List:
                    EmitWriteCollection(member, index, sb, indent, emittedTypes, cursor);
                    break;
                case ScribeKind.Nested:
                    if (!member.MemberIsValueType)
                    {
                        sb.AppendLine(indent + "if (" + v + " is null) throw new " + SX + "(\"Member '" + member.Name + "' is null. Nested [ScribeSerializable] members must be non-null when serializing.\");");
                    }

                    if (IsEmitted(emittedTypes, member.Facts.SelfSymbol))
                    {
                        sb.AppendLine(indent + v + (cursor ? ".ScribeWriteToSpan(ref s);" : ".ScribeWriteTo(s);"));
                    }
                    else
                    {
                        sb.AppendLine(indent + SS + ".Serialize(" + v + ", " + RefS(cursor) + "s);");
                    }
                    break;
            }
        }

        if (member.Options.PadAfter > 0)
        {
            sb.AppendLine(indent + SE + ".WritePadding(" + RefS(cursor) + "s, " + member.Options.PadAfter + ");");
        }
    }

    private static string WriteCountExpr(GenMember member, string receiver)
    {
        if (member.CountFrom is null)
        {
            return "-1";
        }

        return SW + ".ToCount(" + receiver + ".@" + member.CountFrom + ", \"" + member.Name + "\")";
    }

    private static string WritePrimitiveExpr(GenMember member, string value, string stream, bool cursor)
    {
        var e = EndianExpr(member);
        var f = FormatExpr(member);
        var label = "\"" + member.Name + "\"";
        if (member.Facts.IsEnum)
        {
            var cast = "(" + member.Facts.CodecDisplay + ")" + value;
            switch (member.CodecSymbol?.SpecialType)
            {
                case SpecialType.System_Byte: return stream + ".WriteUInt8(" + cast + ")";
                case SpecialType.System_SByte: return stream + ".WriteInt8(" + cast + ")";
                case SpecialType.System_Int16: return SE + ".WriteInt16(" + RefS(cursor) + stream + ", " + cast + ", " + e + ")";
                case SpecialType.System_UInt16: return SE + ".WriteUInt16(" + RefS(cursor) + stream + ", " + cast + ", " + e + ")";
                case SpecialType.System_Int32: return SW + ".WriteInt32(" + RefS(cursor) + stream + ", " + cast + ", " + e + ", " + f + ", " + label + ")";
                case SpecialType.System_UInt32: return SW + ".WriteUInt32(" + RefS(cursor) + stream + ", " + cast + ", " + e + ", " + f + ", " + label + ")";
                case SpecialType.System_Int64: return SW + ".WriteInt64(" + RefS(cursor) + stream + ", " + cast + ", " + e + ", " + f + ", " + label + ")";
                default: return SW + ".WriteUInt64(" + RefS(cursor) + stream + ", " + cast + ", " + e + ", " + f + ", " + label + ")";
            }
        }

        switch (member.PrimitiveId)
        {
            case "bool": return SE + ".WriteBoolean(" + RefS(cursor) + stream + ", " + value + ")";
            case "char": return SE + ".WriteUInt16(" + RefS(cursor) + stream + ", " + value + ", " + e + ")";
            case "sbyte": return stream + ".WriteInt8(" + value + ")";
            case "byte": return stream + ".WriteUInt8(" + value + ")";
            case "short": return SE + ".WriteInt16(" + RefS(cursor) + stream + ", " + value + ", " + e + ")";
            case "ushort": return SE + ".WriteUInt16(" + RefS(cursor) + stream + ", " + value + ", " + e + ")";
            case "int": return SW + ".WriteInt32(" + RefS(cursor) + stream + ", " + value + ", " + e + ", " + f + ", " + label + ")";
            case "uint": return SW + ".WriteUInt32(" + RefS(cursor) + stream + ", " + value + ", " + e + ", " + f + ", " + label + ")";
            case "long": return SW + ".WriteInt64(" + RefS(cursor) + stream + ", " + value + ", " + e + ", " + f + ", " + label + ")";
            case "ulong": return SW + ".WriteUInt64(" + RefS(cursor) + stream + ", " + value + ", " + e + ", " + f + ", " + label + ")";
            case "float": return SE + ".WriteSingle(" + RefS(cursor) + stream + ", " + value + ", " + e + ")";
            case "double": return SE + ".WriteDouble(" + RefS(cursor) + stream + ", " + value + ", " + e + ")";
            case "half": return SE + ".WriteHalf(" + RefS(cursor) + stream + ", " + value + ", " + e + ")";
            case "guid": return SE + ".WriteGuid(" + RefS(cursor) + stream + ", " + value + ")";
            case "datetime": return SE + ".WriteDateTimeUtc(" + RefS(cursor) + stream + ", " + value + ", " + e + ")";
            case "timespan": return SE + ".WriteInt64(" + RefS(cursor) + stream + ", " + value + ".Ticks, " + e + ")";
            case "datetimeoffset": return SW + ".WriteDateTimeOffset(" + RefS(cursor) + stream + ", " + value + ", " + e + ")";
            default: return SW + ".WriteDecimal(" + RefS(cursor) + stream + ", " + value + ", " + e + ")";
        }
    }

    // Bulk element method names on ScribeWire (Default-format fixed-size
    // primitive elements), or null when the per-element loop must be used.
    private static string? BulkArrayMethod(GenMember member, TypeFacts element, bool read)
    {
        if (element.Kind != ScribeKind.Primitive || element.IsEnum || member.Options.Format != 0)
        {
            return null;
        }

        var prefix = read ? "Read" : "Write";
        switch (member.ElementPrimitiveId)
        {
            case "int": return prefix + "Int32Array";
            case "uint": return prefix + "UInt32Array";
            case "long": return prefix + "Int64Array";
            case "ulong": return prefix + "UInt64Array";
            case "short": return prefix + "Int16Array";
            case "ushort": return prefix + "UInt16Array";
            case "float": return prefix + "SingleArray";
            case "double": return prefix + "DoubleArray";
            case "bool": return prefix + "BooleanArray";
            case "sbyte": return prefix + "SByteArray";
            case "byte": return read ? "ReadByteElements" : "WriteByteElements";
            default: return null;
        }
    }

    private static void EmitWriteCollection(GenMember member, int index, System.Text.StringBuilder sb, string indent, System.Collections.Generic.HashSet<ISymbol> emittedTypes, bool cursor)
    {
        var isArray = member.Facts.Kind == ScribeKind.Array;
        var element = member.Facts.Element;
        if (element is null)
        {
            return;
        }

        var itemType = element.SelfDisplay;
        sb.AppendLine(indent + "{");
        var inner = indent + "    ";
        sb.AppendLine(inner + "var __m" + index + " = this.@" + member.Name + ";");
        if (isArray)
        {
            sb.AppendLine(inner + "if (__m" + index + " is null) __m" + index + " = global::System.Array.Empty<" + itemType + ">();");
        }
        else
        {
            sb.AppendLine(inner + "if (__m" + index + " is null) __m" + index + " = new global::System.Collections.Generic.List<" + itemType + ">();");
        }

        var len = "__m" + index + (isArray ? ".Length" : ".Count");
        if (member.Options.FixedLength > 0)
        {
            sb.AppendLine(inner + "if (" + len + " != " + member.Options.FixedLength + ") throw new " + SX + "(\"Member '" + member.Name + "' expects exactly " + member.Options.FixedLength + " elements but has \" + " + len + " + \".\");");
        }
        else if (member.CountFrom is not null)
        {
            sb.AppendLine(inner + "int __c" + index + " = " + SW + ".ToCount(this.@" + member.CountFrom + ", \"" + member.Name + "\");");
            sb.AppendLine(inner + "if (" + len + " != __c" + index + ") throw new " + SX + "(\"Member '" + member.Name + "' has \" + " + len + " + \" elements but count source '" + member.CountFrom + "' declares \" + __c" + index + " + \".\");");
        }
        else
        {
            sb.AppendLine(inner + SW + ".WriteCountPrefix(" + RefS(cursor) + "s, " + len + ", " + PrefixExpr(member) + ", " + EndianExpr(member) + ", \"" + member.Name + "\");");
        }

        var bulkWriteMethod = BulkArrayMethod(member, element, read: false);
        if (bulkWriteMethod is not null)
        {
            var spanExpr = isArray
                ? "__m" + index
                : "global::System.Runtime.InteropServices.CollectionsMarshal.AsSpan(__m" + index + ")";
            var endianArg = bulkWriteMethod == "WriteBooleanArray" || bulkWriteMethod == "WriteSByteArray" || bulkWriteMethod == "WriteByteElements"
                ? string.Empty
                : ", " + EndianExpr(member);
            sb.AppendLine(inner + SW + "." + bulkWriteMethod + "(" + RefS(cursor) + "s, " + spanExpr + endianArg + ");");
        }
        else
        {
            sb.AppendLine(inner + "foreach (var __e" + index + " in __m" + index + ")");
            sb.AppendLine(inner + "{");
            var body = inner + "    ";
            if (element.Kind == ScribeKind.String)
            {
                sb.AppendLine(body + SW + ".WriteStringElement(" + RefS(cursor) + "s, __e" + index + ", " + EndianExpr(member) + ", " + PrefixExpr(member) + ", " + EncodingExpr(member) + ", \"" + member.Name + "\");");
            }
            else if (element.Kind == ScribeKind.Nested)
            {
                if (!member.ElementIsValueType)
                {
                    sb.AppendLine(body + "if (__e" + index + " is null) throw new " + SX + "(\"Member '" + member.Name + "' contains a null element. Nested elements must be non-null when serializing.\");");
                }

                if (IsEmitted(emittedTypes, element.SelfSymbol))
                {
                    sb.AppendLine(body + "__e" + index + (cursor ? ".ScribeWriteToSpan(ref s);" : ".ScribeWriteTo(s);"));
                }
                else
                {
                    sb.AppendLine(body + SS + ".Serialize(__e" + index + ", " + RefS(cursor) + "s);");
                }
            }
            else
            {
                sb.AppendLine(body + WriteElementPrimitiveExpr(member, element, "__e" + index, "s", cursor) + ";");
            }

            sb.AppendLine(inner + "}");
        }

        sb.AppendLine(indent + "}");
    }

    private static string WriteElementPrimitiveExpr(GenMember member, TypeFacts element, string value, string stream, bool cursor)
    {
        var e = EndianExpr(member);
        var f = FormatExpr(member);
        var label = "\"" + member.Name + "\"";
        var primitiveId = member.ElementPrimitiveId;
        if (element.IsEnum)
        {
            var cast = "(" + element.CodecDisplay + ")" + value;
            switch (PrimitiveIdFromDisplay(element.CodecDisplay, false))
            {
                case "int": return SW + ".WriteInt32(" + RefS(cursor) + stream + ", " + cast + ", " + e + ", " + f + ", " + label + ")";
                case "uint": return SW + ".WriteUInt32(" + RefS(cursor) + stream + ", " + cast + ", " + e + ", " + f + ", " + label + ")";
                case "long": return SW + ".WriteInt64(" + RefS(cursor) + stream + ", " + cast + ", " + e + ", " + f + ", " + label + ")";
                case "ulong": return SW + ".WriteUInt64(" + RefS(cursor) + stream + ", " + cast + ", " + e + ", " + f + ", " + label + ")";
                case "short": return SE + ".WriteInt16(" + RefS(cursor) + stream + ", " + cast + ", " + e + ")";
                case "ushort": return SE + ".WriteUInt16(" + RefS(cursor) + stream + ", " + cast + ", " + e + ")";
                case "sbyte": return stream + ".WriteInt8(" + cast + ")";
                default: return stream + ".WriteUInt8(" + cast + ")";
            }
        }

        switch (primitiveId)
        {
            case "bool": return SE + ".WriteBoolean(" + RefS(cursor) + stream + ", " + value + ")";
            case "char": return SE + ".WriteUInt16(" + RefS(cursor) + stream + ", " + value + ", " + e + ")";
            case "sbyte": return stream + ".WriteInt8(" + value + ")";
            case "byte": return stream + ".WriteUInt8(" + value + ")";
            case "short": return SE + ".WriteInt16(" + RefS(cursor) + stream + ", " + value + ", " + e + ")";
            case "ushort": return SE + ".WriteUInt16(" + RefS(cursor) + stream + ", " + value + ", " + e + ")";
            case "int": return SW + ".WriteInt32(" + RefS(cursor) + stream + ", " + value + ", " + e + ", " + f + ", " + label + ")";
            case "uint": return SW + ".WriteUInt32(" + RefS(cursor) + stream + ", " + value + ", " + e + ", " + f + ", " + label + ")";
            case "long": return SW + ".WriteInt64(" + RefS(cursor) + stream + ", " + value + ", " + e + ", " + f + ", " + label + ")";
            case "ulong": return SW + ".WriteUInt64(" + RefS(cursor) + stream + ", " + value + ", " + e + ", " + f + ", " + label + ")";
            case "float": return SE + ".WriteSingle(" + RefS(cursor) + stream + ", " + value + ", " + e + ")";
            case "double": return SE + ".WriteDouble(" + RefS(cursor) + stream + ", " + value + ", " + e + ")";
            case "half": return SE + ".WriteHalf(" + RefS(cursor) + stream + ", " + value + ", " + e + ")";
            case "guid": return SE + ".WriteGuid(" + RefS(cursor) + stream + ", " + value + ")";
            case "datetime": return SE + ".WriteDateTimeUtc(" + RefS(cursor) + stream + ", " + value + ", " + e + ")";
            case "timespan": return SE + ".WriteInt64(" + RefS(cursor) + stream + ", " + value + ".Ticks, " + e + ")";
            case "datetimeoffset": return SW + ".WriteDateTimeOffset(" + RefS(cursor) + stream + ", " + value + ", " + e + ")";
            default: return SW + ".WriteDecimal(" + RefS(cursor) + stream + ", " + value + ", " + e + ")";
        }
    }

    private static void EmitWriteBitGroup(GenBitGroup group, System.Text.StringBuilder sb, string indent, bool cursor)
    {
        sb.AppendLine(indent + "{");
        var inner = indent + "    ";
        sb.AppendLine(inner + "ulong __g" + group.Order + " = 0UL;");
        foreach (var member in group.Members)
        {
            var isEnum = member.Facts.IsEnum ? "true" : "false";
            sb.AppendLine(inner + "__g" + group.Order + " |= " + SW + ".EncodeBits(this.@" + member.Name + ", typeof(" + member.Facts.CodecDisplay + "), " + isEnum + ", " + member.Options.BitWidth + ", \"" + member.Name + "\") << " + member.Options.BitOffset + ";");
        }

        sb.AppendLine(inner + SW + ".WriteBitUnit(" + RefS(cursor) + "s, __g" + group.Order + ", " + group.StorageBits + ", " + EndianExpr(group) + ");");
        sb.AppendLine(indent + "}");
    }
}
