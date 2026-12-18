using System.Buffers;
using System.Buffers.Binary;
using System.Collections;
using System.Runtime.InteropServices;
using System.Text;

namespace StreamScribe.Stream.Generic;

/// <summary>
/// Append-only <c>IBufferWriter&lt;byte&gt;</c> over an <see cref="ArrayPool{T}"/>-rented
/// array. The 3.0 fast paths stage serialization here (preserving
/// <c>SerializeTo</c>'s destination-untouched-on-failure guarantee) without a
/// <c>MemoryStream</c> or a <c>byte[]</c> intermediate.
/// </summary>
internal sealed class PooledBufferWriter : IBufferWriter<byte>, IDisposable
{
    private const int MinimumCapacity = 256;

    private byte[]? _buffer;
    private int _written;
    private bool _disposed;

    /// <summary>Rents a pooled buffer with at least <paramref name="minimumCapacity"/> bytes.</summary>
    internal PooledBufferWriter(int minimumCapacity = MinimumCapacity)
    {
        _buffer = ArrayPool<byte>.Shared.Rent(Math.Max(minimumCapacity, MinimumCapacity));
    }

    /// <summary>Number of bytes written so far.</summary>
    internal int WrittenCount => _written;

    /// <summary>The written bytes. Valid until <see cref="Dispose"/> returns the buffer.</summary>
    internal ReadOnlySpan<byte> WrittenSpan => Buffer.AsSpan(0, _written);

    /// <summary>The written bytes. Valid until <see cref="Dispose"/> returns the buffer.</summary>
    internal ReadOnlyMemory<byte> WrittenMemory => Buffer.AsMemory(0, _written);

    private byte[] Buffer => _buffer ?? throw new ObjectDisposedException(nameof(PooledBufferWriter));

    /// <summary>Overwrites every written byte with <paramref name="value"/> (rewritable-buffer semantics).</summary>
    internal void FillWritten(byte value) => Buffer.AsSpan(0, _written).Fill(value);

    /// <inheritdoc/>
    public Span<byte> GetSpan(int sizeHint = 0)
    {
        // sizeHint 0 must still guarantee progress: BuffersExtensions.Write calls
        // GetSpan() with no hint and throws when a writer returns an empty span
        // (WriteMultiSegment), which a just-filled buffer would otherwise do.
        EnsureCapacity(Math.Max(sizeHint, 1));
        return Buffer.AsSpan(_written);
    }

    /// <inheritdoc/>
    public Memory<byte> GetMemory(int sizeHint = 0)
    {
        EnsureCapacity(Math.Max(sizeHint, 1));
        return Buffer.AsMemory(_written);
    }

    /// <inheritdoc/>
    public void Advance(int count)
    {
        var buffer = Buffer;
        if ((uint)count > (uint)(buffer.Length - _written))
        {
            throw new ArgumentOutOfRangeException(nameof(count),
                "Advance count exceeds the space obtained from GetSpan/GetMemory.");
        }

        _written += count;
    }

    private void EnsureCapacity(int sizeHint)
    {
        if (sizeHint < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(sizeHint), "Size hint must be >= 0.");
        }

        var buffer = Buffer;
        if (_written + sizeHint <= buffer.Length)
        {
            return;
        }

        var newSize = Math.Max(_written + sizeHint, Math.Max(buffer.Length * 2, MinimumCapacity));
        var bigger = ArrayPool<byte>.Shared.Rent(newSize);
        buffer.AsSpan(0, _written).CopyTo(bigger);
        ArrayPool<byte>.Shared.Return(buffer);
        _buffer = bigger;
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        var buffer = _buffer;
        _buffer = null;
        if (buffer is not null)
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }
    }
}

/// <summary>
/// <see cref="IWriteContext"/>/<see cref="IStreamContext"/> over a <see cref="PooledBufferWriter"/> (the 3.0
/// span-first write path). Every primitive is written with a single
/// <c>GetSpan</c>/<c>Advance</c> pair — no per-byte routing through a list-backed
/// stream context.
/// </summary>
internal sealed class BufferWriteContext : IWriteContext, IStreamContext, ISpanWriteTarget
{
    private readonly PooledBufferWriter _writer;

    internal BufferWriteContext(PooledBufferWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        _writer = writer;
    }

    // ISpanWriteTarget: hand destination spans to payload writers (direct UTF-8).
    public Span<byte> GetSpan(int sizeHint) => _writer.GetSpan(sizeHint);

    public void Advance(int count) => _writer.Advance(count);

    /// <inheritdoc/>
    public IWriteContext FillWith(byte value)
    {
        // The pooled staging buffer is rewritable, so FillWith keeps its
        // stream-context semantics (overwrite everything written so far).
        _writer.FillWritten(value);
        return this;
    }

    /// <inheritdoc/>
    public IWriteContext WriteBytes(IEnumerable<byte> context)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (context is byte[] arr)
        {
            WriteAll(arr);
            return this;
        }

        if (context is ArraySegment<byte> segment)
        {
            WriteAll(segment.AsSpan());
            return this;
        }

        if (context is List<byte> list)
        {
            WriteAll(CollectionsMarshal.AsSpan(list));
            return this;
        }

        WriteAll(context.ToArray());
        return this;
    }

    /// <inheritdoc/>
    public IWriteContext WriteBytes(Span<byte> context)
    {
        WriteAll(context);
        return this;
    }

    /// <inheritdoc/>
    public IWriteContext WriteDoubleBigEndian(double value)
    {
        var span = _writer.GetSpan(sizeof(double));
        BinaryPrimitives.WriteDoubleBigEndian(span, value);
        _writer.Advance(sizeof(double));
        return this;
    }

    /// <inheritdoc/>
    public IWriteContext WriteDoubleLittleEndian(double value)
    {
        var span = _writer.GetSpan(sizeof(double));
        BinaryPrimitives.WriteDoubleLittleEndian(span, value);
        _writer.Advance(sizeof(double));
        return this;
    }

    /// <inheritdoc/>
    public IWriteContext WriteInt16BigEndian(short value)
    {
        var span = _writer.GetSpan(sizeof(short));
        BinaryPrimitives.WriteInt16BigEndian(span, value);
        _writer.Advance(sizeof(short));
        return this;
    }

    /// <inheritdoc/>
    public IWriteContext WriteInt16LittleEndian(short value)
    {
        var span = _writer.GetSpan(sizeof(short));
        BinaryPrimitives.WriteInt16LittleEndian(span, value);
        _writer.Advance(sizeof(short));
        return this;
    }

    /// <inheritdoc/>
    public IWriteContext WriteInt32BigEndian(int value)
    {
        var span = _writer.GetSpan(sizeof(int));
        BinaryPrimitives.WriteInt32BigEndian(span, value);
        _writer.Advance(sizeof(int));
        return this;
    }

    /// <inheritdoc/>
    public IWriteContext WriteInt32LittleEndian(int value)
    {
        var span = _writer.GetSpan(sizeof(int));
        BinaryPrimitives.WriteInt32LittleEndian(span, value);
        _writer.Advance(sizeof(int));
        return this;
    }

    /// <inheritdoc/>
    public IWriteContext WriteInt64BigEndian(long value)
    {
        var span = _writer.GetSpan(sizeof(long));
        BinaryPrimitives.WriteInt64BigEndian(span, value);
        _writer.Advance(sizeof(long));
        return this;
    }

    /// <inheritdoc/>
    public IWriteContext WriteInt64LittleEndian(long value)
    {
        var span = _writer.GetSpan(sizeof(long));
        BinaryPrimitives.WriteInt64LittleEndian(span, value);
        _writer.Advance(sizeof(long));
        return this;
    }

    /// <inheritdoc/>
    public IWriteContext WriteInt8(sbyte value)
    {
        _writer.GetSpan(1)[0] = (byte)value;
        _writer.Advance(1);
        return this;
    }

    /// <inheritdoc/>
    public IWriteContext WriteSingleBigEndian(float value)
    {
        var span = _writer.GetSpan(sizeof(float));
        BinaryPrimitives.WriteSingleBigEndian(span, value);
        _writer.Advance(sizeof(float));
        return this;
    }

    /// <inheritdoc/>
    public IWriteContext WriteSingleLittleEndian(float value)
    {
        var span = _writer.GetSpan(sizeof(float));
        BinaryPrimitives.WriteSingleLittleEndian(span, value);
        _writer.Advance(sizeof(float));
        return this;
    }

    /// <inheritdoc/>
    [System.Obsolete("Legacy byte-reversing string encoding, only correct for single-byte encodings. Use WriteStringU8/U16/U32 (UTF-8, length-prefixed) or the attribute serializer instead.")]
    public IWriteContext WriteStringBigEndian(ReadOnlySpan<char> context)
        => WriteStringBigEndian(context, Encoding.ASCII);

    /// <inheritdoc/>
    [System.Obsolete("Legacy byte-reversing string encoding, only correct for single-byte encodings. Use WriteStringU8/U16/U32 (UTF-8, length-prefixed) or the attribute serializer instead.")]
    public IWriteContext WriteStringBigEndian(ReadOnlySpan<char> context, Encoding encoding)
    {
        ArgumentNullException.ThrowIfNull(encoding);
        // v1-compatible wire format: ASCII/Latin1 byte order swap for BE on LE hosts.
        var encoded = encoding.GetBytes(context.ToString());
        if (BitConverter.IsLittleEndian) Array.Reverse(encoded);
        WriteAll(encoded);
        return this;
    }

    /// <inheritdoc/>
    [System.Obsolete("Legacy byte-reversing string encoding, only correct for single-byte encodings. Use WriteStringU8/U16/U32 (UTF-8, length-prefixed) or the attribute serializer instead.")]
    public IWriteContext WriteStringBigEndian(int length, ReadOnlySpan<char> context)
        => WriteStringBigEndian(length, context, Encoding.ASCII);

    /// <inheritdoc/>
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
        WriteAll(buffer);
        return this;
    }

    /// <inheritdoc/>
    [System.Obsolete("Legacy byte-reversing string encoding, only correct for single-byte encodings. Use WriteStringU8/U16/U32 (UTF-8, length-prefixed) or the attribute serializer instead.")]
    public IWriteContext WriteStringLittleEndian(ReadOnlySpan<char> context)
        => WriteStringLittleEndian(context, Encoding.ASCII);

    /// <inheritdoc/>
    [System.Obsolete("Legacy byte-reversing string encoding, only correct for single-byte encodings. Use WriteStringU8/U16/U32 (UTF-8, length-prefixed) or the attribute serializer instead.")]
    public IWriteContext WriteStringLittleEndian(ReadOnlySpan<char> context, Encoding encoding)
    {
        ArgumentNullException.ThrowIfNull(encoding);
        var encoded = encoding.GetBytes(context.ToString());
        if (!BitConverter.IsLittleEndian) Array.Reverse(encoded);
        WriteAll(encoded);
        return this;
    }

    /// <inheritdoc/>
    [System.Obsolete("Legacy byte-reversing string encoding, only correct for single-byte encodings. Use WriteStringU8/U16/U32 (UTF-8, length-prefixed) or the attribute serializer instead.")]
    public IWriteContext WriteStringLittleEndian(int length, ReadOnlySpan<char> context)
        => WriteStringLittleEndian(length, context, Encoding.ASCII);

    /// <inheritdoc/>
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
        WriteAll(buffer);
        return this;
    }

    /// <inheritdoc/>
    public IWriteContext WriteUInt16BigEndian(ushort value)
    {
        var span = _writer.GetSpan(sizeof(ushort));
        BinaryPrimitives.WriteUInt16BigEndian(span, value);
        _writer.Advance(sizeof(ushort));
        return this;
    }

    /// <inheritdoc/>
    public IWriteContext WriteUInt16LittleEndian(ushort value)
    {
        var span = _writer.GetSpan(sizeof(ushort));
        BinaryPrimitives.WriteUInt16LittleEndian(span, value);
        _writer.Advance(sizeof(ushort));
        return this;
    }

    /// <inheritdoc/>
    public IWriteContext WriteUInt32BigEndian(uint value)
    {
        var span = _writer.GetSpan(sizeof(uint));
        BinaryPrimitives.WriteUInt32BigEndian(span, value);
        _writer.Advance(sizeof(uint));
        return this;
    }

    /// <inheritdoc/>
    public IWriteContext WriteUInt32LittleEndian(uint value)
    {
        var span = _writer.GetSpan(sizeof(uint));
        BinaryPrimitives.WriteUInt32LittleEndian(span, value);
        _writer.Advance(sizeof(uint));
        return this;
    }

    /// <inheritdoc/>
    public IWriteContext WriteUInt64BigEndian(ulong value)
    {
        var span = _writer.GetSpan(sizeof(ulong));
        BinaryPrimitives.WriteUInt64BigEndian(span, value);
        _writer.Advance(sizeof(ulong));
        return this;
    }

    /// <inheritdoc/>
    public IWriteContext WriteUInt64LittleEndian(ulong value)
    {
        var span = _writer.GetSpan(sizeof(ulong));
        BinaryPrimitives.WriteUInt64LittleEndian(span, value);
        _writer.Advance(sizeof(ulong));
        return this;
    }

    /// <inheritdoc/>
    public IWriteContext WriteUInt8(byte value)
    {
        _writer.GetSpan(1)[0] = value;
        _writer.Advance(1);
        return this;
    }

    // IStreamContext over the pooled staging buffer: the CRC32 converter and
    // other byte-inspecting converters require it (stream is IStreamContext).
    public byte this[int index]
    {
        get
        {
            if ((uint)index >= (uint)_writer.WrittenCount)
                throw new EndOfStreamException($"Index {index} is outside the stream (length {_writer.WrittenCount}).");
            return _writer.WrittenSpan[index];
        }
    }

    public int Length => _writer.WrittenCount;

    public int Position => _writer.WrittenCount;

    public int Remaining => 0;

    public IEnumerator<byte> GetEnumerator()
        => ((IEnumerable<byte>)_writer.WrittenSpan.ToArray()).GetEnumerator();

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
        var writer = new PooledBufferWriter();
        var source = _writer.WrittenSpan;
        source.CopyTo(writer.GetSpan(source.Length));
        writer.Advance(source.Length);
        return new BufferWriteContext(writer);
    }

    public void Dispose()
    {
        // The pooled writer is owned (and disposed) by the caller.
    }

    private void WriteAll(ReadOnlySpan<byte> source)
    {
        // Explicit-hint loop instead of BuffersExtensions.Write: that extension
        // calls GetSpan() with no hint and throws via WriteMultiSegment when a
        // writer returns an empty span at a buffer boundary.
        while (!source.IsEmpty)
        {
            var destination = _writer.GetSpan(source.Length);
            var toCopy = Math.Min(destination.Length, source.Length);
            if (toCopy == 0)
            {
                throw new InvalidOperationException("The buffer writer returned an empty span for a non-empty write.");
            }

            source.Slice(0, toCopy).CopyTo(destination);
            _writer.Advance(toCopy);
            source = source.Slice(toCopy);
        }
    }
}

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
    public double ReadDoubleBigEndian() => BinaryPrimitives.ReadDoubleBigEndian(ReadExactSpan(sizeof(double)));

    /// <inheritdoc/>
    public double ReadDoubleLittleEndian() => BinaryPrimitives.ReadDoubleLittleEndian(ReadExactSpan(sizeof(double)));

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
    public float ReadSingleBigEndian() => BinaryPrimitives.ReadSingleBigEndian(ReadExactSpan(sizeof(float)));

    /// <inheritdoc/>
    public float ReadSingleLittleEndian() => BinaryPrimitives.ReadSingleLittleEndian(ReadExactSpan(sizeof(float)));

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
