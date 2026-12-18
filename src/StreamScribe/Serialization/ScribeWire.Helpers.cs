using StreamScribe.Stream;
using StreamScribe.Stream.Generic;
using System.Buffers;
using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.Runtime.InteropServices;
using System.Text;
namespace StreamScribe.Serialization;

public static partial class ScribeWire
{
    private static void WriteFixedBytes(IWriteContext stream, byte[] payload, int fixedLength)
    {
        if (payload.Length > fixedLength)
        {
            Array.Resize(ref payload, fixedLength);
        }
        else if (payload.Length < fixedLength)
        {
            var padded = new byte[fixedLength];
            Buffer.BlockCopy(payload, 0, padded, 0, payload.Length);
            payload = padded;
        }

        if (payload.Length > 0)
        {
            stream.WriteBytes(payload.AsSpan());
        }
    }

    private static string DecodeFixedString(byte[] bytes, ScribeTextEncoding encoding, Endian endian)
    {
        if (encoding == ScribeTextEncoding.Utf16)
        {
            var runtimeEncoding = endian == Endian.Big ? Encoding.BigEndianUnicode : Encoding.Unicode;
            var end = bytes.Length & ~1;
            for (var i = 0; i + 1 < bytes.Length; i += 2)
            {
                if (bytes[i] == 0 && bytes[i + 1] == 0)
                {
                    end = i;
                    break;
                }
            }

            return end == 0 ? string.Empty : runtimeEncoding.GetString(bytes, 0, end);
        }

        var cut = Array.IndexOf(bytes, (byte)0);
        if (cut < 0)
        {
            cut = bytes.Length;
        }

        return cut == 0 ? string.Empty : ResolveEncoding(encoding, endian).GetString(bytes, 0, cut);
    }

    private static void CheckWriteFixedLength(int fixedLength, string label)
    {
        if (fixedLength > ScribeSerializerOptions.Default.MaxArrayLength)
        {
            throw new ScribeSerializationException(
                $"Member '{label}' fixed size {fixedLength} exceeds the configured maximum of {ScribeSerializerOptions.Default.MaxArrayLength}.");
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

    private static void CheckRange(ulong value, ulong min, ulong max, string label)
    {
        if (value < min || value > max)
        {
            throw new ScribeSerializationException(
                $"Member '{label}' value {value} is outside the valid range [{min}, {max}].");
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
}
