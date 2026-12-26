using StreamScribe.Stream.Generic;
using System.Collections.Concurrent;
using System.Globalization;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
namespace StreamScribe.Serialization;

internal sealed partial class ScribeTypePlan
{
    // Union cases of types emitted by ScribeIdl.EmitTypes, keyed by the exact
    // Type object. Materializing [ScribeUnionCase] on a dynamically emitted
    // type makes the runtime try to load the emit assembly by name, which
    // .NET does not support for dynamic assemblies (load-context resolution
    // rejects them outright), so the planner reads emitted cases from here.
    private static readonly ConcurrentDictionary<Type, List<(int Tag, Type CaseType)>> EmittedUnionCases = new();

    internal static void RegisterEmittedUnionCases(Type unionType, List<(int Tag, Type CaseType)> cases)
        => EmittedUnionCases[unionType] = cases;

    private static List<(int Tag, Type CaseType)> ReadUnionCaseAttributes(Type type)
    {
        if (EmittedUnionCases.TryGetValue(type, out var registered))
        {
            return new List<(int Tag, Type CaseType)>(registered);
        }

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

        TryCreateAccessors(plan, member);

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
}
