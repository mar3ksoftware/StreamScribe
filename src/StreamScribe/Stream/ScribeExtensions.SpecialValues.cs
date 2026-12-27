using StreamScribe.Stream.Generic;
using System.Buffers;
#if NET5_0_OR_GREATER
using System.Runtime.Intrinsics.X86;
#endif
using System.Text;
namespace StreamScribe.Stream;

public static partial class ScribeExtensions
{
    /// <summary>Read a boolean from a single byte (0 or 1).</summary>
    /// <param name="s">The read context.</param>
    /// <returns>The read boolean value.</returns>
    public static bool ReadBoolean(this IReadContext s) => s.ReadUInt8() != 0;

#if NET5_0_OR_GREATER

    /// <summary>Write a 16-bit floating point value (Half) in the specified endian.</summary>
    /// <param name="s">The write context.</param>
    /// <param name="value">The Half value to write.</param>
    /// <param name="endian">The byte order.</param>
    /// <returns>The write context.</returns>
    public static IWriteContext WriteHalf(this IWriteContext s, Half value, Endian endian = Endian.Little)
    {
        Span<byte> buf = stackalloc byte[2];
        if (endian == Endian.Big) System.Buffers.Binary.BinaryPrimitives.WriteHalfBigEndian(buf, value);
        else System.Buffers.Binary.BinaryPrimitives.WriteHalfLittleEndian(buf, value);
        s.WriteBytes(buf);
        return s;
    }

    /// <summary>Read a 16-bit floating point value (Half) in the specified endian.</summary>
    /// <param name="s">The read context.</param>
    /// <param name="endian">The byte order.</param>
    /// <returns>The read Half value.</returns>
    public static Half ReadHalf(this IReadContext s, Endian endian = Endian.Little)
    {
        Span<byte> buf = stackalloc byte[2];
        for (var i = 0; i < 2; i++) buf[i] = s.ReadUInt8();
        return endian == Endian.Big
            ? System.Buffers.Binary.BinaryPrimitives.ReadHalfBigEndian(buf)
            : System.Buffers.Binary.BinaryPrimitives.ReadHalfLittleEndian(buf);
    }

#endif

    /// ── Guid and DateTime ──

    /// <summary>Write a Guid as 16 bytes.</summary>
    /// <param name="s">The write context.</param>
    /// <param name="value">The Guid value to write.</param>
    /// <returns>The write context.</returns>
    public static IWriteContext WriteGuid(this IWriteContext s, Guid value)
    {
        s.WriteBytes(value.ToByteArray().AsSpan());
        return s;
    }

    /// <summary>Read a Guid from 16 bytes.</summary>
    /// <param name="s">The read context.</param>
    /// <returns>The read Guid value.</returns>
    public static Guid ReadGuid(this IReadContext s)
        => new([.. s.ReadBytes(16)]);

    /// <summary>Write a DateTime as a 64-bit Unix timestamp in milliseconds (UTC).</summary>
    /// <param name="s">The write context.</param>
    /// <param name="value">The DateTime value to write.</param>
    /// <param name="endian">The byte order.</param>
    /// <returns>The write context.</returns>
    public static IWriteContext WriteDateTimeUtc(this IWriteContext s, DateTime value, Endian endian = Endian.Little)
    {
        var millis = new DateTimeOffset(value.ToUniversalTime()).ToUnixTimeMilliseconds();
        s.WriteInt64(millis, endian);
        return s;
    }

    /// <summary>Read a DateTime from a 64-bit Unix timestamp in milliseconds (UTC).</summary>
    /// <param name="s">The read context.</param>
    /// <param name="endian">The byte order.</param>
    /// <returns>The read DateTime value.</returns>
    public static DateTime ReadDateTimeUtc(this IReadContext s, Endian endian = Endian.Little)
    {
        var ms = s.ReadInt64(endian);
        try
        {
            return DateTimeOffset.FromUnixTimeMilliseconds(ms).UtcDateTime;
        }
        catch (ArgumentOutOfRangeException)
        {
            // Surface the library's format exception, not the framework's
            // ArgumentOutOfRangeException, for corrupt/out-of-range input
            // (the other ports validate the same range; see CONFORMANCE.md).
            throw new Serialization.ScribeSerializationException(
                $"datetime milliseconds {ms} are out of the supported range (0001-01-01 to 9999-12-31 UTC).");
        }
    }

    // ── Positioning helpers (protocols with reserved/padding fields) ──

    /// <summary>Skip <paramref name="count"/> bytes ahead (same as MoveBy, fluent).</summary>
    /// <param name="s">The read context.</param>
    /// <param name="count">The number of bytes to skip.</param>
    /// <returns>The read context.</returns>
    public static IReadContext SkipBytes(this IReadContext s, int count)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(count);
        s.MoveBy(count);
        return s;
    }

    /// <summary>Write <paramref name="count"/> zero bytes (reserved/padding fields).</summary>
    /// <param name="s">The write context.</param>
    /// <param name="count">The number of bytes to write.</param>
    /// <param name="fill">The byte value to fill with (default 0x00).</param>
    /// <returns>The write context.</returns>
    public static IWriteContext WritePadding(this IWriteContext s, int count, byte fill = 0x00)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(count);
        for (var i = 0; i < count; i++) s.WriteUInt8(fill);
        return s;
    }

    /// <summary>
    /// Advance the read position to the next <paramref name="alignment"/> boundary.
    /// Returns bytes skipped.
    /// </summary>
    /// <param name="s">The read context.</param>
    /// <param name="alignment">The alignment boundary (must be > 0).</param>
    /// <returns>The number of bytes skipped to align.</returns>
    public static int AlignRead(this IReadContext s, int alignment)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(alignment);
        if (s is not IStreamContext ctx) throw new NotSupportedException("AlignRead requires an IStreamContext.");
        var skip = (alignment - (ctx.Position % alignment)) % alignment;
        if (skip > 0) s.MoveBy(skip);
        return skip;
    }

    // ── Interop ──

    /// <summary>Convert the stream context to a byte array.</summary>
    /// <param name="s">The stream context.</param>
    /// <returns>The byte array.</returns>
    public static byte[] ToArraySafe(this IStreamContext s)
    {
        ArgumentNullException.ThrowIfNull(s);
        return [.. s];
    }

    /// <summary>Convert the stream context to a MemoryStream.</summary>
    /// <param name="s">The stream context.</param>
    /// <returns>The MemoryStream.</returns>
    public static MemoryStream AsStream(this IStreamContext s)
    {
        ArgumentNullException.ThrowIfNull(s);
        return new MemoryStream([.. s], writable: false);
    }

    /// <summary>Slice a portion of the stream into a new immutable stream.</summary>
    /// <param name="s">The stream context.</param>
    /// <param name="offset">The starting offset of the slice.</param>
    /// <param name="count">The number of bytes to include in the slice.</param>
    /// <returns>A new immutable stream containing the specified slice.</returns>
    public static IImmutableStream Slice(this IStreamContext s, int offset, int count)
    {
        ArgumentNullException.ThrowIfNull(s);
        var bytes = s.ToArray();
        if (offset < 0 || count < 0 || offset + count > bytes.Length)
            throw new ArgumentOutOfRangeException($"Slice [{offset},{offset + count}) outside length {bytes.Length}.");
        return StreamBuilder.GetInstance().WithContext(bytes.AsMemory(offset, count).ToArray()).BuildImmutableStream();
    }
}
