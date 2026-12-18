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
}
