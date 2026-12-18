using StreamScribe.Stream;
using StreamScribe.Stream.Generic;

using System.Buffers;
using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.Runtime.InteropServices;
using System.Text;

namespace StreamScribe.Serialization;

/// <summary>
/// Member-level read/write primitives for attribute-driven serialization.
/// </summary>
/// <remarks>
/// <para>
/// This is the shared backend for <see cref="ScribeSerializer"/>-style reflection
/// plans and for the Roslyn source generator's emitted
/// <c>ScribeWriteTo</c>/<c>ScribeReadFrom</c> methods: generated code calls these
/// helpers instead of duplicating framing, validation and codec logic, so both
/// paths stay byte-identical by construction.
/// </para>
/// <para>
/// All methods throw <see cref="ScribeSerializationException"/> for model or
/// consistency problems, <see cref="EndOfStreamException"/> for truncated input
/// and <see cref="FormatException"/> for malformed variable-length data, matching
/// <see cref="ScribeSerializer"/>.
/// </para>
/// </remarks>
public static class ScribeWire
{
    private static readonly ConcurrentDictionary<Type, IScribeConverter> ConverterCache = new();

    /// <summary>
    /// Enforces the configured maximum deserialization depth.
    /// </summary>
    /// <param name="options">Safety limits, or <c>null</c> for <see cref="ScribeSerializerOptions.Default"/>.</param>
    /// <param name="depth">The current nesting depth.</param>
    /// <param name="label">The member or type being entered, used in the error message.</param>
    /// <exception cref="ScribeSerializationException">The depth exceeds the configured maximum.</exception>
    public static void EnterDepth(ScribeSerializerOptions? options, int depth, string label)
    {
        options ??= ScribeSerializerOptions.Default;
        if (depth > options.MaxDepth)
        {
            throw new ScribeSerializationException(
                $"Maximum deserialization depth {options.MaxDepth} exceeded at '{label}'. The data is nested deeper than allowed.");
        }
    }

    /// <summary>
    /// Enforces the configured maximum for one length-prefixed or fixed-size read.
    /// </summary>
    /// <param name="length">The declared item or byte count.</param>
    /// <param name="options">Safety limits, or <c>null</c> for <see cref="ScribeSerializerOptions.Default"/>.</param>
    /// <param name="label">The member being read, used in the error message.</param>
    /// <exception cref="ScribeSerializationException">The length exceeds the configured maximum.</exception>
    public static void CheckLengthLimit(int length, ScribeSerializerOptions? options, string label)
    {
        options ??= ScribeSerializerOptions.Default;
        if (length > options.MaxArrayLength)
        {
            throw new ScribeSerializationException(
                $"Member '{label}' declares {length} items, which exceeds the configured maximum of {options.MaxArrayLength}. Pass a larger ScribeSerializerOptions.MaxArrayLength to accept it.");
        }
    }

    /// <summary>
    /// Converts a <c>CountFrom</c> source value to an element or byte count.
    /// </summary>
    /// <param name="raw">The source member value (any integral type or enum).</param>
    /// <param name="label">The member using the count, used in error messages.</param>
    /// <returns>The count as an <c>int</c>.</returns>
    /// <exception cref="ScribeSerializationException">The value is null, non-integral, negative, or too large.</exception>
    public static int ToCount(object? raw, string label)
    {
        if (raw is null)
        {
            throw new ScribeSerializationException(
                $"Member '{label}' count source is null.");
        }

        // Type.GetTypeCode unwraps enums to their underlying type.
        switch (Type.GetTypeCode(raw.GetType()))
        {
            case TypeCode.SByte:
            case TypeCode.Int16:
            case TypeCode.Int32:
            case TypeCode.Int64:
                var signed = Convert.ToInt64(raw);
                if (signed < 0 || signed > int.MaxValue)
                {
                    throw new ScribeSerializationException(
                        $"Member '{label}' count source value {signed} is outside the valid range [0, {int.MaxValue}].");
                }

                return (int)signed;
            case TypeCode.Byte:
            case TypeCode.UInt16:
            case TypeCode.UInt32:
            case TypeCode.UInt64:
                var unsigned = Convert.ToUInt64(raw);
                if (unsigned > int.MaxValue)
                {
                    throw new ScribeSerializationException(
                        $"Member '{label}' count source value {unsigned} exceeds the maximum of {int.MaxValue}.");
                }

                return (int)unsigned;
            default:
                throw new ScribeSerializationException(
                    $"Member '{label}' count source has unsupported type '{raw.GetType().FullName}'. It must be an integral member.");
        }
    }

    /// <summary>
    /// Writes a collection element count (or byte length) with the given framing.
    /// </summary>
    /// <param name="stream">The stream to write to.</param>
    /// <param name="count">The count to frame.</param>
    /// <param name="prefix">The framing style.</param>
    /// <param name="endian">Byte order for multi-byte prefixes.</param>
    /// <param name="label">The member being written, used in error messages.</param>
    /// <exception cref="ScribeSerializationException">The prefix is <c>None</c> or the count exceeds a fixed prefix range.</exception>
    public static void WriteCountPrefix(IWriteContext stream, int count, ScribeLengthPrefix prefix, Endian endian, string label)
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

    /// <summary>
    /// Reads a collection element count (or byte length) with the given framing.
    /// </summary>
    /// <param name="stream">The stream to read from.</param>
    /// <param name="prefix">The framing style.</param>
    /// <param name="endian">Byte order for multi-byte prefixes.</param>
    /// <param name="options">Safety limits, or <c>null</c> for <see cref="ScribeSerializerOptions.Default"/>.</param>
    /// <param name="label">The member being read, used in error messages.</param>
    /// <returns>The declared count.</returns>
    /// <exception cref="ScribeSerializationException">The count exceeds the configured maximum.</exception>
    /// <exception cref="EndOfStreamException">The stream ends before the prefix is complete.</exception>
    /// <exception cref="FormatException">Variable-length prefix data is malformed.</exception>
    public static int ReadCountPrefix(IReadContext stream, ScribeLengthPrefix prefix, Endian endian, ScribeSerializerOptions? options, string label)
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

    /// <summary>
    /// Writes a <c>string</c> member: fixed-size, <c>CountFrom</c>, or length-prefixed.
    /// </summary>
    /// <param name="stream">The stream to write to.</param>
    /// <param name="value"><c>null</c> is written as empty.</param>
    /// <param name="endian">Byte order for multi-byte prefixes (and UTF-16).</param>
    /// <param name="prefix">The framing style (ignored for fixed-size and <c>CountFrom</c> modes).</param>
    /// <param name="fixedLength">Exact encoded byte count when greater than zero.</param>
    /// <param name="encoding">The character encoding.</param>
    /// <param name="expectedCount">The <c>CountFrom</c> byte count, or -1 for framed modes.</param>
    /// <param name="label">The member being written, used in error messages.</param>
    /// <exception cref="ScribeSerializationException">The payload does not match the fixed or expected size.</exception>
    public static void WriteString(
        IWriteContext stream,
        string? value,
        Endian endian,
        ScribeLengthPrefix prefix,
        int fixedLength,
        ScribeTextEncoding encoding,
        int expectedCount,
        string label)
    {
        value ??= string.Empty;
        var runtimeEncoding = ResolveEncoding(encoding, endian);

        if (fixedLength > 0)
        {
            CheckWriteFixedLength(fixedLength, label);
            WriteFixedBytes(stream, runtimeEncoding.GetBytes(value), fixedLength);
            return;
        }

        if (expectedCount >= 0)
        {
            var payload = runtimeEncoding.GetBytes(value);
            if (payload.Length != expectedCount)
            {
                throw new ScribeSerializationException(
                    $"Member '{label}' has {payload.Length} encoded bytes but the count source declares {expectedCount}.");
            }

            if (payload.Length > 0)
            {
                stream.WriteBytes(payload.AsSpan());
            }

            return;
        }

        if (encoding == ScribeTextEncoding.Utf8)
        {
            // Framed UTF-8 fast path: exact byte count for the prefix, then
            // encode directly into the destination span (no heap payload).
            var byteCount = Encoding.UTF8.GetByteCount(value);
            WriteLengthPrefix(stream, byteCount, prefix, endian, label);
            WriteUtf8PayloadDirect(stream, value, byteCount);
            return;
        }

        var framedPayload = runtimeEncoding.GetBytes(value);
        WriteLengthPrefixedBytes(stream, framedPayload, prefix, endian, label);
    }

    /// <summary>
    /// Reads a <c>string</c> member: fixed-size, <c>CountFrom</c>, or length-prefixed.
    /// </summary>
    /// <param name="stream">The stream to read from.</param>
    /// <param name="endian">Byte order for multi-byte prefixes (and UTF-16).</param>
    /// <param name="prefix">The framing style (ignored for fixed-size and <c>CountFrom</c> modes).</param>
    /// <param name="fixedLength">Exact encoded byte count when greater than zero.</param>
    /// <param name="encoding">The character encoding.</param>
    /// <param name="options">Safety limits, or <c>null</c> for <see cref="ScribeSerializerOptions.Default"/>.</param>
    /// <param name="countFrom">The <c>CountFrom</c> byte count, or -1 for framed modes.</param>
    /// <param name="label">The member being read, used in error messages.</param>
    /// <returns>The decoded string.</returns>
    /// <exception cref="ScribeSerializationException">A declared size exceeds the configured maximum.</exception>
    /// <exception cref="EndOfStreamException">The stream ends before the value is complete.</exception>
    public static string ReadString(
        IReadContext stream,
        Endian endian,
        ScribeLengthPrefix prefix,
        int fixedLength,
        ScribeTextEncoding encoding,
        ScribeSerializerOptions? options,
        int countFrom,
        string label)
    {
        var runtimeEncoding = ResolveEncoding(encoding, endian);
        if (fixedLength > 0)
        {
            CheckLengthLimit(fixedLength, options, label);
            return DecodeFixedString(stream.ReadBytes(fixedLength).ToArray(), encoding, endian);
        }

        int length;
        if (countFrom >= 0)
        {
            length = countFrom;
            CheckLengthLimit(length, options, label);
        }
        else
        {
            length = ReadCountPrefix(stream, prefix, endian, options, label);
        }

        if (length == 0)
        {
            return string.Empty;
        }

        return stream is MemoryReadContext memory
            ? runtimeEncoding.GetString(memory.ReadSpanExact(length))
            : runtimeEncoding.GetString(stream.ReadBytes(length).ToArray());
    }

    /// <summary>
    /// Writes one <c>string</c> collection element (always length-prefixed).
    /// </summary>
    /// <param name="stream">The stream to write to.</param>
    /// <param name="value"><c>null</c> is written as empty.</param>
    /// <param name="endian">Byte order for multi-byte prefixes (and UTF-16).</param>
    /// <param name="prefix">The per-element framing style.</param>
    /// <param name="encoding">The character encoding.</param>
    /// <param name="label">The owning member, used in error messages.</param>
    public static void WriteStringElement(
        IWriteContext stream,
        string? value,
        Endian endian,
        ScribeLengthPrefix prefix,
        ScribeTextEncoding encoding,
        string label)
    {
        value ??= string.Empty;
        if (encoding == ScribeTextEncoding.Utf8)
        {
            var byteCount = Encoding.UTF8.GetByteCount(value);
            WriteLengthPrefix(stream, byteCount, prefix, endian, label);
            WriteUtf8PayloadDirect(stream, value, byteCount);
            return;
        }

        var payload = ResolveEncoding(encoding, endian).GetBytes(value);
        WriteLengthPrefixedBytes(stream, payload, prefix, endian, label);
    }

    /// <summary>
    /// Reads one <c>string</c> collection element (always length-prefixed).
    /// </summary>
    /// <param name="stream">The stream to read from.</param>
    /// <param name="endian">Byte order for multi-byte prefixes (and UTF-16).</param>
    /// <param name="prefix">The per-element framing style.</param>
    /// <param name="encoding">The character encoding.</param>
    /// <param name="options">Safety limits, or <c>null</c> for <see cref="ScribeSerializerOptions.Default"/>.</param>
    /// <param name="label">The owning member, used in error messages.</param>
    /// <returns>The decoded string.</returns>
    public static string ReadStringElement(
        IReadContext stream,
        Endian endian,
        ScribeLengthPrefix prefix,
        ScribeTextEncoding encoding,
        ScribeSerializerOptions? options,
        string label)
    {
        var length = ReadCountPrefix(stream, prefix, endian, options, label);
        if (length == 0)
        {
            return string.Empty;
        }

        return stream is MemoryReadContext memory
            ? ResolveEncoding(encoding, endian).GetString(memory.ReadSpanExact(length))
            : ResolveEncoding(encoding, endian).GetString(stream.ReadBytes(length).ToArray());
    }

    /// <summary>
    /// Writes a <c>byte[]</c> member: fixed-size, <c>CountFrom</c>, or length-prefixed.
    /// </summary>
    /// <param name="stream">The stream to write to.</param>
    /// <param name="value"><c>null</c> is written as empty.</param>
    /// <param name="endian">Byte order for multi-byte prefixes.</param>
    /// <param name="prefix">The framing style (ignored for fixed-size and <c>CountFrom</c> modes).</param>
    /// <param name="fixedLength">Exact byte count when greater than zero.</param>
    /// <param name="expectedCount">The <c>CountFrom</c> byte count, or -1 for framed modes.</param>
    /// <param name="label">The member being written, used in error messages.</param>
    /// <exception cref="ScribeSerializationException">The payload does not match the fixed or expected size.</exception>
    public static void WriteBytes(
        IWriteContext stream,
        byte[]? value,
        Endian endian,
        ScribeLengthPrefix prefix,
        int fixedLength,
        int expectedCount,
        string label)
    {
        value ??= Array.Empty<byte>();

        if (fixedLength > 0)
        {
            CheckWriteFixedLength(fixedLength, label);
            WriteFixedBytes(stream, value, fixedLength);
            return;
        }

        if (expectedCount >= 0)
        {
            if (value.Length != expectedCount)
            {
                throw new ScribeSerializationException(
                    $"Member '{label}' has {value.Length} bytes but the count source declares {expectedCount}.");
            }

            if (value.Length > 0)
            {
                stream.WriteBytes(value.AsSpan());
            }

            return;
        }

        WriteCountPrefix(stream, value.Length, prefix, endian, label);
        if (value.Length > 0)
        {
            stream.WriteBytes(value.AsSpan());
        }
    }

    /// <summary>
    /// Reads a <c>byte[]</c> member: fixed-size, <c>CountFrom</c>, or length-prefixed.
    /// </summary>
    /// <param name="stream">The stream to read from.</param>
    /// <param name="endian">Byte order for multi-byte prefixes.</param>
    /// <param name="prefix">The framing style (ignored for fixed-size and <c>CountFrom</c> modes).</param>
    /// <param name="fixedLength">Exact byte count when greater than zero.</param>
    /// <param name="options">Safety limits, or <c>null</c> for <see cref="ScribeSerializerOptions.Default"/>.</param>
    /// <param name="countFrom">The <c>CountFrom</c> byte count, or -1 for framed modes.</param>
    /// <param name="label">The member being read, used in error messages.</param>
    /// <returns>The decoded bytes.</returns>
    /// <exception cref="ScribeSerializationException">A declared size exceeds the configured maximum.</exception>
    /// <exception cref="EndOfStreamException">The stream ends before the value is complete.</exception>
    public static byte[] ReadBytes(
        IReadContext stream,
        Endian endian,
        ScribeLengthPrefix prefix,
        int fixedLength,
        ScribeSerializerOptions? options,
        int countFrom,
        string label)
    {
        int length;
        if (fixedLength > 0)
        {
            length = fixedLength;
            CheckLengthLimit(length, options, label);
        }
        else if (countFrom >= 0)
        {
            length = countFrom;
            CheckLengthLimit(length, options, label);
        }
        else
        {
            length = ReadCountPrefix(stream, prefix, endian, options, label);
        }

        if (length == 0)
        {
            return Array.Empty<byte>();
        }

        return stream.ReadBytes(length).ToArray();
    }

    /// <summary>
    /// Writes an <c>int</c> member honoring <see cref="ScribeFormat"/>.
    /// </summary>
    /// <param name="stream">The stream to write to.</param>
    /// <param name="value">The value to write.</param>
    /// <param name="endian">The byte order.</param>
    /// <param name="format">The integer packing.</param>
    /// <param name="label">The member being written, used in error messages.</param>
    /// <exception cref="ScribeSerializationException">The value does not fit the packing, or the packing is invalid for <c>int</c>.</exception>
    public static void WriteInt32(IWriteContext stream, int value, Endian endian, ScribeFormat format, string label)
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

    /// <summary>
    /// Reads an <c>int</c> member honoring <see cref="ScribeFormat"/>.
    /// </summary>
    /// <param name="stream">The stream to read from.</param>
    /// <param name="endian">The byte order.</param>
    /// <param name="format">The integer packing.</param>
    /// <returns>The decoded value.</returns>
    /// <exception cref="ScribeSerializationException">The packing is unknown.</exception>
    /// <exception cref="EndOfStreamException">The stream ends before the value is complete.</exception>
    /// <exception cref="FormatException">Variable-length data is malformed.</exception>
    public static int ReadInt32(IReadContext stream, Endian endian, ScribeFormat format)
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
            _ => throw new ScribeSerializationException($"Unknown Format.{format}."),
        };
    }

    /// <summary>
    /// Writes a <c>uint</c> member honoring <see cref="ScribeFormat"/>.
    /// </summary>
    /// <param name="stream">The stream to write to.</param>
    /// <param name="value">The value to write.</param>
    /// <param name="endian">The byte order.</param>
    /// <param name="format">The integer packing.</param>
    /// <param name="label">The member being written, used in error messages.</param>
    /// <exception cref="ScribeSerializationException">The value does not fit the packing, or the packing is invalid for <c>uint</c>.</exception>
    public static void WriteUInt32(IWriteContext stream, uint value, Endian endian, ScribeFormat format, string label)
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

    /// <summary>
    /// Reads a <c>uint</c> member honoring <see cref="ScribeFormat"/>.
    /// </summary>
    /// <param name="stream">The stream to read from.</param>
    /// <param name="endian">The byte order.</param>
    /// <param name="format">The integer packing.</param>
    /// <returns>The decoded value.</returns>
    /// <exception cref="ScribeSerializationException">The packing is unknown or invalid for <c>uint</c>.</exception>
    /// <exception cref="EndOfStreamException">The stream ends before the value is complete.</exception>
    /// <exception cref="FormatException">Variable-length data is malformed.</exception>
    public static uint ReadUInt32(IReadContext stream, Endian endian, ScribeFormat format)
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

    /// <summary>
    /// Writes a <c>long</c> member honoring <see cref="ScribeFormat"/>.
    /// </summary>
    /// <param name="stream">The stream to write to.</param>
    /// <param name="value">The value to write.</param>
    /// <param name="endian">The byte order.</param>
    /// <param name="format">The integer packing.</param>
    /// <param name="label">The member being written, used in error messages.</param>
    /// <exception cref="ScribeSerializationException">The value does not fit the packing, or the packing is invalid for <c>long</c>.</exception>
    public static void WriteInt64(IWriteContext stream, long value, Endian endian, ScribeFormat format, string label)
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

    /// <summary>
    /// Reads a <c>long</c> member honoring <see cref="ScribeFormat"/>.
    /// </summary>
    /// <param name="stream">The stream to read from.</param>
    /// <param name="endian">The byte order.</param>
    /// <param name="format">The integer packing.</param>
    /// <returns>The decoded value.</returns>
    /// <exception cref="ScribeSerializationException">The packing is unknown or invalid for <c>long</c>.</exception>
    /// <exception cref="EndOfStreamException">The stream ends before the value is complete.</exception>
    public static long ReadInt64(IReadContext stream, Endian endian, ScribeFormat format)
    {
        return format switch
        {
            ScribeFormat.Default => stream.ReadInt64(endian),
            ScribeFormat.Int48 => stream.ReadInt48(endian),
            ScribeFormat.UInt48 => (long)stream.ReadUInt48(endian),
            _ => throw new ScribeSerializationException($"Unknown Format.{format}."),
        };
    }

    /// <summary>
    /// Writes a <c>ulong</c> member honoring <see cref="ScribeFormat"/>.
    /// </summary>
    /// <param name="stream">The stream to write to.</param>
    /// <param name="value">The value to write.</param>
    /// <param name="endian">The byte order.</param>
    /// <param name="format">The integer packing.</param>
    /// <param name="label">The member being written, used in error messages.</param>
    /// <exception cref="ScribeSerializationException">The value does not fit the packing, or the packing is invalid for <c>ulong</c>.</exception>
    public static void WriteUInt64(IWriteContext stream, ulong value, Endian endian, ScribeFormat format, string label)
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

    /// <summary>
    /// Reads a <c>ulong</c> member honoring <see cref="ScribeFormat"/>.
    /// </summary>
    /// <param name="stream">The stream to read from.</param>
    /// <param name="endian">The byte order.</param>
    /// <param name="format">The integer packing.</param>
    /// <returns>The decoded value.</returns>
    /// <exception cref="ScribeSerializationException">The packing is unknown or invalid for <c>ulong</c>.</exception>
    /// <exception cref="EndOfStreamException">The stream ends before the value is complete.</exception>
    public static ulong ReadUInt64(IReadContext stream, Endian endian, ScribeFormat format)
    {
        return format switch
        {
            ScribeFormat.Default => stream.ReadUInt64(endian),
            ScribeFormat.UInt48 => stream.ReadUInt48(endian),
            _ => throw new ScribeSerializationException($"Unknown Format.{format}."),
        };
    }

    /// <summary>
    /// Writes a <c>DateTimeOffset</c> member as UTC ticks plus offset minutes.
    /// </summary>
    /// <param name="stream">The stream to write to.</param>
    /// <param name="value">The value to write.</param>
    /// <param name="endian">The byte order.</param>
    public static void WriteDateTimeOffset(IWriteContext stream, DateTimeOffset value, Endian endian)
    {
        var minutes = (int)(value.Offset.Ticks / TimeSpan.TicksPerMinute);
        stream.WriteInt64(value.UtcTicks, endian);
        stream.WriteInt16((short)minutes, endian);
    }

    /// <summary>
    /// Reads a <c>DateTimeOffset</c> member written by <see cref="WriteDateTimeOffset"/>.
    /// </summary>
    /// <param name="stream">The stream to read from.</param>
    /// <param name="endian">The byte order.</param>
    /// <returns>The decoded value.</returns>
    /// <exception cref="ScribeSerializationException">The data is out of range.</exception>
    /// <exception cref="EndOfStreamException">The stream ends before the value is complete.</exception>
    public static DateTimeOffset ReadDateTimeOffset(IReadContext stream, Endian endian)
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

    /// <summary>
    /// Writes a <c>decimal</c> member as four 32-bit words.
    /// </summary>
    /// <param name="stream">The stream to write to.</param>
    /// <param name="value">The value to write.</param>
    /// <param name="endian">The byte order.</param>
    public static void WriteDecimal(IWriteContext stream, decimal value, Endian endian)
    {
        foreach (var bits in decimal.GetBits(value))
        {
            stream.WriteInt32(bits, endian);
        }
    }

    /// <summary>
    /// Reads a <c>decimal</c> member written by <see cref="WriteDecimal"/>.
    /// </summary>
    /// <param name="stream">The stream to read from.</param>
    /// <param name="endian">The byte order.</param>
    /// <returns>The decoded value.</returns>
    /// <exception cref="ScribeSerializationException">The data is malformed.</exception>
    /// <exception cref="EndOfStreamException">The stream ends before the value is complete.</exception>
    public static decimal ReadDecimal(IReadContext stream, Endian endian)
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

    /// <summary>
    /// Writes a member through a custom <see cref="IScribeConverter"/>.
    /// </summary>
    /// <param name="stream">The stream to write to.</param>
    /// <param name="value">The member value.</param>
    /// <param name="endian">The member's resolved endianness.</param>
    /// <param name="converterType">The concrete converter type.</param>
    /// <param name="memberType">The exact member type; must match the converter's <see cref="IScribeConverter.ValueType"/>.</param>
    /// <param name="label">The member being written, used in error messages.</param>
    /// <exception cref="ScribeSerializationException">The converter is unusable or its value type mismatches.</exception>
    public static void WriteConverted(
        IWriteContext stream,
        object? value,
        Endian endian,
        Type converterType,
        Type memberType,
        string label)
    {
        GetConverter(converterType, memberType, label).Write(stream, value, new ScribeFieldAttribute(), endian);
    }

    /// <summary>
    /// Reads a member through a custom <see cref="IScribeConverter"/>.
    /// </summary>
    /// <param name="stream">The stream to read from.</param>
    /// <param name="endian">The member's resolved endianness.</param>
    /// <param name="converterType">The concrete converter type.</param>
    /// <param name="memberType">The exact member type; must match the converter's <see cref="IScribeConverter.ValueType"/>.</param>
    /// <param name="label">The member being read, used in error messages.</param>
    /// <returns>The decoded member value.</returns>
    /// <exception cref="ScribeSerializationException">The converter is unusable or its value type mismatches.</exception>
    /// <exception cref="EndOfStreamException">The stream ends before the value is complete.</exception>
    public static object? ReadConverted(
        IReadContext stream,
        Endian endian,
        Type converterType,
        Type memberType,
        string label)
    {
        return GetConverter(converterType, memberType, label).Read(stream, new ScribeFieldAttribute(), endian);
    }

    /// <summary>
    /// Writes a member through a named inline converter from the
    /// <see cref="ScribeConverters"/> registry.
    /// </summary>
    /// <param name="stream">The stream to write to.</param>
    /// <param name="value">The member value.</param>
    /// <param name="endian">The member's resolved endianness.</param>
    /// <param name="converterName">The name passed to <see cref="ScribeConverters.Register{T}"/>.</param>
    /// <param name="memberType">The exact member type; must match the registered <c>T</c>.</param>
    /// <param name="label">The member being written, used in error messages.</param>
    /// <exception cref="ScribeSerializationException">The name is unknown or its member type mismatches.</exception>
    public static void WriteConvertedNamed(
        IWriteContext stream,
        object? value,
        Endian endian,
        string converterName,
        Type memberType,
        string label)
    {
        WriteConvertedNamed(stream, value, endian, converterName, memberType, label, new ScribeFieldAttribute());
    }

    /// <summary>
    /// Writes a member through a named inline converter from the
    /// <see cref="ScribeConverters"/> registry.
    /// </summary>
    /// <param name="stream">The stream to write to.</param>
    /// <param name="value">The member value.</param>
    /// <param name="endian">The member's resolved endianness.</param>
    /// <param name="converterName">The name passed to <see cref="ScribeConverters.Register{T}"/>.</param>
    /// <param name="memberType">The exact member type; must match the registered <c>T</c>.</param>
    /// <param name="label">The member being written, used in error messages.</param>
    /// <param name="field">The declared field options passed to the converter.</param>
    /// <exception cref="ScribeSerializationException">The name is unknown or its member type mismatches.</exception>
    public static void WriteConvertedNamed(
        IWriteContext stream,
        object? value,
        Endian endian,
        string converterName,
        Type memberType,
        string label,
        ScribeFieldAttribute field)
    {
        ScribeConverters.Resolve(converterName, memberType, label).Write(stream, value, field, endian);
    }

    /// <summary>
    /// Reads a member through a named inline converter from the
    /// <see cref="ScribeConverters"/> registry.
    /// </summary>
    /// <param name="stream">The stream to read from.</param>
    /// <param name="endian">The member's resolved endianness.</param>
    /// <param name="converterName">The name passed to <see cref="ScribeConverters.Register{T}"/>.</param>
    /// <param name="memberType">The exact member type; must match the registered <c>T</c>.</param>
    /// <param name="label">The member being read, used in error messages.</param>
    /// <returns>The decoded member value.</returns>
    /// <exception cref="ScribeSerializationException">The name is unknown or its member type mismatches.</exception>
    /// <exception cref="EndOfStreamException">The stream ends before the value is complete.</exception>
    public static object? ReadConvertedNamed(
        IReadContext stream,
        Endian endian,
        string converterName,
        Type memberType,
        string label)
    {
        return ReadConvertedNamed(stream, endian, converterName, memberType, label, new ScribeFieldAttribute());
    }

    /// <summary>
    /// Reads a member through a named inline converter from the
    /// <see cref="ScribeConverters"/> registry.
    /// </summary>
    /// <param name="stream">The stream to read from.</param>
    /// <param name="endian">The member's resolved endianness.</param>
    /// <param name="converterName">The name passed to <see cref="ScribeConverters.Register{T}"/>.</param>
    /// <param name="memberType">The exact member type; must match the registered <c>T</c>.</param>
    /// <param name="label">The member being read, used in error messages.</param>
    /// <returns>The decoded member value.</returns>
    /// <param name="field">The declared field options passed to the converter.</param>
    /// <exception cref="ScribeSerializationException">The name is unknown or its member type mismatches.</exception>
    /// <exception cref="EndOfStreamException">The stream ends before the value is complete.</exception>
    public static object? ReadConvertedNamed(
        IReadContext stream,
        Endian endian,
        string converterName,
        Type memberType,
        string label,
        ScribeFieldAttribute field)
    {
        return ScribeConverters.Resolve(converterName, memberType, label).Read(stream, field, endian);
    }

    /// <summary>
    /// Packs one bit field value for OR-ing into its storage unit at the caller's offset.
    /// </summary>
    /// <param name="value">The member value (integral, <c>bool</c> or enum).</param>
    /// <param name="codecType">The underlying codec type.</param>
    /// <param name="isEnum">Whether the member is an enum.</param>
    /// <param name="bitWidth">The field width in bits.</param>
    /// <param name="label">The member being written, used in error messages.</param>
    /// <returns>The masked, right-aligned field bits.</returns>
    /// <exception cref="ScribeSerializationException">The value does not fit the field.</exception>
    public static ulong EncodeBits(object? value, Type codecType, bool isEnum, int bitWidth, string label)
    {
        if (value is null)
        {
            throw new ScribeSerializationException($"Member '{label}' is null.");
        }

        if (isEnum)
        {
            value = Convert.ChangeType(value, codecType);
        }

        var mask = BitPack.MaskUInt64(bitWidth);

        if (codecType == typeof(bool))
        {
            return (bool)value ? 1UL : 0UL;
        }

        if (IsSignedIntegral(codecType))
        {
            var signed = Convert.ToInt64(value);
            if (bitWidth < 64)
            {
                var min = -(1L << (bitWidth - 1));
                var max = (1L << (bitWidth - 1)) - 1;
                if (signed < min || signed > max)
                {
                    throw new ScribeSerializationException(
                        $"Member '{label}' value {signed} does not fit in the signed {bitWidth}-bit field range [{min}, {max}].");
                }
            }

            return ((ulong)signed) & mask;
        }
        else
        {
            var unsigned = Convert.ToUInt64(value);
            if ((unsigned & ~mask) != 0)
            {
                throw new ScribeSerializationException(
                    $"Member '{label}' value {unsigned} does not fit in the {bitWidth}-bit field.");
            }

            return unsigned;
        }
    }

    /// <summary>
    /// Extracts one bit field value from its packed storage unit.
    /// </summary>
    /// <param name="packed">The packed storage unit.</param>
    /// <param name="bitOffset">The field offset from the least significant bit.</param>
    /// <param name="bitWidth">The field width in bits.</param>
    /// <param name="codecType">The underlying codec type.</param>
    /// <param name="isEnum">Whether the member is an enum.</param>
    /// <param name="memberType">The member type to convert to.</param>
    /// <param name="label">The member being read, used in error messages.</param>
    /// <returns>The decoded member value.</returns>
    /// <exception cref="ScribeSerializationException">The codec type is unsupported.</exception>
    public static object DecodeBits(
        ulong packed,
        int bitOffset,
        int bitWidth,
        Type codecType,
        bool isEnum,
        Type memberType,
        string label)
    {
        var mask = BitPack.MaskUInt64(bitWidth);
        var field = (packed >> bitOffset) & mask;

        if (codecType == typeof(bool))
        {
            return field != 0;
        }

        if (IsSignedIntegral(codecType))
        {
            long value;
            if (bitWidth < 64 && (field & ((ulong)1 << (bitWidth - 1))) != 0)
            {
                value = (long)(field | ~mask);
            }
            else
            {
                value = (long)field;
            }

            if (isEnum)
            {
                return EnumFromSigned(memberType, codecType, value);
            }

            return Convert.ChangeType(value, memberType);
        }
        else
        {
            if (isEnum)
            {
                return EnumFromUnsigned(memberType, codecType, field);
            }

            return Convert.ChangeType(field, memberType);
        }
    }

    /// <summary>
    /// Reads one packed bit group storage unit.
    /// </summary>
    /// <param name="stream">The stream to read from.</param>
    /// <param name="storageBits">The unit size: 8, 16, 32 or 64.</param>
    /// <param name="endian">The byte order.</param>
    /// <returns>The packed unit.</returns>
    /// <exception cref="ScribeSerializationException">The storage size is unknown.</exception>
    /// <exception cref="EndOfStreamException">The stream ends before the unit is complete.</exception>
    public static ulong ReadBitUnit(IReadContext stream, int storageBits, Endian endian)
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

    /// <summary>
    /// Writes one packed bit group storage unit.
    /// </summary>
    /// <param name="stream">The stream to write to.</param>
    /// <param name="value">The packed unit.</param>
    /// <param name="storageBits">The unit size: 8, 16, 32 or 64.</param>
    /// <param name="endian">The byte order.</param>
    /// <exception cref="ScribeSerializationException">The storage size is unknown.</exception>
    public static void WriteBitUnit(IWriteContext stream, ulong value, int storageBits, Endian endian)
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

    private static IScribeConverter GetConverter(Type converterType, Type memberType, string label)
    {
        var converter = ConverterCache.GetOrAdd(converterType, static t =>
        {
            if (t is null || !typeof(IScribeConverter).IsAssignableFrom(t) || t.IsAbstract || t.IsInterface)
            {
                throw new ScribeSerializationException(
                    $"Converter '{t?.FullName}' must be a concrete type implementing IScribeConverter.");
            }

            try
            {
                return (IScribeConverter)Activator.CreateInstance(t, nonPublic: true)!;
            }
            catch (Exception ex)
            {
                throw new ScribeSerializationException(
                    $"Converter '{t.FullName}' needs a parameterless constructor (it may be private).", ex);
            }
        });

        if (converter.ValueType != memberType)
        {
            throw new ScribeSerializationException(
                $"Member '{label}' has type '{memberType.FullName}' but converter '{converterType.FullName}' handles '{converter.ValueType.FullName}'. They must match exactly.");
        }

        return converter;
    }

    private static Encoding ResolveEncoding(ScribeTextEncoding encoding, Endian endian)
    {
        return encoding switch
        {
            ScribeTextEncoding.Utf8 => Encoding.UTF8,
            ScribeTextEncoding.Ascii => Encoding.ASCII,
            ScribeTextEncoding.Latin1 => Encoding.Latin1,
            ScribeTextEncoding.Utf16 => endian == Endian.Big ? Encoding.BigEndianUnicode : Encoding.Unicode,
            _ => throw new ScribeSerializationException($"Unknown TextEncoding.{encoding}."),
        };
    }

    private static void WriteLengthPrefixedBytes(
        IWriteContext stream,
        byte[] payload,
        ScribeLengthPrefix prefix,
        Endian endian,
        string label)
    {
        WriteLengthPrefix(stream, payload.Length, prefix, endian, label);

        if (payload.Length > 0)
        {
            stream.WriteBytes(payload.AsSpan());
        }
    }

    private static void WriteLengthPrefix(
        IWriteContext stream,
        int payloadLength,
        ScribeLengthPrefix prefix,
        Endian endian,
        string label)
    {
        switch (prefix)
        {
            case ScribeLengthPrefix.U8:
                if (payloadLength > byte.MaxValue)
                {
                    throw new ScribeSerializationException(
                        $"Member '{label}' payload of {payloadLength} bytes exceeds the U8 length prefix maximum of {byte.MaxValue} bytes.");
                }

                stream.WriteUInt8((byte)payloadLength);
                break;
            case ScribeLengthPrefix.U16:
                if (payloadLength > ushort.MaxValue)
                {
                    throw new ScribeSerializationException(
                        $"Member '{label}' payload of {payloadLength} bytes exceeds the U16 length prefix maximum of {ushort.MaxValue} bytes.");
                }

                stream.WriteUInt16((ushort)payloadLength, endian);
                break;
            case ScribeLengthPrefix.U32:
                stream.WriteUInt32((uint)payloadLength, endian);
                break;
            case ScribeLengthPrefix.VarUInt32:
                stream.WriteVarUInt32((uint)payloadLength);
                break;
            default:
                throw new ScribeSerializationException(
                    $"Member '{label}' has no length prefix and no fixed size, so it cannot be framed.");
        }
    }

    // Encodes a UTF-8 payload whose exact byte count is already known (it was
    // computed for the length prefix). Span-backed contexts encode in place;
    // other contexts fall back to a stack or pooled temporary.
    private static void WriteUtf8PayloadDirect(IWriteContext stream, string value, int byteCount)
    {
        if (byteCount == 0)
        {
            return;
        }

        if (stream is ISpanWriteTarget target)
        {
            var destination = target.GetSpan(byteCount);
            var written = Encoding.UTF8.GetBytes(value.AsSpan(), destination);
            if (written != byteCount)
            {
                throw new InvalidOperationException($"UTF-8 encoding produced {written} bytes, expected {byteCount}.");
            }

            target.Advance(byteCount);
            return;
        }

        if (byteCount <= 256)
        {
            Span<byte> buffer = stackalloc byte[256];
            var written = Encoding.UTF8.GetBytes(value.AsSpan(), buffer);
            stream.WriteBytes(buffer[..written]);
            return;
        }

        var rented = ArrayPool<byte>.Shared.Rent(byteCount);
        try
        {
            var written = Encoding.UTF8.GetBytes(value.AsSpan(), rented.AsSpan(0, byteCount));
            stream.WriteBytes(rented.AsSpan(0, written));
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(rented);
        }
    }

    // ── Bulk fixed-size element arrays (Default format, no per-element framing) ──
    // Span-backed contexts encode/decode the whole run in one span operation;
    // other contexts fall back to per-element writes/reads. Byte-identical to
    // looping the single-element writers.

    /// <summary>Writes <see cref="int"/> elements (fixed-size, Default format) with no per-element framing.</summary>
    /// <param name="stream">The stream to write to.</param>
    /// <param name="values">The elements to write.</param>
    /// <param name="endian">The byte order.</param>
    public static void WriteInt32Array(IWriteContext stream, ReadOnlySpan<int> values, Endian endian)
    {
        ArgumentNullException.ThrowIfNull(stream);
        if (values.IsEmpty) return;
        if (stream is ISpanWriteTarget target)
        {
            var destination = target.GetSpan(values.Length * sizeof(int));
            if (endian == Endian.Little)
            {
                for (var i = 0; i < values.Length; i++) BinaryPrimitives.WriteInt32LittleEndian(destination.Slice(i * sizeof(int)), values[i]);
            }
            else
            {
                for (var i = 0; i < values.Length; i++) BinaryPrimitives.WriteInt32BigEndian(destination.Slice(i * sizeof(int)), values[i]);
            }

            target.Advance(values.Length * sizeof(int));
            return;
        }

        foreach (var value in values) stream.WriteInt32(value, endian);
    }

    /// <summary>Writes <see cref="uint"/> elements (fixed-size, Default format) with no per-element framing.</summary>
    /// <param name="stream">The stream to write to.</param>
    /// <param name="values">The elements to write.</param>
    /// <param name="endian">The byte order.</param>
    public static void WriteUInt32Array(IWriteContext stream, ReadOnlySpan<uint> values, Endian endian)
    {
        ArgumentNullException.ThrowIfNull(stream);
        if (values.IsEmpty) return;
        if (stream is ISpanWriteTarget target)
        {
            var destination = target.GetSpan(values.Length * sizeof(uint));
            if (endian == Endian.Little)
            {
                for (var i = 0; i < values.Length; i++) BinaryPrimitives.WriteUInt32LittleEndian(destination.Slice(i * sizeof(uint)), values[i]);
            }
            else
            {
                for (var i = 0; i < values.Length; i++) BinaryPrimitives.WriteUInt32BigEndian(destination.Slice(i * sizeof(uint)), values[i]);
            }

            target.Advance(values.Length * sizeof(uint));
            return;
        }

        foreach (var value in values) stream.WriteUInt32(value, endian);
    }

    /// <summary>Writes <see cref="long"/> elements (fixed-size, Default format) with no per-element framing.</summary>
    /// <param name="stream">The stream to write to.</param>
    /// <param name="values">The elements to write.</param>
    /// <param name="endian">The byte order.</param>
    public static void WriteInt64Array(IWriteContext stream, ReadOnlySpan<long> values, Endian endian)
    {
        ArgumentNullException.ThrowIfNull(stream);
        if (values.IsEmpty) return;
        if (stream is ISpanWriteTarget target)
        {
            var destination = target.GetSpan(values.Length * sizeof(long));
            if (endian == Endian.Little)
            {
                for (var i = 0; i < values.Length; i++) BinaryPrimitives.WriteInt64LittleEndian(destination.Slice(i * sizeof(long)), values[i]);
            }
            else
            {
                for (var i = 0; i < values.Length; i++) BinaryPrimitives.WriteInt64BigEndian(destination.Slice(i * sizeof(long)), values[i]);
            }

            target.Advance(values.Length * sizeof(long));
            return;
        }

        foreach (var value in values) stream.WriteInt64(value, endian);
    }

    /// <summary>Writes <see cref="ulong"/> elements (fixed-size, Default format) with no per-element framing.</summary>
    /// <param name="stream">The stream to write to.</param>
    /// <param name="values">The elements to write.</param>
    /// <param name="endian">The byte order.</param>
    public static void WriteUInt64Array(IWriteContext stream, ReadOnlySpan<ulong> values, Endian endian)
    {
        ArgumentNullException.ThrowIfNull(stream);
        if (values.IsEmpty) return;
        if (stream is ISpanWriteTarget target)
        {
            var destination = target.GetSpan(values.Length * sizeof(ulong));
            if (endian == Endian.Little)
            {
                for (var i = 0; i < values.Length; i++) BinaryPrimitives.WriteUInt64LittleEndian(destination.Slice(i * sizeof(ulong)), values[i]);
            }
            else
            {
                for (var i = 0; i < values.Length; i++) BinaryPrimitives.WriteUInt64BigEndian(destination.Slice(i * sizeof(ulong)), values[i]);
            }

            target.Advance(values.Length * sizeof(ulong));
            return;
        }

        foreach (var value in values) stream.WriteUInt64(value, endian);
    }

    /// <summary>Writes <see cref="short"/> elements (fixed-size, Default format) with no per-element framing.</summary>
    /// <param name="stream">The stream to write to.</param>
    /// <param name="values">The elements to write.</param>
    /// <param name="endian">The byte order.</param>
    public static void WriteInt16Array(IWriteContext stream, ReadOnlySpan<short> values, Endian endian)
    {
        ArgumentNullException.ThrowIfNull(stream);
        if (values.IsEmpty) return;
        if (stream is ISpanWriteTarget target)
        {
            var destination = target.GetSpan(values.Length * sizeof(short));
            if (endian == Endian.Little)
            {
                for (var i = 0; i < values.Length; i++) BinaryPrimitives.WriteInt16LittleEndian(destination.Slice(i * sizeof(short)), values[i]);
            }
            else
            {
                for (var i = 0; i < values.Length; i++) BinaryPrimitives.WriteInt16BigEndian(destination.Slice(i * sizeof(short)), values[i]);
            }

            target.Advance(values.Length * sizeof(short));
            return;
        }

        foreach (var value in values) stream.WriteInt16(value, endian);
    }

    /// <summary>Writes <see cref="ushort"/> elements (fixed-size, Default format) with no per-element framing.</summary>
    /// <param name="stream">The stream to write to.</param>
    /// <param name="values">The elements to write.</param>
    /// <param name="endian">The byte order.</param>
    public static void WriteUInt16Array(IWriteContext stream, ReadOnlySpan<ushort> values, Endian endian)
    {
        ArgumentNullException.ThrowIfNull(stream);
        if (values.IsEmpty) return;
        if (stream is ISpanWriteTarget target)
        {
            var destination = target.GetSpan(values.Length * sizeof(ushort));
            if (endian == Endian.Little)
            {
                for (var i = 0; i < values.Length; i++) BinaryPrimitives.WriteUInt16LittleEndian(destination.Slice(i * sizeof(ushort)), values[i]);
            }
            else
            {
                for (var i = 0; i < values.Length; i++) BinaryPrimitives.WriteUInt16BigEndian(destination.Slice(i * sizeof(ushort)), values[i]);
            }

            target.Advance(values.Length * sizeof(ushort));
            return;
        }

        foreach (var value in values) stream.WriteUInt16(value, endian);
    }

    /// <summary>Writes <see cref="float"/> elements (fixed-size, Default format) with no per-element framing.</summary>
    /// <param name="stream">The stream to write to.</param>
    /// <param name="values">The elements to write.</param>
    /// <param name="endian">The byte order.</param>
    public static void WriteSingleArray(IWriteContext stream, ReadOnlySpan<float> values, Endian endian)
    {
        ArgumentNullException.ThrowIfNull(stream);
        if (values.IsEmpty) return;
        if (stream is ISpanWriteTarget target)
        {
            var destination = target.GetSpan(values.Length * sizeof(float));
            if (endian == Endian.Little)
            {
                for (var i = 0; i < values.Length; i++) BinaryPrimitives.WriteSingleLittleEndian(destination.Slice(i * sizeof(float)), values[i]);
            }
            else
            {
                for (var i = 0; i < values.Length; i++) BinaryPrimitives.WriteSingleBigEndian(destination.Slice(i * sizeof(float)), values[i]);
            }

            target.Advance(values.Length * sizeof(float));
            return;
        }

        foreach (var value in values) stream.WriteSingle(value, endian);
    }

    /// <summary>Writes <see cref="double"/> elements (fixed-size, Default format) with no per-element framing.</summary>
    /// <param name="stream">The stream to write to.</param>
    /// <param name="values">The elements to write.</param>
    /// <param name="endian">The byte order.</param>
    public static void WriteDoubleArray(IWriteContext stream, ReadOnlySpan<double> values, Endian endian)
    {
        ArgumentNullException.ThrowIfNull(stream);
        if (values.IsEmpty) return;
        if (stream is ISpanWriteTarget target)
        {
            var destination = target.GetSpan(values.Length * sizeof(double));
            if (endian == Endian.Little)
            {
                for (var i = 0; i < values.Length; i++) BinaryPrimitives.WriteDoubleLittleEndian(destination.Slice(i * sizeof(double)), values[i]);
            }
            else
            {
                for (var i = 0; i < values.Length; i++) BinaryPrimitives.WriteDoubleBigEndian(destination.Slice(i * sizeof(double)), values[i]);
            }

            target.Advance(values.Length * sizeof(double));
            return;
        }

        foreach (var value in values) stream.WriteDouble(value, endian);
    }

    /// <summary>Writes <see cref="bool"/> elements (one byte each) with no per-element framing.</summary>
    /// <param name="stream">The stream to write to.</param>
    /// <param name="values">The elements to write.</param>
    public static void WriteBooleanArray(IWriteContext stream, ReadOnlySpan<bool> values)
    {
        ArgumentNullException.ThrowIfNull(stream);
        if (values.IsEmpty) return;
        if (stream is ISpanWriteTarget target)
        {
            var destination = target.GetSpan(values.Length);
            for (var i = 0; i < values.Length; i++) destination[i] = values[i] ? (byte)1 : (byte)0;
            target.Advance(values.Length);
            return;
        }

        foreach (var value in values) stream.WriteBoolean(value);
    }

    /// <summary>Writes <see cref="sbyte"/> elements (one byte each) with no per-element framing.</summary>
    /// <param name="stream">The stream to write to.</param>
    /// <param name="values">The elements to write.</param>
    public static void WriteSByteArray(IWriteContext stream, ReadOnlySpan<sbyte> values)
    {
        ArgumentNullException.ThrowIfNull(stream);
        if (values.IsEmpty) return;
        if (stream is ISpanWriteTarget target)
        {
            var destination = target.GetSpan(values.Length);
            MemoryMarshal.AsBytes(values).CopyTo(destination);
            target.Advance(values.Length);
            return;
        }

        foreach (var value in values) stream.WriteInt8(value);
    }

    /// <summary>Writes <see cref="byte"/> elements with no per-element framing.</summary>
    /// <param name="stream">The stream to write to.</param>
    /// <param name="values">The elements to write.</param>
    public static void WriteByteElements(IWriteContext stream, ReadOnlySpan<byte> values)
    {
        ArgumentNullException.ThrowIfNull(stream);
        if (values.IsEmpty) return;
        if (stream is ISpanWriteTarget target)
        {
            var destination = target.GetSpan(values.Length);
            values.CopyTo(destination);
            target.Advance(values.Length);
            return;
        }

        foreach (var value in values) stream.WriteUInt8(value);
    }

    /// <summary>Reads <see cref="int"/> elements (fixed-size, Default format) with no per-element framing.</summary>
    /// <param name="stream">The stream to read from.</param>
    /// <param name="count">The element count.</param>
    /// <param name="endian">The byte order.</param>
    /// <returns>The decoded elements.</returns>
    public static int[] ReadInt32Array(IReadContext stream, int count, Endian endian)
    {
        ArgumentNullException.ThrowIfNull(stream);
        if (count < 0) throw new ArgumentOutOfRangeException(nameof(count));
        var result = new int[count];
        if (count == 0) return result;
        if (stream is MemoryReadContext memory)
        {
            var span = memory.ReadSpanExact(count * sizeof(int));
            if (endian == Endian.Little)
            {
                for (var i = 0; i < count; i++) result[i] = BinaryPrimitives.ReadInt32LittleEndian(span.Slice(i * sizeof(int)));
            }
            else
            {
                for (var i = 0; i < count; i++) result[i] = BinaryPrimitives.ReadInt32BigEndian(span.Slice(i * sizeof(int)));
            }

            return result;
        }

        for (var i = 0; i < count; i++) result[i] = stream.ReadInt32(endian);
        return result;
    }

    /// <summary>Reads <see cref="uint"/> elements (fixed-size, Default format) with no per-element framing.</summary>
    /// <param name="stream">The stream to read from.</param>
    /// <param name="count">The element count.</param>
    /// <param name="endian">The byte order.</param>
    /// <returns>The decoded elements.</returns>
    public static uint[] ReadUInt32Array(IReadContext stream, int count, Endian endian)
    {
        ArgumentNullException.ThrowIfNull(stream);
        if (count < 0) throw new ArgumentOutOfRangeException(nameof(count));
        var result = new uint[count];
        if (count == 0) return result;
        if (stream is MemoryReadContext memory)
        {
            var span = memory.ReadSpanExact(count * sizeof(uint));
            if (endian == Endian.Little)
            {
                for (var i = 0; i < count; i++) result[i] = BinaryPrimitives.ReadUInt32LittleEndian(span.Slice(i * sizeof(uint)));
            }
            else
            {
                for (var i = 0; i < count; i++) result[i] = BinaryPrimitives.ReadUInt32BigEndian(span.Slice(i * sizeof(uint)));
            }

            return result;
        }

        for (var i = 0; i < count; i++) result[i] = stream.ReadUInt32(endian);
        return result;
    }

    /// <summary>Reads <see cref="long"/> elements (fixed-size, Default format) with no per-element framing.</summary>
    /// <param name="stream">The stream to read from.</param>
    /// <param name="count">The element count.</param>
    /// <param name="endian">The byte order.</param>
    /// <returns>The decoded elements.</returns>
    public static long[] ReadInt64Array(IReadContext stream, int count, Endian endian)
    {
        ArgumentNullException.ThrowIfNull(stream);
        if (count < 0) throw new ArgumentOutOfRangeException(nameof(count));
        var result = new long[count];
        if (count == 0) return result;
        if (stream is MemoryReadContext memory)
        {
            var span = memory.ReadSpanExact(count * sizeof(long));
            if (endian == Endian.Little)
            {
                for (var i = 0; i < count; i++) result[i] = BinaryPrimitives.ReadInt64LittleEndian(span.Slice(i * sizeof(long)));
            }
            else
            {
                for (var i = 0; i < count; i++) result[i] = BinaryPrimitives.ReadInt64BigEndian(span.Slice(i * sizeof(long)));
            }

            return result;
        }

        for (var i = 0; i < count; i++) result[i] = stream.ReadInt64(endian);
        return result;
    }

    /// <summary>Reads <see cref="ulong"/> elements (fixed-size, Default format) with no per-element framing.</summary>
    /// <param name="stream">The stream to read from.</param>
    /// <param name="count">The element count.</param>
    /// <param name="endian">The byte order.</param>
    /// <returns>The decoded elements.</returns>
    public static ulong[] ReadUInt64Array(IReadContext stream, int count, Endian endian)
    {
        ArgumentNullException.ThrowIfNull(stream);
        if (count < 0) throw new ArgumentOutOfRangeException(nameof(count));
        var result = new ulong[count];
        if (count == 0) return result;
        if (stream is MemoryReadContext memory)
        {
            var span = memory.ReadSpanExact(count * sizeof(ulong));
            if (endian == Endian.Little)
            {
                for (var i = 0; i < count; i++) result[i] = BinaryPrimitives.ReadUInt64LittleEndian(span.Slice(i * sizeof(ulong)));
            }
            else
            {
                for (var i = 0; i < count; i++) result[i] = BinaryPrimitives.ReadUInt64BigEndian(span.Slice(i * sizeof(ulong)));
            }

            return result;
        }

        for (var i = 0; i < count; i++) result[i] = stream.ReadUInt64(endian);
        return result;
    }

    /// <summary>Reads <see cref="short"/> elements (fixed-size, Default format) with no per-element framing.</summary>
    /// <param name="stream">The stream to read from.</param>
    /// <param name="count">The element count.</param>
    /// <param name="endian">The byte order.</param>
    /// <returns>The decoded elements.</returns>
    public static short[] ReadInt16Array(IReadContext stream, int count, Endian endian)
    {
        ArgumentNullException.ThrowIfNull(stream);
        if (count < 0) throw new ArgumentOutOfRangeException(nameof(count));
        var result = new short[count];
        if (count == 0) return result;
        if (stream is MemoryReadContext memory)
        {
            var span = memory.ReadSpanExact(count * sizeof(short));
            if (endian == Endian.Little)
            {
                for (var i = 0; i < count; i++) result[i] = BinaryPrimitives.ReadInt16LittleEndian(span.Slice(i * sizeof(short)));
            }
            else
            {
                for (var i = 0; i < count; i++) result[i] = BinaryPrimitives.ReadInt16BigEndian(span.Slice(i * sizeof(short)));
            }

            return result;
        }

        for (var i = 0; i < count; i++) result[i] = stream.ReadInt16(endian);
        return result;
    }

    /// <summary>Reads <see cref="ushort"/> elements (fixed-size, Default format) with no per-element framing.</summary>
    /// <param name="stream">The stream to read from.</param>
    /// <param name="count">The element count.</param>
    /// <param name="endian">The byte order.</param>
    /// <returns>The decoded elements.</returns>
    public static ushort[] ReadUInt16Array(IReadContext stream, int count, Endian endian)
    {
        ArgumentNullException.ThrowIfNull(stream);
        if (count < 0) throw new ArgumentOutOfRangeException(nameof(count));
        var result = new ushort[count];
        if (count == 0) return result;
        if (stream is MemoryReadContext memory)
        {
            var span = memory.ReadSpanExact(count * sizeof(ushort));
            if (endian == Endian.Little)
            {
                for (var i = 0; i < count; i++) result[i] = BinaryPrimitives.ReadUInt16LittleEndian(span.Slice(i * sizeof(ushort)));
            }
            else
            {
                for (var i = 0; i < count; i++) result[i] = BinaryPrimitives.ReadUInt16BigEndian(span.Slice(i * sizeof(ushort)));
            }

            return result;
        }

        for (var i = 0; i < count; i++) result[i] = stream.ReadUInt16(endian);
        return result;
    }

    /// <summary>Reads <see cref="float"/> elements (fixed-size, Default format) with no per-element framing.</summary>
    /// <param name="stream">The stream to read from.</param>
    /// <param name="count">The element count.</param>
    /// <param name="endian">The byte order.</param>
    /// <returns>The decoded elements.</returns>
    public static float[] ReadSingleArray(IReadContext stream, int count, Endian endian)
    {
        ArgumentNullException.ThrowIfNull(stream);
        if (count < 0) throw new ArgumentOutOfRangeException(nameof(count));
        var result = new float[count];
        if (count == 0) return result;
        if (stream is MemoryReadContext memory)
        {
            var span = memory.ReadSpanExact(count * sizeof(float));
            if (endian == Endian.Little)
            {
                for (var i = 0; i < count; i++) result[i] = BinaryPrimitives.ReadSingleLittleEndian(span.Slice(i * sizeof(float)));
            }
            else
            {
                for (var i = 0; i < count; i++) result[i] = BinaryPrimitives.ReadSingleBigEndian(span.Slice(i * sizeof(float)));
            }

            return result;
        }

        for (var i = 0; i < count; i++) result[i] = stream.ReadSingle(endian);
        return result;
    }

    /// <summary>Reads <see cref="double"/> elements (fixed-size, Default format) with no per-element framing.</summary>
    /// <param name="stream">The stream to read from.</param>
    /// <param name="count">The element count.</param>
    /// <param name="endian">The byte order.</param>
    /// <returns>The decoded elements.</returns>
    public static double[] ReadDoubleArray(IReadContext stream, int count, Endian endian)
    {
        ArgumentNullException.ThrowIfNull(stream);
        if (count < 0) throw new ArgumentOutOfRangeException(nameof(count));
        var result = new double[count];
        if (count == 0) return result;
        if (stream is MemoryReadContext memory)
        {
            var span = memory.ReadSpanExact(count * sizeof(double));
            if (endian == Endian.Little)
            {
                for (var i = 0; i < count; i++) result[i] = BinaryPrimitives.ReadDoubleLittleEndian(span.Slice(i * sizeof(double)));
            }
            else
            {
                for (var i = 0; i < count; i++) result[i] = BinaryPrimitives.ReadDoubleBigEndian(span.Slice(i * sizeof(double)));
            }

            return result;
        }

        for (var i = 0; i < count; i++) result[i] = stream.ReadDouble(endian);
        return result;
    }

    /// <summary>Reads <see cref="bool"/> elements (one byte each) with no per-element framing.</summary>
    /// <param name="stream">The stream to read from.</param>
    /// <param name="count">The element count.</param>
    /// <returns>The decoded elements.</returns>
    public static bool[] ReadBooleanArray(IReadContext stream, int count)
    {
        ArgumentNullException.ThrowIfNull(stream);
        if (count < 0) throw new ArgumentOutOfRangeException(nameof(count));
        var result = new bool[count];
        if (count == 0) return result;
        if (stream is MemoryReadContext memory)
        {
            var span = memory.ReadSpanExact(count);
            for (var i = 0; i < count; i++) result[i] = span[i] != 0;
            return result;
        }

        for (var i = 0; i < count; i++) result[i] = stream.ReadBoolean();
        return result;
    }

    /// <summary>Reads <see cref="sbyte"/> elements (one byte each) with no per-element framing.</summary>
    /// <param name="stream">The stream to read from.</param>
    /// <param name="count">The element count.</param>
    /// <returns>The decoded elements.</returns>
    public static sbyte[] ReadSByteArray(IReadContext stream, int count)
    {
        ArgumentNullException.ThrowIfNull(stream);
        if (count < 0) throw new ArgumentOutOfRangeException(nameof(count));
        if (count == 0) return [];
        if (stream is MemoryReadContext memory)
        {
            return MemoryMarshal.Cast<byte, sbyte>(memory.ReadSpanExact(count)).ToArray();
        }

        var result = new sbyte[count];
        for (var i = 0; i < count; i++) result[i] = stream.ReadInt8();
        return result;
    }

    /// <summary>Reads <see cref="byte"/> elements with no per-element framing.</summary>
    /// <param name="stream">The stream to read from.</param>
    /// <param name="count">The element count.</param>
    /// <returns>The decoded elements.</returns>
    public static byte[] ReadByteElements(IReadContext stream, int count)
    {
        ArgumentNullException.ThrowIfNull(stream);
        if (count < 0) throw new ArgumentOutOfRangeException(nameof(count));
        if (count == 0) return [];
        if (stream is MemoryReadContext memory)
        {
            return memory.ReadSpanExact(count).ToArray();
        }

        return stream.ReadBytes(count).ToArray();
    }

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
