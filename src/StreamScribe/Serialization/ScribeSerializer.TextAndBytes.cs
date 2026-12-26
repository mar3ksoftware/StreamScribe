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
    private static Encoding ResolveTextEncoding(ScribeMemberPlan member)
    {
        return member.TextEncoding switch
        {
            ScribeTextEncoding.Utf8 => Encoding.UTF8,
            ScribeTextEncoding.Ascii => Encoding.ASCII,
            ScribeTextEncoding.Latin1 =>
#if STREAMSCRIBE_NETSTANDARD21
                ScribeEncodings.Latin1,
#else
                Encoding.Latin1,
#endif
            ScribeTextEncoding.Utf16 => member.Endian == Endian.Big ? Encoding.BigEndianUnicode : Encoding.Unicode,
            _ => throw new ScribeSerializationException($"Member '{member.Name}' uses unknown TextEncoding.{member.TextEncoding}."),
        };
    }

    private static void WriteStringValue(
        IWriteContext stream,
        string? value,
        ScribeMemberPlan member,
        object container,
        ScribeTypePlan plan)
    {
        value ??= string.Empty;
        var encoding = ResolveTextEncoding(member);

        if (member.FixedLength > 0)
        {
            CheckWriteFixedLength(member.FixedLength, member.Name);
            WriteFixedBytes(stream, encoding.GetBytes(value), member.FixedLength);
            return;
        }

        var payload = encoding.GetBytes(value);
        if (member.CountFromIndex >= 0)
        {
            var expected = CountFromValue(plan.Members[member.CountFromIndex].GetValue(container), member);
            if (payload.Length != expected)
            {
                throw new ScribeSerializationException(
                    $"Member '{member.Name}' has {payload.Length} encoded bytes but count source '{plan.Members[member.CountFromIndex].Name}' declares {expected}.");
            }

            if (payload.Length > 0)
            {
                stream.WriteBytes(payload.AsSpan());
            }

            return;
        }

        WriteLengthPrefixedBytes(stream, payload, member);
    }

    private static void WriteStringElement(IWriteContext stream, string? value, ScribeMemberPlan member)
    {
        value ??= string.Empty;
        var payload = ResolveTextEncoding(member).GetBytes(value);
        WriteLengthPrefixedBytes(stream, payload, member);
    }

    private static void WriteLengthPrefixedBytes(IWriteContext stream, byte[] payload, ScribeMemberPlan member)
    {
        switch (member.Prefix)
        {
            case ScribeLengthPrefix.U8:
                if (payload.Length > byte.MaxValue)
                {
                    throw new ScribeSerializationException(
                        $"Member '{member.Name}' payload of {payload.Length} bytes exceeds the U8 length prefix maximum of {byte.MaxValue} bytes.");
                }

                stream.WriteUInt8((byte)payload.Length);
                break;
            case ScribeLengthPrefix.U16:
                if (payload.Length > ushort.MaxValue)
                {
                    throw new ScribeSerializationException(
                        $"Member '{member.Name}' payload of {payload.Length} bytes exceeds the U16 length prefix maximum of {ushort.MaxValue} bytes.");
                }

                stream.WriteUInt16((ushort)payload.Length, member.Endian);
                break;
            case ScribeLengthPrefix.U32:
                stream.WriteUInt32((uint)payload.Length, member.Endian);
                break;
            case ScribeLengthPrefix.VarUInt32:
                stream.WriteVarUInt32((uint)payload.Length);
                break;
            default:
                throw new ScribeSerializationException(
                    $"Member '{member.Name}' has no length prefix and no fixed size, so it cannot be framed.");
        }

        if (payload.Length > 0)
        {
            stream.WriteBytes(payload.AsSpan());
        }
    }

    private static void WriteFixedBytes(IWriteContext stream, byte[] payload, int fixedLength)
    {
        if (payload.Length > fixedLength)
        {
            // Byte-exact truncation (never splits framing: fixed fields are raw bytes).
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

    private static string ReadStringValue(
        IReadContext stream,
        ScribeMemberPlan member,
        object?[] values,
        ScribeSerializerOptions options)
    {
        var encoding = ResolveTextEncoding(member);
        if (member.FixedLength > 0)
        {
            CheckLengthLimit(member.FixedLength, options, member.Name);
            return DecodeFixedString(stream.ReadBytes(member.FixedLength).ToArray(), member, encoding);
        }

        int length;
        if (member.CountFromIndex >= 0)
        {
            length = CountFromValue(values[member.CountFromIndex], member);
            CheckLengthLimit(length, options, member.Name);
        }
        else
        {
            length = ReadCountPrefix(stream, member.Prefix, member.Endian, options, member.Name);
        }

        if (length == 0)
        {
            return string.Empty;
        }

        return encoding.GetString(stream.ReadBytes(length).ToArray());
    }

    private static string ReadStringElement(
        IReadContext stream,
        ScribeMemberPlan member,
        ScribeSerializerOptions options)
    {
        var length = ReadCountPrefix(stream, member.Prefix, member.Endian, options, member.Name);
        if (length == 0)
        {
            return string.Empty;
        }

        return ResolveTextEncoding(member).GetString(stream.ReadBytes(length).ToArray());
    }

    private static string DecodeFixedString(byte[] bytes, ScribeMemberPlan member, Encoding encoding)
    {
        if (member.TextEncoding == ScribeTextEncoding.Utf16)
        {
            // Cut at the first zero code unit (even index); a lone trailing byte is ignored.
            var end = bytes.Length & ~1;
            for (var i = 0; i + 1 < bytes.Length; i += 2)
            {
                if (bytes[i] == 0 && bytes[i + 1] == 0)
                {
                    end = i;
                    break;
                }
            }

            return end == 0 ? string.Empty : encoding.GetString(bytes, 0, end);
        }

        // 0x00 never appears inside a multi-byte UTF-8 sequence, so the first
        // zero byte safely marks the end of a zero-padded fixed field.
        var cut = Array.IndexOf(bytes, (byte)0);
        if (cut < 0)
        {
            cut = bytes.Length;
        }

        return cut == 0 ? string.Empty : encoding.GetString(bytes, 0, cut);
    }

    private static void WriteBytesValue(
        IWriteContext stream,
        byte[]? value,
        ScribeMemberPlan member,
        object container,
        ScribeTypePlan plan)
    {
        value ??= Array.Empty<byte>();

        if (member.FixedLength > 0)
        {
            CheckWriteFixedLength(member.FixedLength, member.Name);
            WriteFixedBytes(stream, value, member.FixedLength);
            return;
        }

        if (member.CountFromIndex >= 0)
        {
            var expected = CountFromValue(plan.Members[member.CountFromIndex].GetValue(container), member);
            if (value.Length != expected)
            {
                throw new ScribeSerializationException(
                    $"Member '{member.Name}' has {value.Length} bytes but count source '{plan.Members[member.CountFromIndex].Name}' declares {expected}.");
            }

            if (value.Length > 0)
            {
                stream.WriteBytes(value.AsSpan());
            }

            return;
        }

        WriteCountPrefix(stream, value.Length, member.Prefix, member.Endian, member.Name);
        if (value.Length > 0)
        {
            stream.WriteBytes(value.AsSpan());
        }
    }

    private static byte[] ReadBytesValue(
        IReadContext stream,
        ScribeMemberPlan member,
        object?[] values,
        ScribeSerializerOptions options)
    {
        int length;
        if (member.FixedLength > 0)
        {
            length = member.FixedLength;
            CheckLengthLimit(length, options, member.Name);
        }
        else if (member.CountFromIndex >= 0)
        {
            length = CountFromValue(values[member.CountFromIndex], member);
            CheckLengthLimit(length, options, member.Name);
        }
        else
        {
            length = ReadCountPrefix(stream, member.Prefix, member.Endian, options, member.Name);
        }

        if (length == 0)
        {
            return Array.Empty<byte>();
        }

        return stream.ReadBytes(length).ToArray();
    }
}
