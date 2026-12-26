using StreamScribe.Stream.Generic;
using System.Buffers;
#if NET5_0_OR_GREATER
using System.Runtime.Intrinsics.X86;
#endif
using System.Text;
namespace StreamScribe.Stream;

public static partial class ScribeExtensions
{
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
}
