using System.Buffers.Binary;
using System.Runtime.InteropServices;
using System.Text;

namespace StreamScribe.Stream.Generic;

internal abstract class ReadWriteContext(IEnumerable<byte> context) : ReadContext(context), IWriteContext
{
    public IWriteContext FillWith(byte value)
    {
        Pointer.SetPosition(Pointer.Start);
        while (Pointer.Current < Pointer.Stop)
        {
            InsertByte(value);
        }
        return this;
    }

    public IWriteContext WriteBytes(IEnumerable<byte> context)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (context is byte[] arr)
        {
            InsertBytes(arr);
            return this;
        }
        if (context is List<byte> list)
        {
            InsertBytes(CollectionsMarshal.AsSpan(list));
            return this;
        }
        // Single copy for arbitrary enumerables (v1 did ToList + span; same cost, no double copy).
        InsertBytes(context.ToArray());
        return this;
    }

    public IWriteContext WriteBytes(Span<byte> context)
    {
        InsertBytes((ReadOnlySpan<byte>)context);
        return this;
    }

    public IWriteContext WriteDoubleBigEndian(double value)
    {
        Span<byte> buffer = stackalloc byte[sizeof(double)];
        ScribeFloatPrimitives.WriteDoubleBigEndian(buffer, value);
        InsertBytes(buffer);
        return this;
    }

    public IWriteContext WriteDoubleLittleEndian(double value)
    {
        Span<byte> buffer = stackalloc byte[sizeof(double)];
        ScribeFloatPrimitives.WriteDoubleLittleEndian(buffer, value);
        InsertBytes(buffer);
        return this;
    }

    public IWriteContext WriteInt16BigEndian(short value)
    {
        Span<byte> buffer = stackalloc byte[sizeof(short)];
        BinaryPrimitives.WriteInt16BigEndian(buffer, value);
        InsertBytes(buffer);
        return this;
    }

    public IWriteContext WriteInt16LittleEndian(short value)
    {
        Span<byte> buffer = stackalloc byte[sizeof(short)];
        BinaryPrimitives.WriteInt16LittleEndian(buffer, value);
        InsertBytes(buffer);
        return this;
    }

    public IWriteContext WriteInt32BigEndian(int value)
    {
        Span<byte> buffer = stackalloc byte[sizeof(int)];
        BinaryPrimitives.WriteInt32BigEndian(buffer, value);
        InsertBytes(buffer);
        return this;
    }

    public IWriteContext WriteInt32LittleEndian(int value)
    {
        Span<byte> buffer = stackalloc byte[sizeof(int)];
        BinaryPrimitives.WriteInt32LittleEndian(buffer, value);
        InsertBytes(buffer);
        return this;
    }

    public IWriteContext WriteInt64BigEndian(long value)
    {
        Span<byte> buffer = stackalloc byte[sizeof(long)];
        BinaryPrimitives.WriteInt64BigEndian(buffer, value);
        InsertBytes(buffer);
        return this;
    }

    public IWriteContext WriteInt64LittleEndian(long value)
    {
        Span<byte> buffer = stackalloc byte[sizeof(long)];
        BinaryPrimitives.WriteInt64LittleEndian(buffer, value);
        InsertBytes(buffer);
        return this;
    }

    public IWriteContext WriteInt8(sbyte value)
    {
        InsertSByte(value);
        return this;
    }

    public IWriteContext WriteSingleBigEndian(float value)
    {
        Span<byte> buffer = stackalloc byte[sizeof(float)];
        ScribeFloatPrimitives.WriteSingleBigEndian(buffer, value);
        InsertBytes(buffer);
        return this;
    }

    public IWriteContext WriteSingleLittleEndian(float value)
    {
        Span<byte> buffer = stackalloc byte[sizeof(float)];
        ScribeFloatPrimitives.WriteSingleLittleEndian(buffer, value);
        InsertBytes(buffer);
        return this;
    }

    [System.Obsolete("Legacy byte-reversing string encoding, only correct for single-byte encodings. Use WriteStringU8/U16/U32 (UTF-8, length-prefixed) or the attribute serializer instead.")]
    public IWriteContext WriteStringBigEndian(ReadOnlySpan<char> context)
        => WriteStringBigEndian(context, Encoding.ASCII);

    [System.Obsolete("Legacy byte-reversing string encoding, only correct for single-byte encodings. Use WriteStringU8/U16/U32 (UTF-8, length-prefixed) or the attribute serializer instead.")]
    public IWriteContext WriteStringBigEndian(ReadOnlySpan<char> context, Encoding encoding)
    {
        ArgumentNullException.ThrowIfNull(encoding);
        // v1-compatible wire format: ASCII/Latin1 byte order swap for BE on LE hosts.
        // Fixed: size by encoded byte count (not char count), no ToArray() on the hot path.
        var encoded = encoding.GetBytes(context.ToString());
        if (BitConverter.IsLittleEndian) Array.Reverse(encoded);
        InsertBytes(encoded);
        return this;
    }

    [System.Obsolete("Legacy byte-reversing string encoding, only correct for single-byte encodings. Use WriteStringU8/U16/U32 (UTF-8, length-prefixed) or the attribute serializer instead.")]
    public IWriteContext WriteStringBigEndian(int length, ReadOnlySpan<char> context)
        => WriteStringBigEndian(length, context, Encoding.ASCII);

    [System.Obsolete("Legacy byte-reversing string encoding, only correct for single-byte encodings. Use WriteStringU8/U16/U32 (UTF-8, length-prefixed) or the attribute serializer instead.")]
    public IWriteContext WriteStringBigEndian(int length, ReadOnlySpan<char> context, Encoding encoding)
    {
        ArgumentNullException.ThrowIfNull(encoding);
        if (length < 0) throw new ArgumentOutOfRangeException(nameof(length));
        var buffer = new byte[length];
        var encoded = encoding.GetBytes(context.ToString());
        var copy = Math.Min(encoded.Length, buffer.Length);
        Array.Copy(encoded, 0, buffer, 0, copy);
        if (BitConverter.IsLittleEndian) Array.Reverse(buffer);
        InsertBytes(buffer);
        return this;
    }

    [System.Obsolete("Legacy byte-reversing string encoding, only correct for single-byte encodings. Use WriteStringU8/U16/U32 (UTF-8, length-prefixed) or the attribute serializer instead.")]
    public IWriteContext WriteStringLittleEndian(ReadOnlySpan<char> context)
        => WriteStringLittleEndian(context, Encoding.ASCII);

    [System.Obsolete("Legacy byte-reversing string encoding, only correct for single-byte encodings. Use WriteStringU8/U16/U32 (UTF-8, length-prefixed) or the attribute serializer instead.")]
    public IWriteContext WriteStringLittleEndian(ReadOnlySpan<char> context, Encoding encoding)
    {
        ArgumentNullException.ThrowIfNull(encoding);
        var encoded = encoding.GetBytes(context.ToString());
        if (!BitConverter.IsLittleEndian) Array.Reverse(encoded);
        InsertBytes(encoded);
        return this;
    }

    [System.Obsolete("Legacy byte-reversing string encoding, only correct for single-byte encodings. Use WriteStringU8/U16/U32 (UTF-8, length-prefixed) or the attribute serializer instead.")]
    public IWriteContext WriteStringLittleEndian(int length, ReadOnlySpan<char> context)
        => WriteStringLittleEndian(length, context, Encoding.ASCII);

    [System.Obsolete("Legacy byte-reversing string encoding, only correct for single-byte encodings. Use WriteStringU8/U16/U32 (UTF-8, length-prefixed) or the attribute serializer instead.")]
    public IWriteContext WriteStringLittleEndian(int length, ReadOnlySpan<char> context, Encoding encoding)
    {
        ArgumentNullException.ThrowIfNull(encoding);
        if (length < 0) throw new ArgumentOutOfRangeException(nameof(length));
        var buffer = new byte[length];
        var encoded = encoding.GetBytes(context.ToString());
        var copy = Math.Min(encoded.Length, buffer.Length);
        Array.Copy(encoded, 0, buffer, 0, copy);
        if (!BitConverter.IsLittleEndian) Array.Reverse(buffer);
        InsertBytes(buffer);
        return this;
    }

    public IWriteContext WriteUInt16BigEndian(ushort value)
    {
        Span<byte> buffer = stackalloc byte[sizeof(ushort)];
        BinaryPrimitives.WriteUInt16BigEndian(buffer, value);
        InsertBytes(buffer);
        return this;
    }

    public IWriteContext WriteUInt16LittleEndian(ushort value)
    {
        Span<byte> buffer = stackalloc byte[sizeof(ushort)];
        BinaryPrimitives.WriteUInt16LittleEndian(buffer, value);
        InsertBytes(buffer);
        return this;
    }

    public IWriteContext WriteUInt32BigEndian(uint value)
    {
        Span<byte> buffer = stackalloc byte[sizeof(uint)];
        BinaryPrimitives.WriteUInt32BigEndian(buffer, value);
        InsertBytes(buffer);
        return this;
    }

    public IWriteContext WriteUInt32LittleEndian(uint value)
    {
        Span<byte> buffer = stackalloc byte[sizeof(uint)];
        BinaryPrimitives.WriteUInt32LittleEndian(buffer, value);
        InsertBytes(buffer);
        return this;
    }

    public IWriteContext WriteUInt64BigEndian(ulong value)
    {
        Span<byte> buffer = stackalloc byte[sizeof(ulong)];
        BinaryPrimitives.WriteUInt64BigEndian(buffer, value);
        InsertBytes(buffer);
        return this;
    }

    public IWriteContext WriteUInt64LittleEndian(ulong value)
    {
        Span<byte> buffer = stackalloc byte[sizeof(ulong)];
        BinaryPrimitives.WriteUInt64LittleEndian(buffer, value);
        InsertBytes(buffer);
        return this;
    }

    public IWriteContext WriteUInt8(byte value)
    {
        InsertByte(value);
        return this;
    }

    private void InsertByte(byte value)
    {
        var ctx = Context;
        // Stop is exclusive: Current == Stop means "append at end".
        if (Pointer.Current >= Pointer.Stop)
        {
            ctx.Add(value);
            Pointer.SetStopBoundary(Pointer.Stop + 1);
        }
        else
        {
            ctx[Pointer.Current] = value;
        }
        Pointer.Advance();
    }

    private void InsertBytes(ReadOnlySpan<byte> context)
    {
        for (var i = 0; i < context.Length; i++)
        {
            InsertByte(context[i]);
        }
    }

    private void InsertSByte(sbyte value)
    {
        InsertByte((byte)value);
    }
}
