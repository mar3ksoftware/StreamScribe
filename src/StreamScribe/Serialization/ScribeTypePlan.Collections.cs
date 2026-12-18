using StreamScribe.Stream.Generic;
using System.Globalization;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
namespace StreamScribe.Serialization;

internal sealed partial class ScribeTypePlan
{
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
