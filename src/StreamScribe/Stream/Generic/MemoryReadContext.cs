using System.Buffers;
using System.Buffers.Binary;
using System.Collections;
using System.Runtime.InteropServices;
using System.Text;
namespace StreamScribe.Stream.Generic;

/// <summary>
/// <see cref="IReadContext"/>/<see cref="IStreamContext"/> over a <see cref="ReadOnlyMemory{T}"/> (the 3.0
/// span-first read path). Primitives are decoded directly from spans; no input
/// copy is made. <see cref="ReadBytes"/> returns a zero-copy
/// <see cref="ArraySegment{T}"/> when the source memory is array-backed (the
/// segment aliases the caller's array — consumers must not mutate it while
/// reading), and copies otherwise.
/// </summary>
internal unsafe sealed class MemoryReadContext : IReadContext, IStreamContext
{
    private readonly ReadOnlyMemory<byte> _data;
    private readonly byte* _spanPtr;
    private readonly int _length;
    private int _position;

    internal MemoryReadContext(ReadOnlyMemory<byte> data)
    {
        _data = data;
        _length = data.Length;
    }

    /// <summary>Creates a context directly over a pinned span (zero-copy). The caller must keep the pin alive for the whole synchronous read.</summary>
    /// <param name="ptr">Pointer to the first byte (null only when <paramref name="length"/> is 0).</param>
    /// <param name="length">Span length in bytes.</param>
    internal MemoryReadContext(byte* ptr, int length)
    {
        _spanPtr = ptr;
        _length = length;
    }

    private ReadOnlySpan<byte> DataSpan => _spanPtr != null ? new ReadOnlySpan<byte>(_spanPtr, _length) : _data.Span;

    public int Length => _length;

    public int Position => _position;

    public int Remaining => _length - _position;

    public byte this[int index]
    {
        get
        {
            if ((uint)index >= (uint)_length)
                throw new EndOfStreamException($"Index {index} is outside the stream (length {_length}).");
            return DataSpan[index];
        }
    }

    public IEnumerator<byte> GetEnumerator() => new MemoryEnumerator(this);

    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

    public bool Equals(IStreamContext? other)
    {
        if (other is null) return false;
        if (ReferenceEquals(this, other)) return true;
        if (other.Length != Length) return false;
        for (var i = 0; i < Length; i++)
        {
            if (this[i] != other[i]) return false;
        }

        return true;
    }

    public object Clone()
    {
        var clone = _spanPtr != null ? new MemoryReadContext(_spanPtr, _length) : new MemoryReadContext(_data);
        clone._position = _position;
        return clone;
    }

    public void Dispose()
    {
        // Borrowed memory: nothing to release.
    }

    private sealed class MemoryEnumerator(MemoryReadContext context) : IEnumerator<byte>
    {
        private int _index = -1;

        public byte Current => context.DataSpan[_index];

        object? IEnumerator.Current => Current;

        public bool MoveNext() => ++_index < context.Length;

        public void Reset() => _index = -1;

        public void Dispose()
        {
        }
    }

    /// <inheritdoc/>
    public void MoveBy(int offset)
    {
        var target = _position + offset;
        if ((uint)target > (uint)_length)
        {
            throw new ArgumentOutOfRangeException(nameof(offset),
                $"Offset {offset} moves outside the data (position {_position}, length {_length}).");
        }

        _position = target;
    }

    /// <inheritdoc/>
    public void MoveTo(int position)
    {
        if ((uint)position > (uint)_length)
        {
            throw new ArgumentOutOfRangeException(nameof(position),
                $"Position {position} is outside the data (length {_length}).");
        }

        _position = position;
    }

    /// <inheritdoc/>
    public IEnumerable<byte> ReadBytes(int amount)
    {
        if (amount < 0) throw new ArgumentOutOfRangeException(nameof(amount), "Amount must be >= 0.");
        if (amount == 0) return Array.Empty<byte>();
        if (amount > Remaining)
            throw new EndOfStreamException($"Cannot read {amount} bytes at position {_position} (length {_length}).");

        var start = _position;
        _position += amount;
        if (_spanPtr != null)
        {
            return DataSpan.Slice(start, amount).ToArray();
        }

        var slice = _data.Slice(start, amount);
        return MemoryMarshal.TryGetArray(slice, out var segment)
            ? segment
            : slice.ToArray();
    }

    /// <inheritdoc/>
    public double ReadDoubleBigEndian() => ScribeFloatPrimitives.ReadDoubleBigEndian(ReadExactSpan(sizeof(double)));

    /// <inheritdoc/>
    public double ReadDoubleLittleEndian() => ScribeFloatPrimitives.ReadDoubleLittleEndian(ReadExactSpan(sizeof(double)));

    /// <inheritdoc/>
    public short ReadInt16BigEndian() => BinaryPrimitives.ReadInt16BigEndian(ReadExactSpan(sizeof(short)));

    /// <inheritdoc/>
    public short ReadInt16LittleEndian() => BinaryPrimitives.ReadInt16LittleEndian(ReadExactSpan(sizeof(short)));

    /// <inheritdoc/>
    public int ReadInt32BigEndian() => BinaryPrimitives.ReadInt32BigEndian(ReadExactSpan(sizeof(int)));

    /// <inheritdoc/>
    public int ReadInt32LittleEndian() => BinaryPrimitives.ReadInt32LittleEndian(ReadExactSpan(sizeof(int)));

    /// <inheritdoc/>
    public long ReadInt64BigEndian() => BinaryPrimitives.ReadInt64BigEndian(ReadExactSpan(sizeof(long)));

    /// <inheritdoc/>
    public long ReadInt64LittleEndian() => BinaryPrimitives.ReadInt64LittleEndian(ReadExactSpan(sizeof(long)));

    /// <inheritdoc/>
    public sbyte ReadInt8() => (sbyte)ReadUInt8();

    /// <inheritdoc/>
    public float ReadSingleBigEndian() => ScribeFloatPrimitives.ReadSingleBigEndian(ReadExactSpan(sizeof(float)));

    /// <inheritdoc/>
    public float ReadSingleLittleEndian() => ScribeFloatPrimitives.ReadSingleLittleEndian(ReadExactSpan(sizeof(float)));

    /// <inheritdoc/>
    [System.Obsolete("Legacy byte-reversing string encoding, only correct for single-byte encodings. Use ReadStringU8/U16/U32 (UTF-8, length-prefixed) or the attribute serializer instead.")]
    public string ReadStringBigEndian(int length)
        => ReadStringBigEndian(length, Encoding.ASCII);

    /// <inheritdoc/>
    [System.Obsolete("Legacy byte-reversing string encoding, only correct for single-byte encodings. Use ReadStringU8/U16/U32 (UTF-8, length-prefixed) or the attribute serializer instead.")]
    public string ReadStringBigEndian(int length, Encoding encoding)
    {
        ArgumentNullException.ThrowIfNull(encoding);
        var bytes = ReadExactArray(length);
        if (BitConverter.IsLittleEndian)
        {
            bytes.AsSpan().Reverse();
        }

        return encoding.GetString(bytes);
    }

    /// <inheritdoc/>
    [System.Obsolete("Legacy byte-reversing string encoding, only correct for single-byte encodings. Use ReadStringU8/U16/U32 (UTF-8, length-prefixed) or the attribute serializer instead.")]
    public string ReadStringLittleEndian(int length)
        => ReadStringLittleEndian(length, Encoding.ASCII);

    /// <inheritdoc/>
    [System.Obsolete("Legacy byte-reversing string encoding, only correct for single-byte encodings. Use ReadStringU8/U16/U32 (UTF-8, length-prefixed) or the attribute serializer instead.")]
    public string ReadStringLittleEndian(int length, Encoding encoding)
    {
        ArgumentNullException.ThrowIfNull(encoding);
        var bytes = ReadExactArray(length);
        if (!BitConverter.IsLittleEndian)
        {
            bytes.AsSpan().Reverse();
        }

        return encoding.GetString(bytes);
    }

    /// <inheritdoc/>
    public ushort ReadUInt16BigEndian() => BinaryPrimitives.ReadUInt16BigEndian(ReadExactSpan(sizeof(ushort)));

    /// <inheritdoc/>
    public ushort ReadUInt16LittleEndian() => BinaryPrimitives.ReadUInt16LittleEndian(ReadExactSpan(sizeof(ushort)));

    /// <inheritdoc/>
    public uint ReadUInt32BigEndian() => BinaryPrimitives.ReadUInt32BigEndian(ReadExactSpan(sizeof(uint)));

    /// <inheritdoc/>
    public uint ReadUInt32LittleEndian() => BinaryPrimitives.ReadUInt32LittleEndian(ReadExactSpan(sizeof(uint)));

    /// <inheritdoc/>
    public ulong ReadUInt64BigEndian() => BinaryPrimitives.ReadUInt64BigEndian(ReadExactSpan(sizeof(ulong)));

    /// <inheritdoc/>
    public ulong ReadUInt64LittleEndian() => BinaryPrimitives.ReadUInt64LittleEndian(ReadExactSpan(sizeof(ulong)));

    /// <inheritdoc/>
    public byte ReadUInt8()
    {
        if ((uint)_position >= (uint)_length)
            throw new EndOfStreamException($"End of stream at position {_position} (length {_length}).");

        return DataSpan[_position++];
    }

    /// <summary>Reads exactly <paramref name="size"/> bytes as a zero-copy span (span-first fast path).</summary>
    internal ReadOnlySpan<byte> ReadSpanExact(int size) => ReadExactSpan(size);

    private ReadOnlySpan<byte> ReadExactSpan(int size)
    {
        if (size > Remaining)
            throw new EndOfStreamException($"Cannot read {size} bytes at position {_position} (length {_length}).");

        var span = DataSpan.Slice(_position, size);
        _position += size;
        return span;
    }

    private byte[] ReadExactArray(int length)
    {
        if (length < 0) throw new ArgumentOutOfRangeException(nameof(length), "Length must be >= 0.");
        if (length > Remaining)
            throw new EndOfStreamException($"Cannot read {length} bytes at position {_position} (length {_length}).");

        var result = DataSpan.Slice(_position, length).ToArray();
        _position += length;
        return result;
    }
}
