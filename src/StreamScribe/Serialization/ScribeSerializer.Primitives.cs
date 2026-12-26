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
    private static void WritePrimitiveValue(
        IWriteContext stream,
        object? raw,
        Type codecType,
        bool isEnum,
        Endian endian,
        ScribeFormat format,
        string label)
    {
        if (raw is null)
        {
            throw new ScribeSerializationException($"Member '{label}' is null.");
        }

        if (isEnum)
        {
            raw = Convert.ChangeType(raw, codecType);
        }

#if !STREAMSCRIBE_NETSTANDARD21
        if (codecType == typeof(Half))
        {
            RequireDefaultFormat(format, label, codecType);
            stream.WriteHalf((Half)raw, endian);
            return;
        }
#endif

        if (codecType == typeof(Guid))
        {
            RequireDefaultFormat(format, label, codecType);
            stream.WriteGuid((Guid)raw);
            return;
        }

        if (codecType == typeof(DateTime))
        {
            RequireDefaultFormat(format, label, codecType);
            stream.WriteDateTimeUtc((DateTime)raw, endian);
            return;
        }

        if (codecType == typeof(TimeSpan))
        {
            RequireDefaultFormat(format, label, codecType);
            stream.WriteInt64(((TimeSpan)raw).Ticks, endian);
            return;
        }

        if (codecType == typeof(DateTimeOffset))
        {
            RequireDefaultFormat(format, label, codecType);
            var offset = (DateTimeOffset)raw;
            var minutes = (int)(offset.Offset.Ticks / TimeSpan.TicksPerMinute);
            stream.WriteInt64(offset.UtcTicks, endian);
            stream.WriteInt16((short)minutes, endian);
            return;
        }

        if (codecType == typeof(decimal))
        {
            RequireDefaultFormat(format, label, codecType);
            foreach (var bits in decimal.GetBits((decimal)raw))
            {
                stream.WriteInt32(bits, endian);
            }

            return;
        }

        switch (Type.GetTypeCode(codecType))
        {
            case TypeCode.Byte:
                RequireDefaultFormat(format, label, codecType);
                stream.WriteUInt8((byte)raw);
                break;
            case TypeCode.SByte:
                RequireDefaultFormat(format, label, codecType);
                stream.WriteInt8((sbyte)raw);
                break;
            case TypeCode.Boolean:
                RequireDefaultFormat(format, label, codecType);
                stream.WriteBoolean((bool)raw);
                break;
            case TypeCode.Char:
                RequireDefaultFormat(format, label, codecType);
                stream.WriteUInt16((ushort)(char)raw, endian);
                break;
            case TypeCode.Int16:
                RequireDefaultFormat(format, label, codecType);
                stream.WriteInt16((short)raw, endian);
                break;
            case TypeCode.UInt16:
                RequireDefaultFormat(format, label, codecType);
                stream.WriteUInt16((ushort)raw, endian);
                break;
            case TypeCode.Int32:
                WriteInt32Value(stream, (int)raw, endian, format, label);
                break;
            case TypeCode.UInt32:
                WriteUInt32Value(stream, (uint)raw, endian, format, label);
                break;
            case TypeCode.Int64:
                WriteInt64Value(stream, (long)raw, endian, format, label);
                break;
            case TypeCode.UInt64:
                WriteUInt64Value(stream, (ulong)raw, endian, format, label);
                break;
            case TypeCode.Single:
                RequireDefaultFormat(format, label, codecType);
                stream.WriteSingle((float)raw, endian);
                break;
            case TypeCode.Double:
                RequireDefaultFormat(format, label, codecType);
                stream.WriteDouble((double)raw, endian);
                break;
            default:
                throw new ScribeSerializationException($"Member '{label}' has unsupported type '{codecType.FullName}'.");
        }
    }

    internal static object? ReadPrimitiveValue(
        IReadContext stream,
        Type codecType,
        bool isEnum,
        Type enumType,
        Endian endian,
        ScribeFormat format)
    {
#if !STREAMSCRIBE_NETSTANDARD21
        if (codecType == typeof(Half))
        {
            return stream.ReadHalf(endian);
        }
#endif

        if (codecType == typeof(Guid))
        {
            return stream.ReadGuid();
        }

        if (codecType == typeof(DateTime))
        {
            return stream.ReadDateTimeUtc(endian);
        }

        if (codecType == typeof(TimeSpan))
        {
            return new TimeSpan(stream.ReadInt64(endian));
        }

        if (codecType == typeof(DateTimeOffset))
        {
            return ReadDateTimeOffset(stream, endian);
        }

        if (codecType == typeof(decimal))
        {
            return ReadDecimal(stream, endian);
        }

        object? value = Type.GetTypeCode(codecType) switch
        {
            TypeCode.Byte => stream.ReadUInt8(),
            TypeCode.SByte => stream.ReadInt8(),
            TypeCode.Boolean => stream.ReadBoolean(),
            TypeCode.Char => (char)stream.ReadUInt16(endian),
            TypeCode.Int16 => stream.ReadInt16(endian),
            TypeCode.UInt16 => stream.ReadUInt16(endian),
            TypeCode.Int32 => ReadInt32Value(stream, endian, format),
            TypeCode.UInt32 => ReadUInt32Value(stream, endian, format),
            TypeCode.Int64 => ReadInt64Value(stream, endian, format),
            TypeCode.UInt64 => ReadUInt64Value(stream, endian, format),
            TypeCode.Single => stream.ReadSingle(endian),
            TypeCode.Double => stream.ReadDouble(endian),
            _ => throw new ScribeSerializationException($"Unsupported type '{codecType.FullName}'."),
        };

        if (!isEnum)
        {
            return value;
        }

        // Enum.ToObject has one overload per underlying type, so dispatch explicitly.
        return Type.GetTypeCode(codecType) switch
        {
            TypeCode.Byte => Enum.ToObject(enumType, (byte)value),
            TypeCode.SByte => Enum.ToObject(enumType, (sbyte)value),
            TypeCode.Int16 => Enum.ToObject(enumType, (short)value),
            TypeCode.UInt16 => Enum.ToObject(enumType, (ushort)value),
            TypeCode.Int32 => Enum.ToObject(enumType, (int)value),
            TypeCode.UInt32 => Enum.ToObject(enumType, (uint)value),
            TypeCode.Int64 => Enum.ToObject(enumType, (long)value),
            TypeCode.UInt64 => Enum.ToObject(enumType, (ulong)value),
            _ => throw new ScribeSerializationException($"Unsupported enum underlying type '{codecType.FullName}'."),
        };
    }

    private static DateTimeOffset ReadDateTimeOffset(IReadContext stream, Endian endian)
    {
        var utcTicks = stream.ReadInt64(endian);
        var minutes = stream.ReadInt16(endian);
        try
        {
            var offset = TimeSpan.FromMinutes(minutes);
            return new DateTimeOffset(utcTicks + offset.Ticks, offset);
        }
        catch (ArgumentOutOfRangeException ex)
        {
            throw new ScribeSerializationException("DateTimeOffset data is out of range.", ex);
        }
    }

    private static decimal ReadDecimal(IReadContext stream, Endian endian)
    {
        var bits = new int[4];
        for (var i = 0; i < bits.Length; i++)
        {
            bits[i] = stream.ReadInt32(endian);
        }

        try
        {
            return new decimal(bits);
        }
        catch (ArgumentException ex)
        {
            throw new ScribeSerializationException("Decimal data is malformed.", ex);
        }
    }

    private static void RequireDefaultFormat(ScribeFormat format, string label, Type codecType)
    {
        if (format != ScribeFormat.Default)
        {
            throw new ScribeSerializationException(
                $"Member '{label}' uses Format.{format}, which is not valid for '{codecType.Name}'.");
        }
    }

    private static void CheckRange(long value, long min, long max, string label)
    {
        if (value < min || value > max)
        {
            throw new ScribeSerializationException(
                $"Member '{label}' value {value} is outside the valid range [{min}, {max}].");
        }
    }
}
