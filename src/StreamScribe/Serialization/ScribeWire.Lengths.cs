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
            ScribeTextEncoding.Latin1 =>
#if STREAMSCRIBE_NETSTANDARD21
                ScribeEncodings.Latin1,
#else
                Encoding.Latin1,
#endif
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
}
