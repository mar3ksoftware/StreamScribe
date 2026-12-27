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
    private static void WriteInt32Value(IWriteContext stream, int value, Endian endian, ScribeFormat format, string label)
    {
        switch (format)
        {
            case ScribeFormat.Default:
                stream.WriteInt32(value, endian);
                break;
            case ScribeFormat.Int24:
                CheckRange(value, -0x800000, 0x7FFFFF, label);
                stream.WriteInt24(value, endian);
                break;
            case ScribeFormat.UInt24:
                CheckRange(value, 0, 0xFFFFFF, label);
                stream.WriteUInt24((uint)value, endian);
                break;
            case ScribeFormat.Int48:
                stream.WriteInt48(value, endian);
                break;
            case ScribeFormat.UInt48:
                CheckRange(value, 0, 0xFFFFFFFFFFFFL, label);
                stream.WriteUInt48((ulong)value, endian);
                break;
            case ScribeFormat.VarInt32:
                stream.WriteVarInt32(value);
                break;
            case ScribeFormat.VarUInt32:
                CheckRange(value, 0, int.MaxValue, label);
                stream.WriteVarUInt32((uint)value);
                break;
            case ScribeFormat.SevenBit:
                stream.Write7BitEncodedInt(value);
                break;
            default:
                throw new ScribeSerializationException($"Member '{label}' uses unknown Format.{format}.");
        }
    }

    private static void WriteUInt32Value(IWriteContext stream, uint value, Endian endian, ScribeFormat format, string label)
    {
        switch (format)
        {
            case ScribeFormat.Default:
                stream.WriteUInt32(value, endian);
                break;
            case ScribeFormat.UInt24:
                CheckRange(value, 0, 0xFFFFFF, label);
                stream.WriteUInt24(value, endian);
                break;
            case ScribeFormat.UInt48:
                stream.WriteUInt48(value, endian);
                break;
            case ScribeFormat.Int48:
                stream.WriteInt48(value, endian);
                break;
            case ScribeFormat.VarUInt32:
                stream.WriteVarUInt32(value);
                break;
            default:
                throw new ScribeSerializationException($"Member '{label}' uses Format.{format}, which is not valid for 'UInt32'.");
        }
    }

    private static void WriteInt64Value(IWriteContext stream, long value, Endian endian, ScribeFormat format, string label)
    {
        switch (format)
        {
            case ScribeFormat.Default:
                stream.WriteInt64(value, endian);
                break;
            case ScribeFormat.Int48:
                CheckRange(value, -0x800000000000L, 0x7FFFFFFFFFFFL, label);
                stream.WriteInt48(value, endian);
                break;
            case ScribeFormat.UInt48:
                CheckRange(value, 0, 0xFFFFFFFFFFFFL, label);
                stream.WriteUInt48((ulong)value, endian);
                break;
            default:
                throw new ScribeSerializationException($"Member '{label}' uses Format.{format}, which is not valid for 'Int64'.");
        }
    }

    private static void WriteUInt64Value(IWriteContext stream, ulong value, Endian endian, ScribeFormat format, string label)
    {
        switch (format)
        {
            case ScribeFormat.Default:
                stream.WriteUInt64(value, endian);
                break;
            case ScribeFormat.UInt48:
                if (value > 0xFFFFFFFFFFFFUL)
                {
                    throw new ScribeSerializationException(
                        $"Member '{label}' value {value} is outside the valid range [0, {0xFFFFFFFFFFFFUL}].");
                }

                stream.WriteUInt48(value, endian);
                break;
            default:
                throw new ScribeSerializationException($"Member '{label}' uses Format.{format}, which is not valid for 'UInt64'.");
        }
    }

    private static int ReadInt32Value(IReadContext stream, Endian endian, ScribeFormat format)
    {
        return format switch
        {
            ScribeFormat.Default => stream.ReadInt32(endian),
            ScribeFormat.Int24 => stream.ReadInt24(endian),
            ScribeFormat.UInt24 => (int)stream.ReadUInt24(endian),
            ScribeFormat.Int48 => (int)stream.ReadInt48(endian),
            ScribeFormat.UInt48 => (int)stream.ReadUInt48(endian),
            ScribeFormat.VarInt32 => stream.ReadVarInt32(),
            ScribeFormat.VarUInt32 => (int)stream.ReadVarUInt32(),
            ScribeFormat.SevenBit => stream.Read7BitEncodedInt(),
            _ => throw new ScribeSerializationException($"Unknown Format.{format}."),
        };
    }

    private static uint ReadUInt32Value(IReadContext stream, Endian endian, ScribeFormat format)
    {
        return format switch
        {
            ScribeFormat.Default => stream.ReadUInt32(endian),
            ScribeFormat.UInt24 => stream.ReadUInt24(endian),
            ScribeFormat.UInt48 => (uint)stream.ReadUInt48(endian),
            ScribeFormat.Int48 => (uint)stream.ReadInt48(endian),
            ScribeFormat.VarUInt32 => stream.ReadVarUInt32(),
            _ => throw new ScribeSerializationException($"Unknown Format.{format}."),
        };
    }

    private static long ReadInt64Value(IReadContext stream, Endian endian, ScribeFormat format)
    {
        return format switch
        {
            ScribeFormat.Default => stream.ReadInt64(endian),
            ScribeFormat.Int48 => stream.ReadInt48(endian),
            ScribeFormat.UInt48 => (long)stream.ReadUInt48(endian),
            _ => throw new ScribeSerializationException($"Unknown Format.{format}."),
        };
    }

    private static ulong ReadUInt64Value(IReadContext stream, Endian endian, ScribeFormat format)
    {
        return format switch
        {
            ScribeFormat.Default => stream.ReadUInt64(endian),
            ScribeFormat.UInt48 => stream.ReadUInt48(endian),
            _ => throw new ScribeSerializationException($"Unknown Format.{format}."),
        };
    }

    private static void WriteCountPrefix(IWriteContext stream, int count, ScribeLengthPrefix prefix, Endian endian, string label)
    {
        switch (prefix)
        {
            case ScribeLengthPrefix.U8:
                if ((uint)count > byte.MaxValue)
                {
                    throw new ScribeSerializationException(
                        $"Member '{label}' has {count} items, which exceeds the U8 length prefix maximum of {byte.MaxValue}.");
                }

                stream.WriteUInt8((byte)count);
                break;
            case ScribeLengthPrefix.U16:
                if ((uint)count > ushort.MaxValue)
                {
                    throw new ScribeSerializationException(
                        $"Member '{label}' has {count} items, which exceeds the U16 length prefix maximum of {ushort.MaxValue}.");
                }

                stream.WriteUInt16((ushort)count, endian);
                break;
            case ScribeLengthPrefix.U32:
                stream.WriteUInt32((uint)count, endian);
                break;
            case ScribeLengthPrefix.VarUInt32:
                stream.WriteVarUInt32((uint)count);
                break;
            default:
                throw new ScribeSerializationException(
                    $"Member '{label}' has no length prefix and no fixed size, so its length cannot be framed.");
        }
    }

    private static int ReadCountPrefix(
        IReadContext stream,
        ScribeLengthPrefix prefix,
        Endian endian,
        ScribeSerializerOptions options,
        string label)
    {
        var count = prefix switch
        {
            ScribeLengthPrefix.U8 => (uint)stream.ReadUInt8(),
            ScribeLengthPrefix.U16 => stream.ReadUInt16(endian),
            ScribeLengthPrefix.U32 => stream.ReadUInt32(endian),
            ScribeLengthPrefix.VarUInt32 => stream.ReadVarUInt32(),
            _ => throw new ScribeSerializationException(
                $"Member '{label}' has no length prefix and no fixed size, so its length cannot be determined."),
        };

        if (count > int.MaxValue)
        {
            throw new ScribeSerializationException(
                $"Member '{label}' declares {count} items, which exceeds the maximum of {int.MaxValue}.");
        }

        CheckLengthLimit((int)count, options, label);
        return (int)count;
    }
}
