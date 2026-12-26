using System.Buffers.Binary;
using System.Text;

namespace StreamScribe.Stream.Generic;

internal abstract class ReadContext(IEnumerable<byte> context) : StreamContext(context), IReadContext
{
    public void MoveBy(int offset)
    {
        Pointer.SetOffset(offset);
    }

    public void MoveTo(int position)
    {
        Pointer.SetPosition(position);
    }

    public IEnumerable<byte> ReadBytes(int amount)
    {
        if (amount < 0) throw new ArgumentOutOfRangeException(nameof(amount), "Amount must be >= 0.");
        if (amount == 0) return Array.Empty<byte>();
        if (amount > Remaining)
            throw new EndOfStreamException($"Cannot read {amount} bytes at position {Position} (length {Length}).");

        // Heap allocation on purpose: amount comes from the caller and can be
        // up to 64K in tests / MBs in real use — never stackalloc unbounded input.
        var result = new byte[amount];
        CopyToBuffer(result);
        return result;
    }

    /// <summary>Zero-copy friendly read into a caller buffer. Returns bytes copied.</summary>
    public int Read(Span<byte> destination)
    {
        if (destination.IsEmpty) return 0;
        var count = Math.Min(destination.Length, Remaining);
        for (var i = 0; i < count; i++)
        {
            destination[i] = GetNextByte();
        }
        return count;
    }

    public bool TryReadUInt8(out byte value)
    {
        if (Remaining < 1)
        {
            value = 0;
            return false;
        }
        value = GetNextByte();
        return true;
    }

    public double ReadDoubleBigEndian()
    {
        Span<byte> buffer = stackalloc byte[sizeof(double)];
        CopyToBuffer(buffer);
        return ScribeFloatPrimitives.ReadDoubleBigEndian(buffer);
    }

    public double ReadDoubleLittleEndian()
    {
        Span<byte> buffer = stackalloc byte[sizeof(double)];
        CopyToBuffer(buffer);
        return ScribeFloatPrimitives.ReadDoubleLittleEndian(buffer);
    }

    public short ReadInt16BigEndian()
    {
        Span<byte> buffer = stackalloc byte[sizeof(short)];
        CopyToBuffer(buffer);
        return BinaryPrimitives.ReadInt16BigEndian(buffer);
    }

    public short ReadInt16LittleEndian()
    {
        Span<byte> buffer = stackalloc byte[sizeof(short)];
        CopyToBuffer(buffer);
        return BinaryPrimitives.ReadInt16LittleEndian(buffer);
    }

    public int ReadInt32BigEndian()
    {
        Span<byte> buffer = stackalloc byte[sizeof(int)];
        CopyToBuffer(buffer);
        return BinaryPrimitives.ReadInt32BigEndian(buffer);
    }

    public int ReadInt32LittleEndian()
    {
        Span<byte> buffer = stackalloc byte[sizeof(int)];
        CopyToBuffer(buffer);
        return BinaryPrimitives.ReadInt32LittleEndian(buffer);
    }

    public long ReadInt64BigEndian()
    {
        Span<byte> buffer = stackalloc byte[sizeof(long)];
        CopyToBuffer(buffer);
        return BinaryPrimitives.ReadInt64BigEndian(buffer);
    }

    public long ReadInt64LittleEndian()
    {
        Span<byte> buffer = stackalloc byte[sizeof(long)];
        CopyToBuffer(buffer);
        return BinaryPrimitives.ReadInt64LittleEndian(buffer);
    }

    public sbyte ReadInt8()
    {
        return (sbyte)GetNextByte();
    }

    public float ReadSingleBigEndian()
    {
        Span<byte> buffer = stackalloc byte[sizeof(float)];
        CopyToBuffer(buffer);
        return ScribeFloatPrimitives.ReadSingleBigEndian(buffer);
    }

    public float ReadSingleLittleEndian()
    {
        Span<byte> buffer = stackalloc byte[sizeof(float)];
        CopyToBuffer(buffer);
        return ScribeFloatPrimitives.ReadSingleLittleEndian(buffer);
    }

    [System.Obsolete("Legacy byte-reversing string encoding, only correct for single-byte encodings. Use ReadStringU8/U16/U32 (UTF-8, length-prefixed) or the attribute serializer instead.")]
    public string ReadStringBigEndian(int length)
        => ReadStringBigEndian(length, Encoding.ASCII);

    [System.Obsolete("Legacy byte-reversing string encoding, only correct for single-byte encodings. Use ReadStringU8/U16/U32 (UTF-8, length-prefixed) or the attribute serializer instead.")]
    public string ReadStringBigEndian(int length, Encoding encoding)
    {
        ArgumentNullException.ThrowIfNull(encoding);
        var bytes = ReadExactBytes(length);
        if (BitConverter.IsLittleEndian)
        {
            bytes.AsSpan().Reverse();
        }
        return encoding.GetString(bytes);
    }

    [System.Obsolete("Legacy byte-reversing string encoding, only correct for single-byte encodings. Use ReadStringU8/U16/U32 (UTF-8, length-prefixed) or the attribute serializer instead.")]
    public string ReadStringLittleEndian(int length)
        => ReadStringLittleEndian(length, Encoding.ASCII);

    [System.Obsolete("Legacy byte-reversing string encoding, only correct for single-byte encodings. Use ReadStringU8/U16/U32 (UTF-8, length-prefixed) or the attribute serializer instead.")]
    public string ReadStringLittleEndian(int length, Encoding encoding)
    {
        ArgumentNullException.ThrowIfNull(encoding);
        var bytes = ReadExactBytes(length);
        if (!BitConverter.IsLittleEndian)
        {
            bytes.AsSpan().Reverse();
        }
        return encoding.GetString(bytes);
    }

    public ushort ReadUInt16BigEndian()
    {
        Span<byte> buffer = stackalloc byte[sizeof(ushort)];
        CopyToBuffer(buffer);
        return BinaryPrimitives.ReadUInt16BigEndian(buffer);
    }

    public ushort ReadUInt16LittleEndian()
    {
        Span<byte> buffer = stackalloc byte[sizeof(ushort)];
        CopyToBuffer(buffer);
        return BinaryPrimitives.ReadUInt16LittleEndian(buffer);
    }

    public uint ReadUInt32BigEndian()
    {
        Span<byte> buffer = stackalloc byte[sizeof(uint)];
        CopyToBuffer(buffer);
        return BinaryPrimitives.ReadUInt32BigEndian(buffer);
    }

    public uint ReadUInt32LittleEndian()
    {
        Span<byte> buffer = stackalloc byte[sizeof(uint)];
        CopyToBuffer(buffer);
        return BinaryPrimitives.ReadUInt32LittleEndian(buffer);
    }

    public ulong ReadUInt64BigEndian()
    {
        Span<byte> buffer = stackalloc byte[sizeof(ulong)];
        CopyToBuffer(buffer);
        return BinaryPrimitives.ReadUInt64BigEndian(buffer);
    }

    public ulong ReadUInt64LittleEndian()
    {
        Span<byte> buffer = stackalloc byte[sizeof(ulong)];
        CopyToBuffer(buffer);
        return BinaryPrimitives.ReadUInt64LittleEndian(buffer);
    }

    public byte ReadUInt8()
    {
        return GetNextByte();
    }

    private byte[] ReadExactBytes(int length)
    {
        if (length < 0) throw new ArgumentOutOfRangeException(nameof(length), "Length must be >= 0.");
        if (length > Remaining)
            throw new EndOfStreamException($"Cannot read {length} bytes at position {Position} (length {Length}).");
        var result = new byte[length];
        CopyToBuffer(result);
        return result;
    }

    private void CopyToBuffer(Span<byte> buffer)
    {
        if (buffer.Length > Remaining)
            throw new EndOfStreamException($"Cannot read {buffer.Length} bytes at position {Position} (length {Length}).");
        for (var i = 0; i < buffer.Length; i++)
        {
            buffer[i] = GetNextByte();
        }
    }

    private byte GetNextByte()
    {
        var ctx = Context;
        var pos = Pointer.Current;
        if ((uint)pos >= (uint)ctx.Count)
            throw new EndOfStreamException($"End of stream at position {pos} (length {ctx.Count}).");
        var value = ctx[pos];
        Pointer.Advance();
        return value;
    }
}
