using StreamScribe.Stream.Generic;

using System.Reflection;
using System.Runtime.CompilerServices;

namespace StreamScribe.Serialization;

// One case of a polymorphic union: discriminator tag plus the case's own plan.
internal sealed class ScribeUnionCasePlan
{
    internal int Tag;
    internal Type CaseType = typeof(object);
    internal ScribeTypePlan CasePlan = null!;
}

// How a member is encoded on the wire.
internal enum ScribeMemberKind
{
    Primitive,
    String,
    Bytes,
    Array,
    List,
    Nested,
}

// One validated [ScribeField] member: how to get/set it and how to encode it.
internal sealed class ScribeMemberPlan
{
    internal int Order;
    internal string Name = string.Empty;
    internal FieldInfo? Field;
    internal PropertyInfo? Property;
    internal Type MemberType = typeof(object);
    internal Type CodecType = typeof(object);
    internal bool IsEnum;
    internal ScribeMemberKind Kind;
    internal Type ElementType = typeof(object);
    internal Type ElementCodecType = typeof(object);
    internal bool ElementIsEnum;
    internal ScribeTypePlan? NestedPlan;
    internal ScribeTypePlan? ElementNestedPlan;
    internal Endian Endian;
    internal ScribeFormat Format;
    // Resolved never-Default framing: None or a concrete prefix.
    internal ScribeLengthPrefix Prefix = ScribeLengthPrefix.VarUInt32;
    internal int FixedLength;
    internal bool IsBitField;
    internal int BitOffset;
    internal int BitWidth;
    internal string? WhenSourceName;
    internal int WhenSourceIndex = -1;
    internal string? CountFromName;
    internal int CountFromIndex = -1;
    internal Type CountFromCodecType = typeof(int);
    internal bool CountFromIsEnum;
    internal bool IsOptional;
    internal int PadAfter;
    internal ScribeTextEncoding TextEncoding = ScribeTextEncoding.Utf8;
    internal ScribeFieldAttribute? Attr;
    internal IScribeConverter? Converter;
    internal string? ConverterName;

    internal object? GetValue(object container)
    {
        return Field != null ? Field.GetValue(container) : Property!.GetValue(container);
    }

    internal void SetValue(object container, object? value)
    {
        if (Field != null)
        {
            Field.SetValue(container, value);
        }
        else
        {
            Property!.SetValue(container, value);
        }
    }
}

// Validated, ordered member list for one [ScribeSerializable] type.
// Members sharing one Order value that are packed into a single storage unit.
internal sealed class ScribeBitGroupPlan
{
    internal int Order;
    internal int StorageBits;
    internal Endian Endian;
    internal ScribeMemberPlan[] Members = Array.Empty<ScribeMemberPlan>();
}

internal sealed class ScribeTypePlan
{
    internal Type Type = typeof(object);
    internal ScribeMemberPlan[] Members = Array.Empty<ScribeMemberPlan>();
    internal Dictionary<int, ScribeBitGroupPlan> BitGroups = new();
    internal bool IsUnion;
    internal ScribeUnionCasePlan[] UnionCases = Array.Empty<ScribeUnionCasePlan>();

    private static readonly HashSet<Type> PrimitiveCodecs = new()
    {
        typeof(byte), typeof(sbyte), typeof(short), typeof(ushort),
        typeof(int), typeof(uint), typeof(long), typeof(ulong),
        typeof(float), typeof(double), typeof(Half),
        typeof(bool), typeof(char), typeof(Guid), typeof(DateTime),
        typeof(TimeSpan), typeof(DateTimeOffset), typeof(decimal),
    };

    internal static ScribeTypePlan Build(Type type, HashSet<Type> stack)
    {
        var classAttr = type.GetCustomAttribute<ScribeSerializableAttribute>(inherit: true);
        if (classAttr is null)
        {
            throw new ScribeSerializationException(
                $"Type '{type.FullName}' is not marked with [ScribeSerializable].");
        }

        if (Nullable.GetUnderlyingType(type) != null)
        {
            throw new ScribeSerializationException(
                $"Type '{type.FullName}' is a nullable value type, which is not supported. Use the underlying type instead.");
        }

        var unionCases = ReadUnionCaseAttributes(type);
        if (unionCases.Count == 0 && (type.IsInterface || type.IsAbstract))
        {
            throw new ScribeSerializationException(
                $"Type '{type.FullName}' must be a concrete class or struct.");
        }

        if (!stack.Add(type))
        {
            throw new ScribeSerializationException(
                $"Recursive type '{type.FullName}' is not supported. Break the cycle with an explicit id/lookup instead of nesting.");
        }

        try
        {
            var members = new List<ScribeMemberPlan>();
            for (var t = type; t != null && t != typeof(object); t = t.BaseType)
            {
                const BindingFlags flags =
                    BindingFlags.DeclaredOnly | BindingFlags.Instance | BindingFlags.Static |
                    BindingFlags.Public | BindingFlags.NonPublic;

                foreach (var field in t.GetFields(flags))
                {
                    var attr = field.GetCustomAttribute<ScribeFieldAttribute>(inherit: false);
                    if (attr is null)
                    {
                        continue;
                    }

                    RejectIgnored(field, type);
                    if (field.IsStatic)
                    {
                        throw new ScribeSerializationException(
                            $"Member '{Display(field)}' is static and cannot be serialized. Remove [ScribeField].");
                    }

                    if (field.IsInitOnly)
                    {
                        throw new ScribeSerializationException(
                            $"Member '{Display(field)}' is readonly and cannot be deserialized. Make it writable.");
                    }

                    members.Add(BuildMember(field, field.FieldType, attr, classAttr, stack));
                }

                foreach (var property in t.GetProperties(flags))
                {
                    var attr = property.GetCustomAttribute<ScribeFieldAttribute>(inherit: false);
                    if (attr is null)
                    {
                        continue;
                    }

                    RejectIgnored(property, type);
                    if (property.GetIndexParameters().Length > 0)
                    {
                        throw new ScribeSerializationException(
                            $"Member '{Display(property)}' is an indexer and cannot be serialized. Remove [ScribeField].");
                    }

                    var getter = property.GetGetMethod(nonPublic: true);
                    var setter = property.GetSetMethod(nonPublic: true);
                    if (getter is null)
                    {
                        throw new ScribeSerializationException(
                            $"Member '{Display(property)}' has no getter and cannot be serialized.");
                    }

                    if (getter.IsStatic)
                    {
                        throw new ScribeSerializationException(
                            $"Member '{Display(property)}' is static and cannot be serialized. Remove [ScribeField].");
                    }

                    if (setter is null)
                    {
                        throw new ScribeSerializationException(
                            $"Member '{Display(property)}' has no setter and cannot be deserialized. Add a setter (it may be private).");
                    }

                    if (IsInitOnlySetter(setter))
                    {
                        throw new ScribeSerializationException(
                            $"Member '{Display(property)}' is init-only and cannot be deserialized. Use a settable property.");
                    }

                    members.Add(BuildMember(property, property.PropertyType, attr, classAttr, stack));
                }
            }

            if (members.Count == 0 && unionCases.Count == 0)
            {
                throw new ScribeSerializationException(
                    $"Type '{type.FullName}' has no members marked with [ScribeField].");
            }

            if (unionCases.Count > 0)
            {
                return BuildUnionPlan(type, unionCases, members, stack);
            }

            foreach (var member in members)
            {
                if (member.Order < 0)
                {
                    throw new ScribeSerializationException(
                        $"Member '{type.FullName}.{member.Name}' has no Order. Set [ScribeField(Order)] to a value >= 0.");
                }
            }

            // Bit fields that share one Order pack into a single storage unit
            // (validated by BuildBitGroups below); only whole members must
            // have unique Order values.
            var duplicates = members
                .GroupBy(m => m.Order)
                .Where(g => g.Count() > 1 && g.All(m => !m.IsBitField))
                .Select(g => g.Key)
                .ToArray();
            if (duplicates.Length > 0)
            {
                throw new ScribeSerializationException(
                    $"Type '{type.FullName}' has duplicate [ScribeField] Order values: {string.Join(", ", duplicates)}.");
            }

            members.Sort((a, b) =>
            {
                var order = a.Order.CompareTo(b.Order);
                if (order != 0)
                {
                    return order;
                }

                var offset = a.BitOffset.CompareTo(b.BitOffset);
                if (offset != 0)
                {
                    return offset;
                }

                return string.CompareOrdinal(a.Name, b.Name);
            });

            ValidateTrailingOptional(members, type);
            ResolveCountSources(members, type);
            ResolveConditionSources(members, type);
            var bitGroups = BuildBitGroups(members, type);

            return new ScribeTypePlan { Type = type, Members = members.ToArray(), BitGroups = bitGroups };
        }
        finally
        {
            stack.Remove(type);
        }
    }

    private static List<(int Tag, Type CaseType)> ReadUnionCaseAttributes(Type type)
    {
        var result = new List<(int Tag, Type CaseType)>();
        foreach (var attr in type.GetCustomAttributes<ScribeUnionCaseAttribute>(inherit: false))
        {
            result.Add((attr.Tag, attr.CaseType));
        }

        return result;
    }

    private static ScribeTypePlan BuildUnionPlan(
        Type type,
        List<(int Tag, Type CaseType)> unionCases,
        List<ScribeMemberPlan> members,
        HashSet<Type> stack)
    {
        if (type.IsInterface || !type.IsClass || !type.IsAbstract || type.IsSealed)
        {
            throw new ScribeSerializationException(
                $"Union root '{type.FullName}' must be an abstract class. Mark it abstract (not static) and put the data on the case types.");
        }

        if (members.Count > 0)
        {
            throw new ScribeSerializationException(
                $"Union root '{type.FullName}' must not declare [ScribeField] members. Put the data on the case types.");
        }

        var seen = new HashSet<int>();
        foreach (var (tag, _) in unionCases)
        {
            if (!seen.Add(tag))
            {
                throw new ScribeSerializationException(
                    $"Union root '{type.FullName}' has duplicate union tag {tag}. Tags must be unique within one union.");
            }
        }

        var built = new List<ScribeUnionCasePlan>();
        foreach (var (tag, caseType) in unionCases)
        {
            if (caseType is null)
            {
                throw new ScribeSerializationException(
                    $"Union root '{type.FullName}' has a case with no type. Pass a concrete case type to [ScribeUnionCase].");
            }

            if (caseType.IsAbstract || caseType.IsInterface)
            {
                throw new ScribeSerializationException(
                    $"Union case '{caseType.FullName}' must be concrete, not abstract or an interface.");
            }

            if (!type.IsAssignableFrom(caseType))
            {
                throw new ScribeSerializationException(
                    $"Union case '{caseType.FullName}' must derive from union root '{type.FullName}'.");
            }

            var casePlan = Build(caseType, stack);
            if (casePlan.IsUnion)
            {
                throw new ScribeSerializationException(
                    $"Union case '{caseType.FullName}' is itself a union. Nested unions are not supported; flatten the hierarchy.");
            }

            built.Add(new ScribeUnionCasePlan { Tag = tag, CaseType = caseType, CasePlan = casePlan });
        }

        built.Sort((a, b) => a.Tag.CompareTo(b.Tag));
        return new ScribeTypePlan { Type = type, IsUnion = true, UnionCases = built.ToArray() };
    }

    private static void RejectIgnored(MemberInfo member, Type root)
    {
        var ignore = member.GetCustomAttribute<ScribeIgnoreAttribute>(inherit: false);
        if (ignore != null)
        {
            throw new ScribeSerializationException(
                $"Member '{Display(member)}' has both [ScribeField] and [ScribeIgnore]. Remove one.");
        }
    }

    private static string Display(MemberInfo member)
    {
        return $"{member.DeclaringType?.FullName}.{member.Name}";
    }

    private static bool IsInitOnlySetter(MethodInfo setter)
    {
        var modifiers = setter.ReturnParameter.GetRequiredCustomModifiers();
        for (var i = 0; i < modifiers.Length; i++)
        {
            if (modifiers[i] == typeof(IsExternalInit))
            {
                return true;
            }
        }

        return false;
    }

    private static ScribeMemberPlan BuildMember(
        MemberInfo member,
        Type memberType,
        ScribeFieldAttribute attr,
        ScribeSerializableAttribute classAttr,
        HashSet<Type> stack)
    {
        var label = Display(member);
        if (attr.FixedLength < 0)
        {
            throw new ScribeSerializationException(
                $"Member '{label}' has FixedLength < 0. Use 0 for length-prefixed mode.");
        }

        if (attr.PadAfter < 0)
        {
            throw new ScribeSerializationException(
                $"Member '{label}' has PadAfter < 0. Use 0 for no padding.");
        }

        var plan = new ScribeMemberPlan
        {
            Order = attr.Order,
            Name = member.Name,
            MemberType = memberType,
            Endian = attr.HasEndian ? attr.Endian : classAttr.DefaultEndian,
            Format = attr.Format,
            FixedLength = attr.FixedLength,
            WhenSourceName = attr.When,
            CountFromName = attr.CountFrom,
            IsOptional = attr.Optional,
            PadAfter = attr.PadAfter,
            TextEncoding = attr.TextEncoding,
            Attr = attr,
        };

        if (member is FieldInfo field)
        {
            plan.Field = field;
        }
        else
        {
            plan.Property = (PropertyInfo)member;
        }

        var isEnum = memberType.IsEnum;
        var codecType = isEnum ? Enum.GetUnderlyingType(memberType) : memberType;

        if (attr.BitOffset != 0 || attr.BitWidth != 0)
        {
            ConfigureBitMember(plan, member, memberType, codecType, isEnum, attr);
            return plan;
        }

        var converterAttr = member.GetCustomAttribute<ScribeConverterAttribute>(inherit: false);
        if (converterAttr != null)
        {
            ConfigureConverter(plan, member, memberType, attr, converterAttr);
            return plan;
        }

        if (attr.CountFrom != null && attr.FixedLength != 0)
        {
            throw new ScribeSerializationException(
                $"Member '{label}' combines CountFrom with FixedLength. The count comes from '{attr.CountFrom}'.");
        }

        if (attr.CountFrom != null && attr.LengthPrefix != ScribeLengthPrefix.Default &&
            attr.LengthPrefix != ScribeLengthPrefix.None)
        {
            throw new ScribeSerializationException(
                $"Member '{label}' combines CountFrom with LengthPrefix.{attr.LengthPrefix}. No prefix is written when the count comes from '{attr.CountFrom}'.");
        }

        if (memberType == typeof(string))
        {
            plan.Kind = ScribeMemberKind.String;
            RejectFormat(attr, label);
            plan.Prefix = ResolveVariableFraming(attr, classAttr, label, attr.CountFrom != null);
            return plan;
        }

        if (memberType == typeof(byte[]))
        {
            plan.Kind = ScribeMemberKind.Bytes;
            RejectFormat(attr, label);
            RequireDefaultEncoding(attr, label);
            plan.Prefix = ResolveVariableFraming(attr, classAttr, label, attr.CountFrom != null);
            return plan;
        }

        if (memberType.IsArray)
        {
            plan.Kind = ScribeMemberKind.Array;
            if (memberType.GetArrayRank() != 1)
            {
                throw new ScribeSerializationException(
                    $"Member '{label}' is a multi-dimensional array, which is not supported. Use a single-dimensional array or a nested [ScribeSerializable] wrapper type.");
            }

            ConfigureCollection(plan, memberType.GetElementType()!, attr, classAttr, label, stack);
            return plan;
        }

        var listElement = GetListElementType(memberType);
        if (listElement != null)
        {
            plan.Kind = ScribeMemberKind.List;
            ConfigureCollection(plan, listElement, attr, classAttr, label, stack);
            return plan;
        }

        if (Nullable.GetUnderlyingType(memberType) != null)
        {
            throw new ScribeSerializationException(
                $"Member '{label}' is a nullable value type, which is not supported. Use the underlying type ('{Nullable.GetUnderlyingType(memberType)!.Name}').");
        }

        if ((isEnum && IsIntegralCodec(codecType)) || (!isEnum && PrimitiveCodecs.Contains(memberType)))
        {
            plan.Kind = ScribeMemberKind.Primitive;
            plan.CodecType = codecType;
            plan.IsEnum = isEnum;
            if (attr.CountFrom != null)
            {
                throw new ScribeSerializationException(
                    $"Member '{label}' is fixed-size, so CountFrom is not valid. CountFrom only applies to string, byte[] and collection members.");
            }

            RequireDefaultEncoding(attr, label);
            if (attr.LengthPrefix != ScribeLengthPrefix.Default)
            {
                throw new ScribeSerializationException(
                    $"Member '{label}' is fixed-size, so LengthPrefix is not valid. Remove it.");
            }

            if (attr.FixedLength != 0)
            {
                throw new ScribeSerializationException(
                    $"Member '{label}' is fixed-size, so FixedLength is not valid. Use Format for 24/48-bit packing.");
            }

            ValidateFormat(codecType, attr.Format, label);
            return plan;
        }

        if (memberType.GetCustomAttribute<ScribeSerializableAttribute>(inherit: true) != null)
        {
            plan.Kind = ScribeMemberKind.Nested;
            if (attr.Format != ScribeFormat.Default ||
                attr.LengthPrefix != ScribeLengthPrefix.Default ||
                attr.FixedLength != 0)
            {
                throw new ScribeSerializationException(
                    $"Member '{label}' is a nested [ScribeSerializable] type, which takes no Format/LengthPrefix/FixedLength options. Put the options on the nested type's own members.");
            }

            if (attr.CountFrom != null)
            {
                throw new ScribeSerializationException(
                    $"Member '{label}' is nested, so CountFrom is not valid. CountFrom only applies to string, byte[] and collection members.");
            }

            RequireDefaultEncoding(attr, label);
            plan.NestedPlan = Build(memberType, stack);
            return plan;
        }

        throw new ScribeSerializationException(
            $"Member '{label}' has unsupported type '{memberType.FullName}'. " +
            "Supported: primitives (byte/sbyte/short/ushort/int/uint/long/ulong/float/double/Half/bool/char/Guid/DateTime/TimeSpan/DateTimeOffset/decimal), " +
            "enums, string, byte[], T[], List<T>, and nested [ScribeSerializable] types.");
    }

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

            if (!indexByName.TryGetValue(member.WhenSourceName, out var sourceIndex))
            {
                throw new ScribeSerializationException(
                    $"Member '{type.FullName}.{member.Name}' names unknown condition member '{member.WhenSourceName}'. Conditions reference an earlier bool member.");
            }

            if (sourceIndex == i)
            {
                throw new ScribeSerializationException(
                    $"Member '{type.FullName}.{member.Name}' cannot condition on itself.");
            }

            var source = members[sourceIndex];
            if (source.Order >= member.Order)
            {
                throw new ScribeSerializationException(
                    $"Member '{type.FullName}.{member.Name}' condition member '{source.Name}' must come earlier (lower Order).");
            }

            if (source.MemberType != typeof(bool))
            {
                throw new ScribeSerializationException(
                    $"Member '{type.FullName}.{member.Name}' condition member '{source.Name}' must be a bool member.");
            }

            if (source.IsOptional)
            {
                throw new ScribeSerializationException(
                    $"Member '{type.FullName}.{member.Name}' condition member '{source.Name}' must always be present (it cannot be Optional).");
            }

            if (member.IsBitField)
            {
                throw new ScribeSerializationException(
                    $"Member '{type.FullName}.{member.Name}' is a conditional bit field, which is not supported. Conditions apply to whole members.");
            }

            if (member.IsOptional)
            {
                throw new ScribeSerializationException(
                    $"Member '{type.FullName}.{member.Name}' combines When with Optional. Use one presence mechanism.");
            }

            member.WhenSourceIndex = sourceIndex;

            for (var k = 0; k < members.Count; k++)
            {
                if (members[k].CountFromName == member.Name)
                {
                    throw new ScribeSerializationException(
                        $"Member '{type.FullName}.{member.Name}' is conditional, so it cannot serve as a CountFrom source for '{members[k].Name}'.");
                }
            }

            if (member.CountFromName != null)
            {
                var countSource = members[indexByName[member.CountFromName]];
                if (countSource.WhenSourceName != null)
                {
                    throw new ScribeSerializationException(
                        $"Member '{type.FullName}.{member.Name}' count source '{countSource.Name}' is conditional and may be absent. Count sources must be unconditional.");
                }
            }
        }
    }

    private static void ConfigureBitMember(
        ScribeMemberPlan plan,
        MemberInfo member,
        Type memberType,
        Type codecType,
        bool isEnum,
        ScribeFieldAttribute attr)
    {
        var label = Display(member);
        if (attr.BitWidth < 1)
        {
            throw new ScribeSerializationException(
                $"Member '{label}' sets BitOffset without BitWidth. Bit fields need BitWidth >= 1.");
        }

        if (attr.BitOffset < 0)
        {
            throw new ScribeSerializationException(
                $"Member '{label}' has BitOffset < 0. Offsets count from the least significant bit (0).");
        }

        if (attr.Format != ScribeFormat.Default ||
            attr.LengthPrefix != ScribeLengthPrefix.Default ||
            attr.FixedLength != 0 ||
            attr.CountFrom != null ||
            attr.PadAfter != 0 ||
            attr.Optional ||
            attr.TextEncoding != ScribeTextEncoding.Utf8)
        {
            throw new ScribeSerializationException(
                $"Member '{label}' is a bit field, which takes no Format/LengthPrefix/FixedLength/CountFrom/PadAfter/Optional/TextEncoding options.");
        }

        if (memberType == typeof(char))
        {
            throw new ScribeSerializationException(
                $"Member '{label}' is a char, which cannot be a bit field. Use an integral type, bool, or enum.");
        }

        int capacity;
        if (memberType == typeof(bool))
        {
            if (attr.BitWidth != 1)
            {
                throw new ScribeSerializationException(
                    $"Member '{label}' is a bool bit field, which must be exactly 1 bit wide.");
            }

            capacity = 1;
        }
        else if (isEnum || IsIntegralCodec(codecType))
        {
            capacity = codecType == typeof(byte) || codecType == typeof(sbyte) ? 8
                : codecType == typeof(short) || codecType == typeof(ushort) ? 16
                : codecType == typeof(int) || codecType == typeof(uint) ? 32 : 64;
        }
        else
        {
            throw new ScribeSerializationException(
                $"Member '{label}' has type '{memberType.FullName}', which cannot be a bit field. " +
                "Bit fields support byte/sbyte/short/ushort/int/uint/long/ulong, bool, and enums.");
        }

        if (attr.BitWidth > capacity)
        {
            throw new ScribeSerializationException(
                $"Member '{label}' is {attr.BitWidth} bits wide but '{memberType.Name}' holds at most {capacity} bits.");
        }

        if (attr.BitOffset + attr.BitWidth > 64)
        {
            throw new ScribeSerializationException(
                $"Member '{label}' reaches bit {attr.BitOffset + attr.BitWidth}, but one bit group holds at most 64 bits.");
        }

        plan.Kind = ScribeMemberKind.Primitive;
        plan.CodecType = codecType;
        plan.IsEnum = isEnum;
        plan.IsBitField = true;
        plan.BitOffset = attr.BitOffset;
        plan.BitWidth = attr.BitWidth;
    }

    private static Dictionary<int, ScribeBitGroupPlan> BuildBitGroups(List<ScribeMemberPlan> members, Type type)
    {
        var bitGroups = new Dictionary<int, ScribeBitGroupPlan>();
        foreach (var grp in members.GroupBy(m => m.Order))
        {
            var list = grp.ToList();
            if (list.All(m => !m.IsBitField))
            {
                continue;
            }

            if (list.Any(m => !m.IsBitField))
            {
                throw new ScribeSerializationException(
                    $"Order {grp.Key} in '{type.FullName}' mixes bit fields with whole members. " +
                    "Keep only bit fields at one Order value.");
            }

            var endian = list[0].Endian;
            if (list.Any(m => m.Endian != endian))
            {
                throw new ScribeSerializationException(
                    $"Order {grp.Key} in '{type.FullName}' mixes endianness inside one bit group. " +
                    "Use the same Endian for all of its fields.");
            }

            list.Sort((a, b) => a.BitOffset.CompareTo(b.BitOffset));
            for (var i = 1; i < list.Count; i++)
            {
                if (list[i].BitOffset < list[i - 1].BitOffset + list[i - 1].BitWidth)
                {
                    throw new ScribeSerializationException(
                        $"Order {grp.Key} in '{type.FullName}' has overlapping bit fields " +
                        $"'{list[i - 1].Name}' and '{list[i].Name}'.");
                }
            }

            var highest = 0;
            foreach (var m in list)
            {
                highest = Math.Max(highest, m.BitOffset + m.BitWidth);
            }

            int storage = highest <= 8 ? 8 : highest <= 16 ? 16 : highest <= 32 ? 32 : 64;
            bitGroups[grp.Key] = new ScribeBitGroupPlan
            {
                Order = grp.Key,
                StorageBits = storage,
                Endian = endian,
                Members = list.ToArray(),
            };
        }

        return bitGroups;
    }

    private static void ConfigureCollection(
        ScribeMemberPlan plan,
        Type elementType,
        ScribeFieldAttribute attr,
        ScribeSerializableAttribute classAttr,
        string label,
        HashSet<Type> stack)
    {
        ValidateElementType(elementType, label);

        if (elementType != typeof(string))
        {
            RequireDefaultEncoding(attr, label);
        }

        plan.ElementType = elementType;
        plan.ElementCodecType = elementType.IsEnum ? Enum.GetUnderlyingType(elementType) : elementType;
        plan.ElementIsEnum = elementType.IsEnum;

        var elementIsString = elementType == typeof(string);
        var elementIsNested = elementType.GetCustomAttribute<ScribeSerializableAttribute>(inherit: true) != null;

        if (elementIsNested)
        {
            plan.ElementNestedPlan = Build(elementType, stack);
        }

        if (elementIsString || elementIsNested)
        {
            if (attr.Format != ScribeFormat.Default)
            {
                throw new ScribeSerializationException(
                    $"Member '{label}' has collection elements of type '{elementType.Name}', so Format is not valid.");
            }
        }
        else
        {
            ValidateFormat(plan.ElementCodecType, attr.Format, label);
        }

        if (attr.FixedLength > 0)
        {
            // Fixed element count: no count prefix is written. The resolved prefix
            // still frames string elements; anything else needs no framing.
            if (elementIsString && attr.LengthPrefix == ScribeLengthPrefix.None)
            {
                throw new ScribeSerializationException(
                    $"Member '{label}' has string elements, which need a LengthPrefix even with a fixed count. Remove LengthPrefix.None.");
            }

            plan.FixedLength = attr.FixedLength;
            plan.Prefix = ResolvePrefix(attr, classAttr);
        }
        else
        {
            plan.Prefix = ResolvePrefix(attr, classAttr);
            if (elementIsString && plan.Prefix == ScribeLengthPrefix.None)
            {
                throw new ScribeSerializationException(
                    $"Member '{label}' has string elements, which need a LengthPrefix. Prefix None only works for fixed-size elements.");
            }

            if (plan.Prefix == ScribeLengthPrefix.None && attr.CountFrom == null)
            {
                throw new ScribeSerializationException(
                    $"Member '{label}' is variable-size with LengthPrefix.None and no FixedLength, so its length cannot be framed. Set a prefix or a fixed size.");
            }
        }
    }

    private static void ValidateElementType(Type elementType, string label)
    {
        if (elementType.IsArray)
        {
            throw new ScribeSerializationException(
                $"Member '{label}' is a jagged or multi-dimensional collection, which is not supported. Use a nested [ScribeSerializable] wrapper type.");
        }

        if (GetListElementType(elementType) != null)
        {
            throw new ScribeSerializationException(
                $"Member '{label}' is a nested collection, which is not supported. Use a nested [ScribeSerializable] wrapper type.");
        }

        if (Nullable.GetUnderlyingType(elementType) != null)
        {
            throw new ScribeSerializationException(
                $"Member '{label}' has nullable collection elements, which are not supported. Use the underlying type.");
        }

        if (elementType.IsEnum)
        {
            return;
        }

        if (PrimitiveCodecs.Contains(elementType) || elementType == typeof(string))
        {
            return;
        }

        if (elementType.GetCustomAttribute<ScribeSerializableAttribute>(inherit: true) != null)
        {
            if (elementType.IsAbstract || elementType.IsInterface)
            {
                throw new ScribeSerializationException(
                    $"Member '{label}' has abstract collection element type '{elementType.FullName}'. Elements must be concrete.");
            }

            return;
        }

        throw new ScribeSerializationException(
            $"Member '{label}' has unsupported collection element type '{elementType.FullName}'. " +
            "Supported elements: primitives, enums, string, and nested [ScribeSerializable] types.");
    }

    private static Type? GetListElementType(Type type)
    {
        if (type.IsGenericType && type.GetGenericTypeDefinition() == typeof(List<>))
        {
            return type.GetGenericArguments()[0];
        }

        return null;
    }

    private static bool IsIntegralCodec(Type codecType)
    {
        return codecType == typeof(byte) || codecType == typeof(sbyte) ||
               codecType == typeof(short) || codecType == typeof(ushort) ||
               codecType == typeof(int) || codecType == typeof(uint) ||
               codecType == typeof(long) || codecType == typeof(ulong);
    }

    private static void RejectFormat(ScribeFieldAttribute attr, string label)
    {
        if (attr.Format != ScribeFormat.Default)
        {
            throw new ScribeSerializationException(
                $"Member '{label}' is variable-size, so Format is not valid. Format only applies to integral members.");
        }
    }

    private static ScribeLengthPrefix ResolveVariableFraming(
        ScribeFieldAttribute attr,
        ScribeSerializableAttribute classAttr,
        string label,
        bool hasCountSource)
    {
        if (attr.FixedLength > 0)
        {
            // Fixed byte size: no prefix is written. An explicit concrete prefix
            // alongside FixedLength is ambiguous, so reject it.
            if (attr.LengthPrefix != ScribeLengthPrefix.Default &&
                attr.LengthPrefix != ScribeLengthPrefix.None)
            {
                throw new ScribeSerializationException(
                    $"Member '{label}' has both FixedLength and LengthPrefix.{attr.LengthPrefix}. Fixed-size members carry no prefix: use LengthPrefix.None or leave the default.");
            }

            return ScribeLengthPrefix.None;
        }

        var prefix = ResolvePrefix(attr, classAttr);
        if (prefix == ScribeLengthPrefix.None && !hasCountSource)
        {
            throw new ScribeSerializationException(
                $"Member '{label}' is variable-size with LengthPrefix.None and no FixedLength, so its length cannot be framed. Set a prefix or a fixed size.");
        }

        return prefix;
    }

    private static ScribeLengthPrefix ResolvePrefix(
        ScribeFieldAttribute attr,
        ScribeSerializableAttribute classAttr)
    {
        var prefix = attr.LengthPrefix == ScribeLengthPrefix.Default
            ? classAttr.DefaultLengthPrefix
            : attr.LengthPrefix;
        return prefix == ScribeLengthPrefix.Default ? ScribeLengthPrefix.VarUInt32 : prefix;
    }

    private static void ValidateFormat(Type codecType, ScribeFormat format, string label)
    {
        if (format == ScribeFormat.Default)
        {
            return;
        }

        var ok = format switch
        {
            ScribeFormat.UInt24 => codecType == typeof(int) || codecType == typeof(uint),
            ScribeFormat.Int24 => codecType == typeof(int),
            ScribeFormat.UInt48 => codecType == typeof(int) || codecType == typeof(uint) ||
                                    codecType == typeof(long) || codecType == typeof(ulong),
            ScribeFormat.Int48 => codecType == typeof(int) || codecType == typeof(long),
            ScribeFormat.VarUInt32 => codecType == typeof(int) || codecType == typeof(uint),
            ScribeFormat.VarInt32 => codecType == typeof(int),
            ScribeFormat.SevenBit => codecType == typeof(int),
            _ => false,
        };

        if (!ok)
        {
            throw new ScribeSerializationException(
                $"Member '{label}' uses Format.{format}, which is not valid for '{codecType.Name}'.");
        }
    }
}
