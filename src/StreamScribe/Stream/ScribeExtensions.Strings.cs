using StreamScribe.Stream.Generic;
using System.Buffers;
#if NET5_0_OR_GREATER
using System.Runtime.Intrinsics.X86;
#endif
using System.Text;
namespace StreamScribe.Stream;

public static partial class ScribeExtensions
{
    /// <summary>Read a length-prefixed UTF-8 string with 1-byte length.</summary>
    /// <param name="s">The read context.</param>
    /// <returns>The read string.</returns>
    public static string ReadStringU8(this IReadContext s)
    {
        var len = s.ReadUInt8();
        if (len == 0) return string.Empty;
        return s is MemoryReadContext memory
            ? Encoding.UTF8.GetString(memory.ReadSpanExact(len))
            : Encoding.UTF8.GetString(s.ReadBytes(len).ToArray());
    }

    /// <summary>Write a length-prefixed UTF-8 string with 2-byte length.</summary>
    /// <param name="s">The write context.</param>
    /// <param name="value">The string to write.</param>
    /// <param name="endian">The byte order for the length prefix.</param>
    /// <returns>The write context.</returns>
    public static IWriteContext WriteStringU16(this IWriteContext s, string value, Endian endian = Endian.Little)
    {
        ArgumentNullException.ThrowIfNull(value);
        var byteCount = Encoding.UTF8.GetByteCount(value);
        if (byteCount > ushort.MaxValue)
            throw new ArgumentException($"UTF-8 payload is {byteCount} bytes, exceeds U16 max.", nameof(value));
        s.WriteUInt16((ushort)byteCount, endian);
        WriteUtf8Payload(s, value, byteCount);
        return s;
    }

    /// <summary>Read a length-prefixed UTF-8 string with 2-byte length.</summary>
    /// <param name="s">The read context.</param>
    /// <param name="endian">The byte order for the length prefix.</param>
    /// <returns>The read string.</returns>
    public static string ReadStringU16(this IReadContext s, Endian endian = Endian.Little)
    {
        var len = s.ReadUInt16(endian);
        if (len == 0) return string.Empty;
        return s is MemoryReadContext memory
            ? Encoding.UTF8.GetString(memory.ReadSpanExact(len))
            : Encoding.UTF8.GetString(s.ReadBytes(len).ToArray());
    }

    /// <summary>Write a length-prefixed UTF-8 string with 4-byte length.</summary>
    /// <param name="s">The write context.</param>
    /// <param name="value">The string to write.</param>
    /// <param name="endian">The byte order for the length prefix.</param>
    /// <returns>The write context.</returns>
    public static IWriteContext WriteStringU32(this IWriteContext s, string value, Endian endian = Endian.Little)
    {
        ArgumentNullException.ThrowIfNull(value);
        var byteCount = Encoding.UTF8.GetByteCount(value);
        s.WriteUInt32((uint)byteCount, endian);
        WriteUtf8Payload(s, value, byteCount);
        return s;
    }

    // Encode without a heap array: span-backed contexts encode directly into
    // the destination span; other contexts use a stack or pooled temporary.
    // The byte count was already computed by the caller for the length prefix.
    private static void WriteUtf8Payload(IWriteContext s, string value, int byteCount)
    {
        if (byteCount == 0)
        {
            return;
        }

        if (s is ISpanWriteTarget target)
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
            s.WriteBytes(buffer[..written]);
        }
        else
        {
            var rented = ArrayPool<byte>.Shared.Rent(byteCount);
            try
            {
                var written = Encoding.UTF8.GetBytes(value.AsSpan(), rented.AsSpan(0, byteCount));
                s.WriteBytes(rented.AsSpan(0, written));
            }
            finally
            {
                ArrayPool<byte>.Shared.Return(rented);
            }
        }
    }

    /// <summary>Read a length-prefixed UTF-8 string with 4-byte length.</summary>
    /// <param name="s">The read context.</param>
    /// <param name="endian">The byte order for the length prefix.</param>
    /// <returns>The read string.</returns>
    public static string ReadStringU32(this IReadContext s, Endian endian = Endian.Little)
    {
        var len = s.ReadUInt32(endian);
        if (len > int.MaxValue) throw new FormatException($"String payload {len} exceeds max.");
        if (len == 0) return string.Empty;
        return s is MemoryReadContext memory
            ? Encoding.UTF8.GetString(memory.ReadSpanExact((int)len))
            : Encoding.UTF8.GetString(s.ReadBytes((int)len).ToArray());
    }

    // ── Missing primitives ──

    /// <summary>Write a boolean as a single byte (0 or 1).</summary>
    /// <param name="s">The write context.</param>
    /// <param name="value">The boolean value to write.</param>
    /// <returns>The write context.</returns>
    public static IWriteContext WriteBoolean(this IWriteContext s, bool value)
        => s.WriteUInt8(value ? (byte)1 : (byte)0);
}
