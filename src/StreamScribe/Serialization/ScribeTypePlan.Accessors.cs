using StreamScribe.Stream.Generic;
using System.Globalization;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
namespace StreamScribe.Serialization;

internal sealed partial class ScribeTypePlan
{
    // Compiles dynamic-IL accessors for a member so the reflection path
    // avoids FieldInfo/PropertyInfo invoke overhead. Struct members are
    // accessed through the box address (unbox), so setters mutate the box in
    // place. Any failure (unusual member shapes, generics) leaves the
    // reflection fallback in place.
    private static void TryCreateAccessors(ScribeMemberPlan plan, MemberInfo member)
    {
        try
        {
            var declaring = member.DeclaringType;
            if (declaring is null)
            {
                return;
            }

            // Dynamic assemblies (Reflection.Emit models) and generic
            // declaring/member shapes cannot be token-resolved reliably by a
            // DynamicMethod; reflection stays correct there, so keep it.
            if (declaring.Assembly.IsDynamic || declaring.IsGenericType || plan.MemberType.ContainsGenericParameters)
            {
                return;
            }

            var field = member as FieldInfo;
            var property = member as PropertyInfo;
            var getterMethod = property?.GetGetMethod(nonPublic: true);
            var setterMethod = property?.GetSetMethod(nonPublic: true);
            if (field is { IsStatic: true } || getterMethod is { IsStatic: true } || setterMethod is { IsStatic: true })
            {
                return;
            }

            if (field is null && (getterMethod is null || setterMethod is null))
            {
                return;
            }

            var isValueDeclaring = declaring.IsValueType;
            var module = declaring.Module;

            var getterDm = new DynamicMethod("ScribeGet_" + plan.Name, typeof(object), new[] { typeof(object) }, module, skipVisibility: true);
            var il = getterDm.GetILGenerator();
            il.Emit(OpCodes.Ldarg_0);
            il.Emit(isValueDeclaring ? OpCodes.Unbox : OpCodes.Castclass, declaring);
            if (field != null)
            {
                il.Emit(OpCodes.Ldfld, field);
            }
            else
            {
                il.Emit(isValueDeclaring ? OpCodes.Call : OpCodes.Callvirt, getterMethod!);
            }

            if (plan.MemberType.IsValueType)
            {
                il.Emit(OpCodes.Box, plan.MemberType);
            }

            il.Emit(OpCodes.Ret);
            plan.Getter = (Func<object, object?>)getterDm.CreateDelegate(typeof(Func<object, object?>));

            var setterDm = new DynamicMethod("ScribeSet_" + plan.Name, typeof(void), new[] { typeof(object).MakeByRefType(), typeof(object) }, module, skipVisibility: true);
            il = setterDm.GetILGenerator();
            il.Emit(OpCodes.Ldarg_0);
            il.Emit(OpCodes.Ldind_Ref);
            il.Emit(isValueDeclaring ? OpCodes.Unbox : OpCodes.Castclass, declaring);
            il.Emit(OpCodes.Ldarg_1);
            il.Emit(plan.MemberType.IsValueType ? OpCodes.Unbox_Any : OpCodes.Castclass, plan.MemberType);
            if (field != null)
            {
                il.Emit(OpCodes.Stfld, field);
            }
            else
            {
                il.Emit(isValueDeclaring ? OpCodes.Call : OpCodes.Callvirt, setterMethod!);
            }

            il.Emit(OpCodes.Ret);
            plan.Setter = (ScribeMemberSetter)setterDm.CreateDelegate(typeof(ScribeMemberSetter));
        }
        catch (Exception)
        {
            plan.Getter = null;
            plan.Setter = null;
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
}
