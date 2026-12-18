using StreamScribe.Stream.Generic;
using System.Globalization;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
namespace StreamScribe.Serialization;

internal sealed partial class ScribeTypePlan
{
    private static void RequireDefaultEncoding(ScribeFieldAttribute attr, string label)
    {
        if (attr.TextEncoding != ScribeTextEncoding.Utf8)
        {
            throw new ScribeSerializationException(
                $"Member '{label}' sets TextEncoding.{attr.TextEncoding}, which is only valid for string members (and string collection elements).");
        }
    }

    private static void ConfigureConverter(
        ScribeMemberPlan plan,
        MemberInfo member,
        Type memberType,
        ScribeFieldAttribute attr,
        ScribeConverterAttribute converterAttr)
    {
        var label = Display(member);
        if (attr.Format != ScribeFormat.Default ||
            attr.LengthPrefix != ScribeLengthPrefix.Default ||
            attr.FixedLength != 0 ||
            attr.CountFrom != null ||
            attr.BitOffset != 0 ||
            attr.BitWidth != 0)
        {
            throw new ScribeSerializationException(
                $"Member '{label}' uses a custom converter, which owns the member's bytes. Format/LengthPrefix/FixedLength/CountFrom/BitOffset/BitWidth are not valid here.");
        }

        if (attr.TextEncoding != ScribeTextEncoding.Utf8)
        {
            throw new ScribeSerializationException(
                $"Member '{label}' uses a custom converter, which owns text encoding. TextEncoding is not valid here.");
        }

        // Named inline converters live in the ScribeConverters registry and are
        // resolved at serialization time, so the plan stores only the name.
        if (converterAttr.ConverterName is string inlineName)
        {
            plan.Kind = ScribeMemberKind.Primitive;
            plan.CodecType = memberType;
            plan.ConverterName = inlineName;
            return;
        }

        var converterType = converterAttr.ConverterType;
        if (converterType is null || !typeof(IScribeConverter).IsAssignableFrom(converterType) ||
            converterType.IsAbstract || converterType.IsInterface)
        {
            throw new ScribeSerializationException(
                $"Member '{label}' names converter '{converterType?.FullName}', which must be a concrete type implementing IScribeConverter.");
        }

        IScribeConverter converter;
        try
        {
            converter = (IScribeConverter)Activator.CreateInstance(converterType, nonPublic: true)!;
        }
        catch (Exception ex)
        {
            throw new ScribeSerializationException(
                $"Member '{label}' converter '{converterType.FullName}' needs a parameterless constructor (it may be private).", ex);
        }

        if (converter.ValueType != memberType)
        {
            throw new ScribeSerializationException(
                $"Member '{label}' has type '{memberType.FullName}' but converter '{converterType.FullName}' handles '{converter.ValueType.FullName}'. They must match exactly.");
        }

        plan.Kind = ScribeMemberKind.Primitive;
        plan.CodecType = memberType;
        plan.Converter = converter;
    }

    private static void ValidateTrailingOptional(List<ScribeMemberPlan> members, Type type)
    {
        var seenOptional = false;
        foreach (var member in members)
        {
            if (member.IsOptional)
            {
                seenOptional = true;
                if (member.IsBitField)
                {
                    throw new ScribeSerializationException(
                        $"Member '{type.FullName}.{member.Name}' is an optional bit field, which is not supported. Optional members must be whole members.");
                }
            }
            else if (seenOptional)
            {
                throw new ScribeSerializationException(
                    $"Member '{type.FullName}.{member.Name}' is required but follows optional member '{type.FullName}.{members[members.IndexOf(member) - 1].Name}'. Optional members must be trailing.");
            }
        }
    }

    private static void ResolveCountSources(List<ScribeMemberPlan> members, Type type)
    {
        if (members.All(m => m.CountFromName == null))
        {
            return;
        }

        var indexByName = new Dictionary<string, int>(StringComparer.Ordinal);
        for (var i = 0; i < members.Count; i++)
        {
            if (indexByName.ContainsKey(members[i].Name))
            {
                throw new ScribeSerializationException(
                    $"Type '{type.FullName}' has duplicate member name '{members[i].Name}', which is ambiguous with CountFrom. Rename one member.");
            }

            indexByName[members[i].Name] = i;
        }

        for (var i = 0; i < members.Count; i++)
        {
            var member = members[i];
            if (member.CountFromName == null)
            {
                continue;
            }

            if (!indexByName.TryGetValue(member.CountFromName, out var sourceIndex))
            {
                throw new ScribeSerializationException(
                    $"Member '{type.FullName}.{member.Name}' names unknown count source '{member.CountFromName}'.");
            }

            if (members[sourceIndex].Order >= member.Order)
            {
                throw new ScribeSerializationException(
                    $"Member '{type.FullName}.{member.Name}' count source '{member.CountFromName}' must come earlier (lower Order).");
            }

            var source = members[sourceIndex];
            if (source.Kind != ScribeMemberKind.Primitive || !IsIntegralCodec(source.CodecType))
            {
                throw new ScribeSerializationException(
                    $"Member '{type.FullName}.{member.Name}' count source '{member.CountFromName}' must be an integral member (byte/sbyte/short/ushort/int/uint/long/ulong or enum).");
            }

            member.CountFromIndex = sourceIndex;
            member.CountFromCodecType = source.CodecType;
            member.CountFromIsEnum = source.IsEnum;
        }
    }

    // Parses "Member", "Member == literal" and "Member != literal" condition
    // strings. Returns false for malformed text (empty side, whitespace inside
    // a token, or more than one operator).
    private static bool TryParseWhen(string raw, out string sourceName, out int op, out string? literal)
    {
        sourceName = string.Empty;
        op = 0;
        literal = null;
        var text = raw.Trim();
        if (text.Length == 0)
        {
            return false;
        }

        var eq = text.IndexOf("==", StringComparison.Ordinal);
        var ne = text.IndexOf("!=", StringComparison.Ordinal);
        if (eq >= 0 && ne >= 0)
        {
            return false;
        }

        string name;
        if (eq >= 0 || ne >= 0)
        {
            var at = eq >= 0 ? eq : ne;
            op = eq >= 0 ? 1 : 2;
            name = text.Substring(0, at).Trim();
            var rhs = text.Substring(at + 2).Trim();
            if (rhs.Length == 0 || rhs.IndexOfAny(new[] { ' ', '\t' }) >= 0)
            {
                return false;
            }

            literal = rhs;
        }
        else
        {
            name = text;
        }

        if (name.Length == 0 || name.IndexOfAny(new[] { ' ', '\t', '.', '=', '!' }) >= 0)
        {
            return false;
        }

        sourceName = name;
        return true;
    }

    private static bool TryParseWhenInteger(string text, out long longValue, out ulong ulongValue, out bool isULong)
    {
        longValue = 0;
        ulongValue = 0;
        isULong = false;
        if (text.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
        {
            if (!ulong.TryParse(text.Substring(2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out ulongValue))
            {
                return false;
            }

            isULong = true;
            return true;
        }

        if (long.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out longValue))
        {
            return true;
        }

        if (ulong.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out ulongValue))
        {
            isULong = true;
            return true;
        }

        return false;
    }

    private static void ResolveConditionSources(List<ScribeMemberPlan> members, Type type)
    {
        var indexByName = new Dictionary<string, int>(StringComparer.Ordinal);
        for (var i = 0; i < members.Count; i++)
        {
            if (indexByName.ContainsKey(members[i].Name))
            {
                throw new ScribeSerializationException(
                    $"Type '{type.FullName}' has duplicate member name '{members[i].Name}', which is ambiguous with When/CountFrom. Rename one member.");
            }

            indexByName[members[i].Name] = i;
        }

        for (var i = 0; i < members.Count; i++)
        {
            var member = members[i];
            if (member.WhenSourceName == null)
            {
                continue;
            }

            var label = $"Member '{type.FullName}.{member.Name}'";
            if (!TryParseWhen(member.WhenSourceName, out var sourceName, out var op, out var literal))
            {
                throw new ScribeSerializationException(
                    $"{label} has malformed condition '{member.WhenSourceName}'. Use 'Member', 'Member == literal' or 'Member != literal'.");
            }

            if (!indexByName.TryGetValue(sourceName, out var sourceIndex))
            {
                throw new ScribeSerializationException(
                    $"{label} names unknown condition member '{sourceName}'. Conditions reference an earlier bool, enum or integral member.");
            }

            if (sourceIndex == i)
            {
                throw new ScribeSerializationException(
                    $"{label} cannot condition on itself.");
            }

            var source = members[sourceIndex];
            if (source.Order >= member.Order)
            {
                throw new ScribeSerializationException(
                    $"{label} condition member '{source.Name}' must come earlier (lower Order).");
            }

            var sourceIsBool = source.MemberType == typeof(bool);
            var sourceIsEnum = source.IsEnum;
            var sourceIsIntegral = !sourceIsEnum && source.Kind == ScribeMemberKind.Primitive && IsIntegralCodec(source.CodecType);
            if (!sourceIsBool && !sourceIsEnum && !sourceIsIntegral)
            {
                throw new ScribeSerializationException(
                    $"{label} condition member '{source.Name}' must be a bool, enum or integral member.");
            }

            if (source.IsOptional)
            {
                throw new ScribeSerializationException(
                    $"{label} condition member '{source.Name}' must always be present (it cannot be Optional).");
            }

            string canonical;
            member.WhenSourceKind = sourceIsBool ? 0 : 1;
            if (sourceIsBool)
            {
                member.WhenOp = op;
                if (op == 0)
                {
                    canonical = sourceName;
                }
                else
                {
                    if (!bool.TryParse(literal, out var boolLiteral))
                    {
                        throw new ScribeSerializationException(
                            $"{label} condition literal '{literal}' is not a bool literal for member '{source.Name}'.");
                    }

                    member.WhenHasLiteral = true;
                    member.WhenBoolLiteral = boolLiteral;
                    canonical = sourceName + (op == 1 ? " == " : " != ") + (boolLiteral ? "true" : "false");
                }
            }
            else
            {
                if (op == 0)
                {
                    // Bare enum/integral member: present when non-zero.
                    op = 2;
                    literal = "0";
                }

                long longLiteral = 0;
                ulong ulongLiteral = 0;
                var isULong = false;
                var parsed = false;
                if (sourceIsEnum && literal != null && Array.IndexOf(Enum.GetNames(source.MemberType), literal) >= 0)
                {
                    var enumValue = Enum.Parse(source.MemberType, literal);
                    if (source.CodecType == typeof(ulong))
                    {
                        ulongLiteral = Convert.ToUInt64(enumValue, CultureInfo.InvariantCulture);
                        isULong = true;
                    }
                    else
                    {
                        longLiteral = Convert.ToInt64(enumValue, CultureInfo.InvariantCulture);
                    }

                    parsed = true;
                }
                else if (literal != null && TryParseWhenInteger(literal, out longLiteral, out ulongLiteral, out isULong))
                {
                    parsed = true;
                }

                if (!parsed)
                {
                    throw new ScribeSerializationException(
                        $"{label} condition literal '{literal}' is not valid for member '{source.Name}'.");
                }

                member.WhenOp = op;
                member.WhenHasLiteral = true;
                member.WhenLongLiteral = longLiteral;
                member.WhenULongLiteral = ulongLiteral;
                member.WhenLiteralIsULong = isULong;
                var literalText = isULong
                    ? ulongLiteral.ToString(CultureInfo.InvariantCulture)
                    : longLiteral.ToString(CultureInfo.InvariantCulture);
                canonical = sourceName + (op == 1 ? " == " : " != ") + literalText;
            }

            if (member.IsBitField)
            {
                throw new ScribeSerializationException(
                    $"{label} is a conditional bit field, which is not supported. Conditions apply to whole members.");
            }

            if (member.IsOptional)
            {
                throw new ScribeSerializationException(
                    $"{label} combines When with Optional. Use one presence mechanism.");
            }

            member.WhenSourceIndex = sourceIndex;
            member.WhenSourceName = canonical;

            for (var k = 0; k < members.Count; k++)
            {
                if (members[k].CountFromName == member.Name)
                {
                    throw new ScribeSerializationException(
                        $"{label} is conditional, so it cannot serve as a CountFrom source for '{members[k].Name}'.");
                }
            }

            if (member.CountFromName != null)
            {
                var countSource = members[indexByName[member.CountFromName]];
                if (countSource.WhenSourceName != null)
                {
                    throw new ScribeSerializationException(
                        $"{label} count source '{countSource.Name}' is conditional and may be absent. Count sources must be unconditional.");
                }
            }
        }
    }
}
