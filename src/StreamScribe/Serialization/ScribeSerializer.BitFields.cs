using StreamScribe.Stream;
using StreamScribe.Stream.Generic;
using System.Buffers;
using System.Collections;
using System.Collections.Concurrent;
using System.Runtime.InteropServices;
using System.Text;
namespace StreamScribe.Serialization;

public static partial class ScribeSerializer
{
    private static void WriteBitGroup(IWriteContext stream, object container, ScribeBitGroupPlan group)
    {
        var packed = 0UL;
        foreach (var member in group.Members)
        {
            packed |= EncodeBitField(member.GetValue(container), member) << member.BitOffset;
        }

        WriteBitUnit(stream, packed, group.StorageBits, group.Endian);
    }

    private static void ReadBitGroup(
        IReadContext stream,
        object instance,
        object?[] values,
        int startIndex,
        ScribeBitGroupPlan group)
    {
        var packed = ReadBitUnit(stream, group.StorageBits, group.Endian);
        for (var k = 0; k < group.Members.Length; k++)
        {
            var value = DecodeBitField(packed, group.Members[k]);
            values[startIndex + k] = value;
            group.Members[k].SetValue(ref instance, value);
        }
    }

    private static bool IsAtEnd(IReadContext stream)
    {
        return stream is IStreamContext context && context.Remaining == 0;
    }

    private static void EnterDepth(ScribeSerializerOptions options, int depth, string label)
    {
        if (depth > options.MaxDepth)
        {
            throw new ScribeSerializationException(
                $"Maximum deserialization depth {options.MaxDepth} exceeded at '{label}'. The data is nested deeper than allowed.");
        }
    }

    private static ulong EncodeBitField(object? raw, ScribeMemberPlan member)
    {
        if (raw is null)
        {
            throw new ScribeSerializationException($"Member '{member.Name}' is null.");
        }

        if (member.IsEnum)
        {
            raw = Convert.ChangeType(raw, member.CodecType);
        }

        var mask = BitPack.MaskUInt64(member.BitWidth);

        if (member.CodecType == typeof(bool))
        {
            return (bool)raw ? 1UL : 0UL;
        }

        if (IsSignedIntegral(member.CodecType))
        {
            var value = Convert.ToInt64(raw);
            if (member.BitWidth < 64)
            {
                var min = -(1L << (member.BitWidth - 1));
                var max = (1L << (member.BitWidth - 1)) - 1;
                if (value < min || value > max)
                {
                    throw new ScribeSerializationException(
                        $"Member '{member.Name}' value {value} does not fit in the signed {member.BitWidth}-bit field range [{min}, {max}].");
                }
            }

            return ((ulong)value) & mask;
        }
        else
        {
            var value = Convert.ToUInt64(raw);
            if ((value & ~mask) != 0)
            {
                throw new ScribeSerializationException(
                    $"Member '{member.Name}' value {value} does not fit in the {member.BitWidth}-bit field.");
            }

            return value;
        }
    }

    private static object? DecodeBitField(ulong packed, ScribeMemberPlan member)
    {
        var mask = BitPack.MaskUInt64(member.BitWidth);
        var field = (packed >> member.BitOffset) & mask;

        if (member.CodecType == typeof(bool))
        {
            return field != 0;
        }

        if (IsSignedIntegral(member.CodecType))
        {
            long value;
            if (member.BitWidth < 64 && (field & ((ulong)1 << (member.BitWidth - 1))) != 0)
            {
                value = (long)(field | ~mask);
            }
            else
            {
                value = (long)field;
            }

            if (member.IsEnum)
            {
                return EnumFromSigned(member.MemberType, member.CodecType, value);
            }

            return Convert.ChangeType(value, member.MemberType);
        }
        else
        {
            if (member.IsEnum)
            {
                return EnumFromUnsigned(member.MemberType, member.CodecType, field);
            }

            return Convert.ChangeType(field, member.MemberType);
        }
    }

    private static bool IsSignedIntegral(Type codecType)
    {
        return codecType == typeof(sbyte) || codecType == typeof(short) ||
               codecType == typeof(int) || codecType == typeof(long);
    }

    private static object EnumFromSigned(Type enumType, Type codecType, long value)
    {
        return Type.GetTypeCode(codecType) switch
        {
            TypeCode.SByte => Enum.ToObject(enumType, (sbyte)value),
            TypeCode.Int16 => Enum.ToObject(enumType, (short)value),
            TypeCode.Int32 => Enum.ToObject(enumType, (int)value),
            TypeCode.Int64 => Enum.ToObject(enumType, value),
            _ => throw new ScribeSerializationException($"Unsupported enum underlying type '{codecType.FullName}'."),
        };
    }

    private static object EnumFromUnsigned(Type enumType, Type codecType, ulong value)
    {
        return Type.GetTypeCode(codecType) switch
        {
            TypeCode.Byte => Enum.ToObject(enumType, (byte)value),
            TypeCode.UInt16 => Enum.ToObject(enumType, (ushort)value),
            TypeCode.UInt32 => Enum.ToObject(enumType, (uint)value),
            TypeCode.UInt64 => Enum.ToObject(enumType, value),
            _ => throw new ScribeSerializationException($"Unsupported enum underlying type '{codecType.FullName}'."),
        };
    }

    private static ulong ReadBitUnit(IReadContext stream, int storageBits, Endian endian)
    {
        return storageBits switch
        {
            8 => stream.ReadUInt8(),
            16 => stream.ReadUInt16(endian),
            32 => stream.ReadUInt32(endian),
            64 => stream.ReadUInt64(endian),
            _ => throw new ScribeSerializationException($"Unknown bit storage size {storageBits}."),
        };
    }

    private static void WriteBitUnit(IWriteContext stream, ulong value, int storageBits, Endian endian)
    {
        switch (storageBits)
        {
            case 8:
                stream.WriteUInt8((byte)value);
                break;
            case 16:
                stream.WriteUInt16((ushort)value, endian);
                break;
            case 32:
                stream.WriteUInt32((uint)value, endian);
                break;
            case 64:
                stream.WriteUInt64(value, endian);
                break;
            default:
                throw new ScribeSerializationException($"Unknown bit storage size {storageBits}.");
        }
    }
}
