using StreamScribe.Stream.Generic;

using System.Buffers;
using System.Runtime.Intrinsics.X86;
using System.Text;

namespace StreamScribe.Stream;

/// <summary>
/// v2 convenience API. All methods are built on the v1 read/write primitives,
/// so the wire format of existing data is unchanged.
/// </summary>
public static class ScribeExtensions
{
    // ── Endian dispatch (prefer over BigEndian/LittleEndian pairs) ──

    /// <summary>Read/write a primitive in the specified endian.</summary>
    public static short ReadInt16(this IReadContext s, Endian endian)
        => endian == Endian.Big ? s.ReadInt16BigEndian() : s.ReadInt16LittleEndian();

    /// <summary>Read/write a primitive in the specified endian.</summary>
    public static ushort ReadUInt16(this IReadContext s, Endian endian)
        => endian == Endian.Big ? s.ReadUInt16BigEndian() : s.ReadUInt16LittleEndian();

    /// <summary>Read/write a primitive in the specified endian.</summary>
    public static int ReadInt32(this IReadContext s, Endian endian)
        => endian == Endian.Big ? s.ReadInt32BigEndian() : s.ReadInt32LittleEndian();

    /// <summary>Read/write a primitive in the specified endian.</summary>
    public static uint ReadUInt32(this IReadContext s, Endian endian)
        => endian == Endian.Big ? s.ReadUInt32BigEndian() : s.ReadUInt32LittleEndian();

    /// <summary>Read/write a primitive in the specified endian.</summary>
    public static long ReadInt64(this IReadContext s, Endian endian)
        => endian == Endian.Big ? s.ReadInt64BigEndian() : s.ReadInt64LittleEndian();

    /// <summary>Read/write a primitive in the specified endian.</summary>
    public static ulong ReadUInt64(this IReadContext s, Endian endian)
        => endian == Endian.Big ? s.ReadUInt64BigEndian() : s.ReadUInt64LittleEndian();

    /// <summary>Read/write a primitive in the specified endian.</summary>
    public static float ReadSingle(this IReadContext s, Endian endian)
        => endian == Endian.Big ? s.ReadSingleBigEndian() : s.ReadSingleLittleEndian();

    /// <summary>Read/write a primitive in the specified endian.</summary>
    public static double ReadDouble(this IReadContext s, Endian endian)
        => endian == Endian.Big ? s.ReadDoubleBigEndian() : s.ReadDoubleLittleEndian();

    /// <summary>Read/write a primitive in the specified endian.</summary>
    public static IWriteContext WriteInt16(this IWriteContext s, short v, Endian endian)
        => endian == Endian.Big ? s.WriteInt16BigEndian(v) : s.WriteInt16LittleEndian(v);

    /// <summary>Read/write a primitive in the specified endian.</summary>
    public static IWriteContext WriteUInt16(this IWriteContext s, ushort v, Endian endian)
        => endian == Endian.Big ? s.WriteUInt16BigEndian(v) : s.WriteUInt16LittleEndian(v);

    /// <summary>Read/write a primitive in the specified endian.</summary>
    public static IWriteContext WriteInt32(this IWriteContext s, int v, Endian endian)
        => endian == Endian.Big ? s.WriteInt32BigEndian(v) : s.WriteInt32LittleEndian(v);

    /// <summary>Read/write a primitive in the specified endian.</summary>
    public static IWriteContext WriteUInt32(this IWriteContext s, uint v, Endian endian)
        => endian == Endian.Big ? s.WriteUInt32BigEndian(v) : s.WriteUInt32LittleEndian(v);

    /// <summary>Read/write a primitive in the specified endian.</summary>
    public static IWriteContext WriteInt64(this IWriteContext s, long v, Endian endian)
        => endian == Endian.Big ? s.WriteInt64BigEndian(v) : s.WriteInt64LittleEndian(v);

    /// <summary>Read/write a primitive in the specified endian.</summary>
    public static IWriteContext WriteUInt64(this IWriteContext s, ulong v, Endian endian)
        => endian == Endian.Big ? s.WriteUInt64BigEndian(v) : s.WriteUInt64LittleEndian(v);

    /// <summary>Read/write a primitive in the specified endian.</summary>
    public static IWriteContext WriteSingle(this IWriteContext s, float v, Endian endian)
        => endian == Endian.Big ? s.WriteSingleBigEndian(v) : s.WriteSingleLittleEndian(v);

    /// <summary>Read/write a primitive in the specified endian.</summary>
    public static IWriteContext WriteDouble(this IWriteContext s, double v, Endian endian)
        => endian == Endian.Big ? s.WriteDoubleBigEndian(v) : s.WriteDoubleLittleEndian(v);

    /// <summary>Host byte order. Use the Native methods for host-ordered protocols.</summary>
    public static Endian HostEndian => BitConverter.IsLittleEndian ? Endian.Little : Endian.Big;

    /// <summary>Read/write a primitive in the host byte order.</summary>
    /// <param name="s">The read context.</param>
    /// <returns>The read value.</returns>
    public static short ReadInt16Native(this IReadContext s) => s.ReadInt16(HostEndian);

    // <summary>Read/write a primitive in the host byte order.</summary>
    // <param name="s">The read context.</param>
    // <returns>The read value.</returns>
    public static ushort ReadUInt16Native(this IReadContext s) => s.ReadUInt16(HostEndian);

    /// <summary>Read/write a primitive in the host byte order.</summary>
    /// <param name="s">The read context.</param>
    /// <returns>The read value.</returns>
    public static int ReadInt32Native(this IReadContext s) => s.ReadInt32(HostEndian);

    /// <summary>Read/write a primitive in the host byte order.</summary>
    /// <param name="s">The read context.</param>
    /// <returns>The read value.</returns>
    public static uint ReadUInt32Native(this IReadContext s) => s.ReadUInt32(HostEndian);

    /// <summary>Read/write a primitive in the host byte order.</summary>
    /// <param name="s">The read context.</param>
    /// <returns>The read value.</returns>
    public static long ReadInt64Native(this IReadContext s) => s.ReadInt64(HostEndian);

    /// <summary>Read/write a primitive in the host byte order.</summary>
    /// <param name="s">The read context.</param>
    /// <returns>The read value.</returns>
    public static ulong ReadUInt64Native(this IReadContext s) => s.ReadUInt64(HostEndian);

    /// <summary>Read/write a primitive in the host byte order.</summary>
    /// <param name="s">The read context.</param>
    /// <returns>The read value.</returns>
    public static float ReadSingleNative(this IReadContext s) => s.ReadSingle(HostEndian);

    /// <summary>Read/write a primitive in the host byte order.</summary>
    /// <param name="s">The read context.</param>
    /// <returns>The read value.</returns>
    public static double ReadDoubleNative(this IReadContext s) => s.ReadDouble(HostEndian);

    /// <summary>Read/write a primitive in the host byte order.</summary>
    /// <param name="s">The write context.</param>
    /// <param name="v">The value to write.</param>
    /// <returns>The write context.</returns>
    public static IWriteContext WriteNative(this IWriteContext s, short v) => s.WriteInt16(v, HostEndian);

    /// <summary>Read/write a primitive in the host byte order.</summary>
    /// <param name="s">The write context.</param>
    /// <param name="v">The value to write.</param>
    /// <returns>The write context.</returns>
    public static IWriteContext WriteNative(this IWriteContext s, ushort v) => s.WriteUInt16(v, HostEndian);

    /// <summary>Read/write a primitive in the host byte order.</summary>
    /// <param name="s">The write context.</param>
    /// <param name="v">The value to write.</param>
    /// <returns>The write context.</returns>
    public static IWriteContext WriteNative(this IWriteContext s, int v) => s.WriteInt32(v, HostEndian);

    /// <summary>Read/write a primitive in the host byte order.</summary>
    /// <param name="s">The write context.</param>
    /// <param name="v">The value to write.</param>
    /// <returns>The write context.</returns>
    public static IWriteContext WriteNative(this IWriteContext s, uint v) => s.WriteUInt32(v, HostEndian);

    /// <summary>Read/write a primitive in the host byte order.</summary>
    /// <param name="s">The write context.</param>
    /// <param name="v">The value to write.</param>
    /// <returns>The write context.</returns>
    public static IWriteContext WriteNative(this IWriteContext s, long v) => s.WriteInt64(v, HostEndian);

    /// <summary>Read/write a primitive in the host byte order.</summary>
    /// <param name="s">The write context.</param>
    /// <param name="v">The value to write.</param>
    /// <returns>The write context.</returns>
    public static IWriteContext WriteNative(this IWriteContext s, ulong v) => s.WriteUInt64(v, HostEndian);

    /// <summary>Read/write a primitive in the host byte order.</summary>
    /// <param name="s">The write context.</param>
    /// <param name="v">The value to write.</param>
    /// <returns>The write context.</returns>
    public static IWriteContext WriteNative(this IWriteContext s, float v) => s.WriteSingle(v, HostEndian);

    /// <summary>Read/write a primitive in the host byte order.</summary>
    /// <param name="s">The write context.</param>
    /// <param name="v">The value to write.</param>
    /// <returns>The write context.</returns>
    public static IWriteContext WriteNative(this IWriteContext s, double v) => s.WriteDouble(v, HostEndian);

    // ── 24-bit ints (RGB, MIDI, 3-byte protocol fields) ──

    /// <summary>Read/write a 24-bit unsigned integer in the specified endian.</summary>
    /// <param name="s">The read context.</param>
    /// <param name="endian">The byte order.</param>
    /// <returns>The read value.</returns>
    public static uint ReadUInt24(this IReadContext s, Endian endian)
    {
        var b0 = s.ReadUInt8();
        var b1 = s.ReadUInt8();
        var b2 = s.ReadUInt8();
        return endian == Endian.Big
            ? ((uint)b0 << 16) | ((uint)b1 << 8) | b2
            : ((uint)b2 << 16) | ((uint)b1 << 8) | b0;
    }

    /// <summary>Read/write a 24-bit signed integer in the specified endian.</summary>
    /// <param name="s">The read context.</param>
    /// <param name="endian">The byte order.</param>
    /// <returns>The read value.</returns>
    public static int ReadInt24(this IReadContext s, Endian endian)
    {
        var raw = (int)ReadUInt24(s, endian);
        return (raw & 0x800000) != 0 ? raw | unchecked((int)0xFF000000) : raw; // sign-extend
    }

    /// <summary>Read/write a 24-bit unsigned integer in the specified endian.</summary>
    /// <param name="s">The write context.</param>
    /// <param name="value">The value to write.</param>
    /// <param name="endian">The byte order.</param>
    /// <returns>The write context.</returns>
    public static IWriteContext WriteUInt24(this IWriteContext s, uint value, Endian endian)
    {
        if (value > 0xFFFFFFu) throw new ArgumentOutOfRangeException(nameof(value), "Value exceeds 24 bits.");
        var b0 = (byte)(value & 0xFF);
        var b1 = (byte)((value >> 8) & 0xFF);
        var b2 = (byte)((value >> 16) & 0xFF);
        if (endian == Endian.Big) { s.WriteUInt8(b2); s.WriteUInt8(b1); s.WriteUInt8(b0); }
        else { s.WriteUInt8(b0); s.WriteUInt8(b1); s.WriteUInt8(b2); }
        return s;
    }

    /// <summary>Read/write a 24-bit signed integer in the specified endian.</summary>
    /// <param name="s">The write context.</param>
    /// <param name="value">The value to write.</param>
    /// <param name="endian">The byte order.</param>
    public static IWriteContext WriteInt24(this IWriteContext s, int value, Endian endian)
    {
        if (value < -0x800000 || value > 0x7FFFFF)
            throw new ArgumentOutOfRangeException(nameof(value), "Value exceeds signed 24-bit range.");
        return s.WriteUInt24((uint)(value & 0xFFFFFF), endian);
    }

    // ── 48-bit ints (timestamps, 6-byte protocol fields) ──

    /// <summary>Read/write a 48-bit unsigned integer in the specified endian.</summary>
    /// <param name="s">The read context.</param>
    /// <param name="endian">The byte order.</param>
    /// <returns>The read value.</returns>
    public static ulong ReadUInt48(this IReadContext s, Endian endian)
    {
        ulong result = 0;
        if (endian == Endian.Big)
        {
            for (var i = 0; i < 6; i++) result = (result << 8) | s.ReadUInt8();
        }
        else
        {
            for (var i = 0; i < 6; i++) result |= (ulong)s.ReadUInt8() << (8 * i);
        }
        return result;
    }

    /// <summary>Read/write a 48-bit signed integer in the specified endian.</summary>
    /// <param name="s">The read context.</param>
    /// <param name="endian">The byte order.</param>
    /// <returns>The read value.</returns>
    public static long ReadInt48(this IReadContext s, Endian endian)
    {
        var raw = (long)ReadUInt48(s, endian);
        return (raw & 0x800000000000L) != 0 ? raw | unchecked((long)0xFFFF000000000000UL) : raw; // sign-extend
    }

    /// <summary>Read/write a 48-bit unsigned integer in the specified endian.</summary>
    /// <param name="s">The write context.</param>
    /// <param name="value">The value to write.</param>
    /// <param name="endian">The byte order.</param>
    /// <returns>The write context.</returns>
    public static IWriteContext WriteUInt48(this IWriteContext s, ulong value, Endian endian)
    {
        if (value > 0xFFFFFFFFFFFFUL) throw new ArgumentOutOfRangeException(nameof(value), "Value exceeds 48 bits.");
        if (endian == Endian.Big)
        {
            for (var i = 5; i >= 0; i--) s.WriteUInt8((byte)((value >> (8 * i)) & 0xFF));
        }
        else
        {
            for (var i = 0; i < 6; i++) s.WriteUInt8((byte)((value >> (8 * i)) & 0xFF));
        }
        return s;
    }

    /// <summary>Read/write a 48-bit signed integer in the specified endian.</summary>
    /// <param name="s">The write context.</param>
    /// <param name="value">The value to write.</param>
    /// <param name="endian">The byte order.</param>
    /// <returns>The write context.</returns>
    public static IWriteContext WriteInt48(this IWriteContext s, long value, Endian endian)
    {
        if (value < -0x800000000000L || value > 0x7FFFFFFFFFFFL)
            throw new ArgumentOutOfRangeException(nameof(value), "Value exceeds signed 48-bit range.");
        return s.WriteUInt48((ulong)(value & 0xFFFFFFFFFFFFL), endian);
    }

    // ── Try-pattern (no exceptions on short reads) ──

    /// <summary>Try to read a byte, returning false on end-of-stream.</summary>
    /// <param name="s">The read context.</param>
    /// <param name="value">The read value, or 0 on failure.</param>
    /// <returns>True if a byte was read, false on end-of-stream.</returns>
    public static bool TryReadUInt8(this IReadContext s, out byte value)
    {
        try { value = s.ReadUInt8(); return true; }
        catch (EndOfStreamException) { value = 0; return false; }
    }

    /// <summary>Try to read a byte array, returning false on end-of-stream.</summary>
    /// <param name="s">The read context.</param>
    /// <param name="amount">The number of bytes to read.</param>
    /// <param name="value">The read value, or empty array on failure.</param>
    /// <returns>True if the requested number of bytes was read, false on end-of-stream.</returns>
    public static bool TryReadBytes(this IReadContext s, int amount, out byte[] value)
    {
        try { value = [.. s.ReadBytes(amount)]; return true; }
        catch (EndOfStreamException) { value = []; return false; }
    }

    /// <summary>Try to read a byte array, returning false on end-of-stream.</summary>
    /// <param name="s">The read context.</param>
    /// <param name="amount">The number of bytes to read.</param>
    /// <returns>True if the requested number of bytes was read, false on end-of-stream.</returns>
    public static ReadOnlyMemory<byte> ReadBytesMemory(this IReadContext s, int amount)
        => new([.. s.ReadBytes(amount)]);

    // ── Varints (7-bit like BinaryWriter, unsigned LEB128, ZigZag) ──

    /// <summary>Write a 7-bit encoded int (like BinaryWriter).</summary>
    /// <param name="s">The write context.</param>
    /// <param name="value">The value to write.</param>
    /// <returns>The write context.</returns>
    public static IWriteContext Write7BitEncodedInt(this IWriteContext s, int value)
    {
        var v = (uint)value;
        Span<byte> buffer = stackalloc byte[5];
        var i = 0;
        while (v >= 0x80)
        {
            buffer[i++] = (byte)(v | 0x80);
            v >>= 7;
        }

        buffer[i++] = (byte)v;
        s.WriteBytes(buffer[..i]);
        return s;
    }

    /// <summary>Read a 7-bit encoded int (like BinaryReader).</summary>
    /// <param name="s">The read context.</param>
    /// <returns>The read value.</returns>
    public static int Read7BitEncodedInt(this IReadContext s)
    {
        var result = 0;
        var shift = 0;
        for (var i = 0; i < 5; i++)
        {
            var b = s.ReadUInt8();
            result |= (b & 0x7F) << shift;
            if ((b & 0x80) == 0) return result;
            shift += 7;
        }
        throw new FormatException("Malformed 7-bit encoded int (more than 5 bytes).");
    }


    /// <summary>Write a variable-length unsigned int (LEB128).</summary>
    /// <param name="s">The write context.</param>
    /// <param name="value">The value to write.</param>
    /// <returns>The write context.</returns>
    public static IWriteContext WriteVarUInt32(this IWriteContext s, uint value)
    {
        Span<byte> buffer = stackalloc byte[5];
        var i = 0;
        while (value >= 0x80)
        {
            buffer[i++] = (byte)(value | 0x80);
            value >>= 7;
        }

        buffer[i++] = (byte)value;
        s.WriteBytes(buffer[..i]);
        return s;
    }

    /// <summary>Read a variable-length unsigned int (LEB128).</summary>
    /// <param name="s">The read context.</param>
    /// <returns>The read value.</returns>
    public static uint ReadVarUInt32(this IReadContext s)
    {
        uint result = 0;
        var shift = 0;
        for (var i = 0; i < 5; i++)
        {
            var b = s.ReadUInt8();
            result |= (uint)(b & 0x7F) << shift;
            if ((b & 0x80) == 0) return result;
            shift += 7;
        }
        throw new FormatException("Malformed varuint32 (more than 5 bytes).");
    }

    /// <summary>Write a variable-length signed int (ZigZag + LEB128).</summary>
    /// <param name="s">The write context.</param>
    /// <param name="value">The value to write.</param>
    /// <returns>The write context.</returns>
    public static IWriteContext WriteVarInt32(this IWriteContext s, int value)
        => s.WriteVarUInt32((uint)((value << 1) ^ (value >> 31))); // ZigZag

    /// <summary>Read a variable-length signed int (ZigZag + LEB128).</summary>
    /// <param name="s">The read context.</param>
    /// <returns>The read value.</returns>
    public static int ReadVarInt32(this IReadContext s)
    {
        var raw = s.ReadVarUInt32();
        return (int)((raw >> 1) ^ (uint)-(int)(raw & 1)); // ZigZag decode
    }

    // ── Length-prefixed UTF-8 strings (endian-free; prefer over reversed legacy strings) ──

    /// <summary>Write a length-prefixed UTF-8 string with 1-byte length.</summary>
    /// <param name="s">The write context.</param>
    /// <param name="value">The string to write.</param>
    /// <returns>The write context.</returns>
    public static IWriteContext WriteStringU8(this IWriteContext s, string value)
    {
        ArgumentNullException.ThrowIfNull(value);
        var byteCount = Encoding.UTF8.GetByteCount(value);
        if (byteCount > byte.MaxValue)
            throw new ArgumentException($"UTF-8 payload is {byteCount} bytes, exceeds U8 max {byte.MaxValue}.", nameof(value));
        s.WriteUInt8((byte)byteCount);
        WriteUtf8Payload(s, value, byteCount);
        return s;
    }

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
        => DateTimeOffset.FromUnixTimeMilliseconds(s.ReadInt64(endian)).UtcDateTime;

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

    // ── CRC32 (IEEE) over stream bytes ──

    private static readonly uint[] CrcTable = BuildCrcTable();

    private static readonly uint[] Crc32CTable = BuildCrc32CTable();

    private static uint[] BuildCrc32CTable()
    {
        var table = new uint[256];
        for (uint i = 0; i < 256; i++)
        {
            var c = i;
            for (var k = 0; k < 8; k++)
                c = (c & 1) != 0 ? (0x82F63B78u ^ (c >> 1)) : (c >> 1);
            table[i] = c;
        }

        return table;
    }

    /// <summary>Compute the CRC32 (IEEE) checksum of the stream.</summary>
    /// <param name="s">The stream context.</param>
    /// <returns>The CRC32 checksum.</returns>
    public static uint Crc32(this IStreamContext s)
    {
        ArgumentNullException.ThrowIfNull(s);
        var crc = 0xFFFFFFFFu;
        foreach (var b in s)
        {
            crc = (crc >> 8) ^ CrcTable[(crc ^ b) & 0xFF];
        }
        return crc ^ 0xFFFFFFFFu;
    }

    /// <summary>Compute the CRC32C (Castagnoli) checksum of the stream.</summary>
    /// <remarks>
    /// Uses the Castagnoli polynomial, which differs from the IEEE polynomial used by
    /// <see cref="Crc32"/>. Hardware acceleration (SSE4.2) is used when available,
    /// with an identical software fallback otherwise.
    /// </remarks>
    /// <param name="s">The stream context.</param>
    /// <returns>The CRC32C checksum.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="s"/> is <c>null</c>.</exception>
    public static uint Crc32C(this IStreamContext s)
    {
        ArgumentNullException.ThrowIfNull(s);
        var bytes = s.ToArraySafe();
        if (Sse42.X64.IsSupported && bytes.Length >= 8)
        {
            return Crc32CHardware(bytes);
        }

        var crc = 0xFFFFFFFFu;
        foreach (var b in bytes)
        {
            crc = (crc >> 8) ^ Crc32CTable[(crc ^ b) & 0xFF];
        }

        return crc ^ 0xFFFFFFFFu;
    }

    // CRC32 (IEEE) over a slice; shared by Crc32 and the checksum converter.
    internal static uint Crc32Range(byte[] data, int offset, int count)
    {
        ArgumentNullException.ThrowIfNull(data);
        if (offset < 0 || count < 0 || offset + count > data.Length)
        {
            throw new ArgumentOutOfRangeException(nameof(offset), $"Slice [{offset},{offset + count}) is outside length {data.Length}.");
        }

        var crc = 0xFFFFFFFFu;
        for (var i = offset; i < offset + count; i++)
        {
            crc = (crc >> 8) ^ CrcTable[(crc ^ data[i]) & 0xFF];
        }

        return crc ^ 0xFFFFFFFFu;
    }

    private static uint Crc32CHardware(byte[] bytes)
    {
        // The CRC32 instruction processes bytes LSB-first identically to the
        // software loop, so 64-bit chunks and trailing bytes can be mixed.
        var wide = 0xFFFFFFFFUL;
        var i = 0;
        var bulk = bytes.Length & ~7;
        for (; i < bulk; i += 8)
        {
            wide = Sse42.X64.Crc32(wide, BitConverter.ToUInt64(bytes, i));
        }

        var crc = (uint)wide;
        for (; i < bytes.Length; i++)
        {
            crc = Sse42.Crc32(crc, bytes[i]);
        }

        return crc ^ 0xFFFFFFFFu;
    }

    /// <summary>Reads up to <c>destination.Length</c> bytes, returning the count actually read.</summary>
    /// <remarks>Unlike <c>ReadBytes</c>, a short stream ends the copy instead of throwing.</remarks>
    /// <param name="s">The read context.</param>
    /// <param name="destination">The buffer to fill.</param>
    /// <returns>The number of bytes copied (0 when already at the end).</returns>
    /// <exception cref="ArgumentNullException"><paramref name="s"/> is <c>null</c>.</exception>
    public static int ReadInto(this IReadContext s, Span<byte> destination)
    {
        ArgumentNullException.ThrowIfNull(s);
        var count = 0;
        while (count < destination.Length && s.TryReadUInt8(out var b))
        {
            destination[count++] = b;
        }

        return count;
    }

    /// <summary>Reads exactly <c>destination.Length</c> bytes or throws.</summary>
    /// <param name="s">The read context.</param>
    /// <param name="destination">The buffer to fill completely.</param>
    /// <exception cref="ArgumentNullException"><paramref name="s"/> is <c>null</c>.</exception>
    /// <exception cref="EndOfStreamException">The stream ends before the buffer is full.</exception>
    public static void ReadExactly(this IReadContext s, Span<byte> destination)
    {
        ArgumentNullException.ThrowIfNull(s);
        var read = s.ReadInto(destination);
        if (read < destination.Length)
        {
            var position = s is IStreamContext context ? context.Position : -1;
            throw new EndOfStreamException($"Cannot read {destination.Length} bytes at position {position} (got {read}).");
        }
    }

    /// <summary>Writes raw bytes to the stream.</summary>
    /// <param name="s">The write context.</param>
    /// <param name="data">The bytes to write.</param>
    /// <returns>The write context.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="s"/> is <c>null</c>.</exception>
    public static IWriteContext WriteSpan(this IWriteContext s, ReadOnlySpan<byte> data)
    {
        ArgumentNullException.ThrowIfNull(s);
        if (!data.IsEmpty)
        {
            s.WriteBytes(data.ToArray().AsSpan());
        }

        return s;
    }

    private static uint[] BuildCrcTable()
    {
        var table = new uint[256];
        for (uint i = 0; i < 256; i++)
        {
            var c = i;
            for (var k = 0; k < 8; k++)
                c = (c & 1) != 0 ? (0xEDB88320u ^ (c >> 1)) : (c >> 1);
            table[i] = c;
        }
        return table;
    }
}
