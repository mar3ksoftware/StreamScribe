using System.Globalization;
using System.Text;
using StreamScribe.Stream;
using StreamScribe.Stream.Generic;
namespace StreamScribe.Serialization;

public static partial class ScribeDebug
{
    private sealed class InspectWalk
    {
        internal readonly IReadContext Stream;
        internal readonly IStreamContext Cursor;
        internal readonly ReadOnlyMemory<byte> Data;
        internal readonly ScribeSerializerOptions Options;
        internal readonly StringBuilder Output = new();
        internal readonly List<ScribeInspectEntry> Entries = new();
        internal int Lines;
        internal bool Capped;

        internal InspectWalk(IReadContext stream, IStreamContext cursor, ReadOnlyMemory<byte> data, ScribeSerializerOptions options)
        {
            Stream = stream;
            Cursor = cursor;
            Data = data;
            Options = options;
        }

        internal void Plan(ScribeTypePlan plan, string path, int depth)
        {
            if (depth > Options.MaxDepth)
            {
                throw new ScribeSerializationException(
                    $"Maximum deserialization depth {Options.MaxDepth} exceeded at '{path}'. The data is nested deeper than allowed.");
            }

            if (plan.IsUnion)
            {
                Union(plan, path, depth);
                return;
            }

            var values = new object?[plan.Members.Length];
            for (var i = 0; i < plan.Members.Length; i++)
            {
                var member = plan.Members[i];
                if (member.IsBitField)
                {
                    var group = plan.BitGroups[member.Order];
                    var start = Cursor.Position;
                    var packed = ScribeWire.ReadBitUnit(Stream, group.StorageBits, group.Endian);
                    var end = Cursor.Position;
                    for (var k = 0; k < group.Members.Length; k++)
                    {
                        var field = group.Members[k];
                        var fieldValue = ScribeWire.DecodeBits(packed, field.BitOffset, field.BitWidth, field.CodecType, field.IsEnum, field.MemberType, field.Name);
                        values[i + k] = fieldValue;
                        Line(start, end, path + "." + field.Name, $"bits {field.BitOffset}+{field.BitWidth} of {group.StorageBits} ({group.Endian})", Preview(fieldValue));
                    }

                    while (i + 1 < plan.Members.Length && plan.Members[i + 1].Order == member.Order)
                    {
                        i++;
                    }

                    continue;
                }

                if (member.IsOptional && Cursor.Remaining == 0)
                {
                    Marker(path + "." + member.Name, "absent: end of input");
                    break;
                }

                if (member.WhenSourceIndex >= 0 && !member.EvaluateWhen(values[member.WhenSourceIndex]))
                {
                    var whenText = member.WhenOp == 0
                        ? "absent: When '" + member.WhenSourceName + "' was not true"
                        : "absent: condition '" + member.WhenSourceName + "' was not satisfied";
                    Marker(path + "." + member.Name, whenText);
                    continue;
                }

                values[i] = Member(member, path, values, depth);
                if (member.PadAfter > 0)
                {
                    var padStart = Cursor.Position;
                    Stream.SkipBytes(member.PadAfter);
                    Line(padStart, Cursor.Position, path + "." + member.Name, $"pad {member.PadAfter}", null);
                }
            }
        }

        internal void Union(ScribeTypePlan plan, string path, int depth)
        {
            var start = Cursor.Position;
            var tag = (int)Stream.ReadVarUInt32();
            var end = Cursor.Position;
            foreach (var c in plan.UnionCases)
            {
                if (c.Tag != tag)
                {
                    continue;
                }

                Line(start, end, path, "union tag", tag + " (" + (c.CaseType.FullName ?? c.CaseType.Name) + ")");
                Plan(c.CasePlan, path, depth + 1);
                return;
            }

            throw new ScribeSerializationException(
                $"Unknown union tag {tag} for '{plan.Type.FullName}'. The peer speaks a newer protocol version; update this end.");
        }

        internal object? Member(ScribeMemberPlan member, string path, object?[] values, int depth)
        {
            var at = path + "." + member.Name;
            if (member.ConverterName != null)
            {
                var namedStart = Cursor.Position;
                var named = ScribeConverters.Resolve(member.ConverterName, member.MemberType, member.Name).Read(Stream, member.Attr!, member.Endian);
                Line(namedStart, Cursor.Position, at, "inline converter '" + member.ConverterName + "'", Preview(named));
                return named;
            }

            if (member.Converter != null)
            {
                var converterStart = Cursor.Position;
                var converted = member.Converter.Read(Stream, member.Attr!, member.Endian);
                var converterEnd = Cursor.Position;
                Line(converterStart, converterEnd, at, "converter " + member.Converter.GetType().FullName, Preview(converted));
                return converted;
            }

            switch (member.Kind)
            {
                case ScribeMemberKind.Primitive:
                {
                    var start = Cursor.Position;
                    var value = ScribeSerializer.ReadPrimitiveValue(Stream, member.CodecType, member.IsEnum, member.MemberType, member.Endian, member.Format);
                    Line(start, Cursor.Position, at, DescribePrimitive(member), Preview(value));
                    return value;
                }

                case ScribeMemberKind.String:
                {
                    var start = Cursor.Position;
                    var count = member.CountFromIndex >= 0 ? ScribeWire.ToCount(values[member.CountFromIndex], member.Name) : -1;
                    var value = ScribeWire.ReadString(Stream, member.Endian, member.Prefix, member.FixedLength, member.TextEncoding, Options, count, member.Name);
                    Line(start, Cursor.Position, at, $"string ({member.TextEncoding}, {DescribeFraming(member)})", Preview(value));
                    return value;
                }

                case ScribeMemberKind.Bytes:
                {
                    var start = Cursor.Position;
                    var count = member.CountFromIndex >= 0 ? ScribeWire.ToCount(values[member.CountFromIndex], member.Name) : -1;
                    var value = ScribeWire.ReadBytes(Stream, member.Endian, member.Prefix, member.FixedLength, Options, count, member.Name);
                    Line(start, Cursor.Position, at, $"bytes ({DescribeFraming(member)})", Preview(value));
                    return value;
                }

                case ScribeMemberKind.Array:
                case ScribeMemberKind.List:
                {
                    if (depth + 1 > Options.MaxDepth)
                    {
                        throw new ScribeSerializationException(
                            $"Maximum deserialization depth {Options.MaxDepth} exceeded at '{at}'. The data is nested deeper than allowed.");
                    }

                    var countStart = Cursor.Position;
                    int count;
                    if (member.FixedLength > 0)
                    {
                        count = member.FixedLength;
                    }
                    else if (member.CountFromIndex >= 0)
                    {
                        count = ScribeWire.ToCount(values[member.CountFromIndex], member.Name);
                        ScribeWire.CheckLengthLimit(count, Options, member.Name);
                    }
                    else
                    {
                        count = ScribeWire.ReadCountPrefix(Stream, member.Prefix, member.Endian, Options, member.Name);
                    }

                    var kind = member.Kind == ScribeMemberKind.Array ? "array" : "list";
                    Line(countStart, Cursor.Position, at, $"{kind} of {DescribeElement(member)} [{count}]", null);
                    for (var n = 0; n < count; n++)
                    {
                        Element(member, at + "[" + n + "]", depth + 1);
                    }

                    return null;
                }

                default:
                {
                    Line(Cursor.Position, Cursor.Position, at, "nested " + (member.NestedPlan!.Type.FullName ?? member.NestedPlan.Type.Name), null);
                    Plan(member.NestedPlan, at, depth + 1);
                    return null;
                }
            }
        }

        internal void Element(ScribeMemberPlan member, string path, int depth)
        {
            if (member.ElementNestedPlan != null)
            {
                Line(Cursor.Position, Cursor.Position, path, "nested " + (member.ElementNestedPlan.Type.FullName ?? member.ElementNestedPlan.Type.Name), null);
                Plan(member.ElementNestedPlan, path, depth);
                return;
            }

            if (member.ElementType == typeof(string))
            {
                var start = Cursor.Position;
                var text = ScribeWire.ReadStringElement(Stream, member.Endian, member.Prefix, member.TextEncoding, Options, member.Name);
                Line(start, Cursor.Position, path, "string element", Preview(text));
                return;
            }

            var elementStart = Cursor.Position;
            var value = ScribeSerializer.ReadPrimitiveValue(Stream, member.ElementCodecType, member.ElementIsEnum, member.ElementType, member.Endian, member.Format);
            var format = member.Format != ScribeFormat.Default ? ", " + member.Format : string.Empty;
            var description = DescribeElement(member) + " (" + member.Endian + format + ")";
            Line(elementStart, Cursor.Position, path, description, Preview(value));
        }

        internal void Line(int start, int end, string path, string description, string? preview)
        {
            if (Capped)
            {
                return;
            }

            if (Lines >= MaxInspectLines)
            {
                Capped = true;
                Output.AppendLine("<... truncated: too many entries>");
                Entries.Add(new ScribeInspectEntry { Offset = -1, EndOffset = -1, Path = string.Empty, Description = "truncated: too many entries", Preview = null, IsMarker = true });
                return;
            }

            Lines++;
            Entries.Add(new ScribeInspectEntry { Offset = start, EndOffset = end, Path = path, Description = description, Preview = preview, IsMarker = false });
            Output.Append(start.ToString("x4")).Append("..").Append(end.ToString("x4")).Append("  ").Append(path).Append(" : ").Append(description);
            if (preview is not null)
            {
                Output.Append(" = ").Append(preview);
            }

            var hex = HexSpan(start, end);
            if (hex.Length > 0)
            {
                Output.Append("  | ").Append(hex);
            }

            Output.AppendLine();
        }

        internal void Marker(string path, string note)
        {
            if (Capped)
            {
                return;
            }

            if (Lines >= MaxInspectLines)
            {
                Capped = true;
                Output.AppendLine("<... truncated: too many entries>");
                Entries.Add(new ScribeInspectEntry { Offset = -1, EndOffset = -1, Path = string.Empty, Description = "truncated: too many entries", Preview = null, IsMarker = true });
                return;
            }

            Lines++;
            Entries.Add(new ScribeInspectEntry { Offset = -1, EndOffset = -1, Path = path, Description = note, Preview = null, IsMarker = true });
            Output.Append("----..----  ").Append(path).Append(" : <").Append(note).AppendLine(">");
        }

        internal string HexSpan(int start, int end)
        {
            var from = Math.Min(start, Data.Length);
            var to = Math.Min(end, Data.Length);
            if (to <= from)
            {
                return string.Empty;
            }

            var slice = Data.Span.Slice(from, to - from);
            if (slice.Length > MaxInspectHexBytes)
            {
#if STREAMSCRIBE_NETSTANDARD21
                return ScribeHex.ToHexString(slice.Slice(0, MaxInspectHexBytes)).ToLowerInvariant() + "…";
#else
                return Convert.ToHexString(slice.Slice(0, MaxInspectHexBytes)).ToLowerInvariant() + "…";
#endif
            }

#if STREAMSCRIBE_NETSTANDARD21
            return ScribeHex.ToHexString(slice).ToLowerInvariant();
#else
            return Convert.ToHexString(slice).ToLowerInvariant();
#endif
        }
    }

    private static string DescribePrimitive(ScribeMemberPlan member)
    {
        var codec = member.IsEnum
            ? "enum " + member.MemberType.Name + " as " + member.CodecType.Name
            : member.CodecType.Name;
        var format = member.Format != ScribeFormat.Default ? ", " + member.Format : string.Empty;
        return codec + " (" + member.Endian + format + ")";
    }

    private static string DescribeFraming(ScribeMemberPlan member)
    {
        if (member.FixedLength > 0)
        {
            return "fixed " + member.FixedLength;
        }

        if (member.CountFromName is not null)
        {
            return "count from " + member.CountFromName;
        }

        return "prefix " + member.Prefix;
    }

    private static string DescribeElement(ScribeMemberPlan member)
    {
        if (member.ElementNestedPlan != null)
        {
            return member.ElementNestedPlan.Type.FullName ?? member.ElementNestedPlan.Type.Name;
        }

        if (member.ElementType == typeof(string))
        {
            return "string";
        }

        return member.ElementIsEnum
            ? "enum " + member.ElementType.Name + " as " + member.ElementCodecType.Name
            : member.ElementCodecType.Name;
    }

    private static string Preview(object? value)
    {
        switch (value)
        {
            case null:
                return "null";
            case string text:
                return "\"" + TruncatePreview(text.Replace("\\", "\\\\").Replace("\"", "\\\"")) + "\"";
            case byte[] bytes:
                return "byte[" + bytes.Length + "] " + HexPreview(bytes);
            case IFormattable formattable:
                return TruncatePreview(formattable.ToString(null, CultureInfo.InvariantCulture) ?? "?");
            default:
                return TruncatePreview(value.ToString() ?? "?");
        }
    }

    private static string TruncatePreview(string text)
    {
        if (text.Length > MaxInspectPreviewChars)
        {
            return text.Substring(0, MaxInspectPreviewChars) + "…";
        }

        return text;
    }

    private static string HexPreview(byte[] bytes)
    {
        if (bytes.Length == 0)
        {
            return "<empty>";
        }

        var shown = bytes.Length > 8 ? bytes.AsSpan(0, 8) : bytes.AsSpan();
#if STREAMSCRIBE_NETSTANDARD21
        var hex = ScribeHex.ToHexString(shown).ToLowerInvariant();
#else
        var hex = Convert.ToHexString(shown).ToLowerInvariant();
#endif
        return bytes.Length > 8 ? hex + "…" : hex;
    }
}
