using System.Buffers;
using System.Buffers.Binary;
using System.Collections;
using System.Runtime.InteropServices;
using System.Text;

namespace StreamScribe.Stream.Generic;

/// <summary>
/// Internal signal that a destination span filled up mid-write (small buffer,
/// or the encoded form grew between passes). Never escapes the serializer's
/// span entry points, which translate it to <see cref="ArgumentException"/>
/// (or <c>false</c> for the Try variant).
/// </summary>
internal sealed class DestinationTooSmallException : InvalidOperationException
{
    internal DestinationTooSmallException()
        : base("The destination span is too small for the serialized form.")
    {
    }
}

/// <summary>
/// Internal control-flow signal: a byte-inspecting operation was attempted on
/// a <see cref="MeasuringWriteContext"/>, so the size cannot be measured
/// without writing. Never escapes the serializer.
/// </summary>
internal sealed class MeasureFallbackException : Exception
{
    internal MeasureFallbackException(string message)
        : base(message)
    {
    }
}

/// <summary>
/// Zero-copy <see cref="IWriteContext"/> over a raw destination span (the 3.0
/// span-first write path): a cursor over pinned memory, every primitive
/// encoded in place — no staging buffer, no intermediate copy, no per-write
/// allocation. Overflow throws <see cref="DestinationTooSmallException"/>.
/// Instances are only used inside a caller-owned <c>fixed</c> pinning scope
/// (or pin their own cloned array, freed by <see cref="Dispose"/>).
/// </summary>
internal sealed unsafe class PointerWriteContext : IWriteContext, IStreamContext, ISpanWriteTarget, IDisposable
{
    private byte* _ptr;
    private readonly int _length;
    private int _written;
    private GCHandle _handle;
    private bool _disposed;

    internal PointerWriteContext(byte* ptr, int length)
    {
        _ptr = ptr;
        _length = length;
    }

    private PointerWriteContext(byte* ptr, int length, GCHandle handle, int written)
    {
        _ptr = ptr;
        _length = length;
        _handle = handle;
        _written = written;
    }

    /// <summary>Bytes written so far.</summary>
    internal int WrittenCount => _written;

    private Span<byte> DestSpan => new Span<byte>(_ptr, _length);

    private void Ensure(int size)
    {
        if (size < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(size));
        }

        if (size > _length - _written)
        {
            throw new DestinationTooSmallException();
        }
    }

    private Span<byte> RemainingSpan(int size)
    {
        Ensure(size);
        return DestSpan.Slice(_written, size);
    }

    /// <inheritdoc/>
    public IWriteContext FillWith(byte value)
    {
        // The destination span is rewritable, mirroring stream-context semantics.
        DestSpan.Slice(0, _written).Fill(value);
        return this;
    }

    /// <inheritdoc/>
    public IWriteContext WriteBytes(IEnumerable<byte> context)
    {
        ArgumentNullException.ThrowIfNull(context);
        switch (context)
        {
            case byte[] arr:
                WriteAll(arr);
                break;
            case ArraySegment<byte> segment:
                WriteAll(segment.AsSpan());
                break;
            case List<byte> list:
                WriteAll(CollectionsMarshal.AsSpan(list));
                break;
            default:
                foreach (var b in context)
                {
                    WriteUInt8(b);
                }

                break;
        }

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
        BinaryPrimitives.WriteDoubleBigEndian(RemainingSpan(sizeof(double)), value);
        _written += sizeof(double);
        return this;
    }

    /// <inheritdoc/>
    public IWriteContext WriteDoubleLittleEndian(double value)
    {
        BinaryPrimitives.WriteDoubleLittleEndian(RemainingSpan(sizeof(double)), value);
        _written += sizeof(double);
        return this;
    }

    /// <inheritdoc/>
    public IWriteContext WriteInt16BigEndian(short value)
    {
        BinaryPrimitives.WriteInt16BigEndian(RemainingSpan(sizeof(short)), value);
        _written += sizeof(short);
        return this;
    }

    /// <inheritdoc/>
    public IWriteContext WriteInt16LittleEndian(short value)
    {
        BinaryPrimitives.WriteInt16LittleEndian(RemainingSpan(sizeof(short)), value);
        _written += sizeof(short);
        return this;
    }

    /// <inheritdoc/>
    public IWriteContext WriteInt32BigEndian(int value)
    {
        BinaryPrimitives.WriteInt32BigEndian(RemainingSpan(sizeof(int)), value);
        _written += sizeof(int);
        return this;
    }

    /// <inheritdoc/>
    public IWriteContext WriteInt32LittleEndian(int value)
    {
        BinaryPrimitives.WriteInt32LittleEndian(RemainingSpan(sizeof(int)), value);
        _written += sizeof(int);
        return this;
    }

    /// <inheritdoc/>
    public IWriteContext WriteInt64BigEndian(long value)
    {
        BinaryPrimitives.WriteInt64BigEndian(RemainingSpan(sizeof(long)), value);
        _written += sizeof(long);
        return this;
    }

    /// <inheritdoc/>
    public IWriteContext WriteInt64LittleEndian(long value)
    {
        BinaryPrimitives.WriteInt64LittleEndian(RemainingSpan(sizeof(long)), value);
        _written += sizeof(long);
        return this;
    }

    /// <inheritdoc/>
    public IWriteContext WriteInt8(sbyte value)
    {
        Ensure(1);
        DestSpan[_written++] = (byte)value;
        return this;
    }

    /// <inheritdoc/>
    public IWriteContext WriteSingleBigEndian(float value)
    {
        BinaryPrimitives.WriteSingleBigEndian(RemainingSpan(sizeof(float)), value);
        _written += sizeof(float);
        return this;
    }

    /// <inheritdoc/>
    public IWriteContext WriteSingleLittleEndian(float value)
    {
        BinaryPrimitives.WriteSingleLittleEndian(RemainingSpan(sizeof(float)), value);
        _written += sizeof(float);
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
        BinaryPrimitives.WriteUInt16BigEndian(RemainingSpan(sizeof(ushort)), value);
        _written += sizeof(ushort);
        return this;
    }

    /// <inheritdoc/>
    public IWriteContext WriteUInt16LittleEndian(ushort value)
    {
        BinaryPrimitives.WriteUInt16LittleEndian(RemainingSpan(sizeof(ushort)), value);
        _written += sizeof(ushort);
        return this;
    }

    /// <inheritdoc/>
    public IWriteContext WriteUInt32BigEndian(uint value)
    {
        BinaryPrimitives.WriteUInt32BigEndian(RemainingSpan(sizeof(uint)), value);
        _written += sizeof(uint);
        return this;
    }

    /// <inheritdoc/>
    public IWriteContext WriteUInt32LittleEndian(uint value)
    {
        BinaryPrimitives.WriteUInt32LittleEndian(RemainingSpan(sizeof(uint)), value);
        _written += sizeof(uint);
        return this;
    }

    /// <inheritdoc/>
    public IWriteContext WriteUInt64BigEndian(ulong value)
    {
        BinaryPrimitives.WriteUInt64BigEndian(RemainingSpan(sizeof(ulong)), value);
        _written += sizeof(ulong);
        return this;
    }

    /// <inheritdoc/>
    public IWriteContext WriteUInt64LittleEndian(ulong value)
    {
        BinaryPrimitives.WriteUInt64LittleEndian(RemainingSpan(sizeof(ulong)), value);
        _written += sizeof(ulong);
        return this;
    }

    /// <inheritdoc/>
    public IWriteContext WriteUInt8(byte value)
    {
        Ensure(1);
        DestSpan[_written++] = value;
        return this;
    }

    // ISpanWriteTarget over the remaining destination span.
    public Span<byte> GetSpan(int sizeHint)
    {
        Ensure(sizeHint);
        return DestSpan.Slice(_written);
    }

    public void Advance(int count)
    {
        Ensure(count);
        _written += count;
    }

    // IStreamContext over the written prefix.
    public byte this[int index]
    {
        get
        {
            if ((uint)index >= (uint)_written)
                throw new EndOfStreamException($"Index {index} is outside the stream (length {_written}).");
            return DestSpan[index];
        }
    }

    public int Length => _written;

    public int Position => _written;

    public int Remaining => _length - _written;

    public IEnumerator<byte> GetEnumerator()
        => ((IEnumerable<byte>)DestSpan.Slice(0, _written).ToArray()).GetEnumerator();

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
        var copy = DestSpan.Slice(0, _written).ToArray();
        var handle = GCHandle.Alloc(copy, GCHandleType.Pinned);
        var ptr = (byte*)handle.AddrOfPinnedObject();
        return new PointerWriteContext(ptr, _written, handle, _written);
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        if (_handle.IsAllocated)
        {
            _handle.Free();
        }

        _ptr = null;
    }

    private void WriteAll(ReadOnlySpan<byte> source)
    {
        Ensure(source.Length);
        source.CopyTo(DestSpan.Slice(_written));
        _written += source.Length;
    }
}

/// <summary>
/// Counting <see cref="IWriteContext"/> backing
/// <c>ScribeSerializer.GetSerializedSize</c>: every write only advances a byte
/// counter (fixed-size writes add their size, strings their encoded lengths),
/// so the exact encoded length is learned without materializing any bytes.
/// Byte-inspecting operations (indexer, enumeration — used by read-back
/// converters such as CRC32) abort with <see cref="MeasureFallbackException"/>.
/// </summary>
internal sealed class MeasuringWriteContext : IWriteContext, IStreamContext, ISpanWriteTarget, IDisposable
{
    private int _count;
    private byte[]? _scratch;

    internal MeasuringWriteContext()
    {
    }

    private MeasuringWriteContext(int count)
    {
        _count = count;
    }

    /// <summary>Total encoded length measured so far.</summary>
    internal int Count => _count;

    /// <inheritdoc/>
    public IWriteContext FillWith(byte value)
    {
        // Overwriting already-written bytes does not change the length.
        return this;
    }

    /// <inheritdoc/>
    public IWriteContext WriteBytes(IEnumerable<byte> context)
    {
        ArgumentNullException.ThrowIfNull(context);
        switch (context)
        {
            case byte[] arr:
                _count += arr.Length;
                break;
            case ArraySegment<byte> segment:
                _count += segment.Count;
                break;
            case List<byte> list:
                _count += list.Count;
                break;
            default:
                foreach (var b in context)
                {
                    _count++;
                }

                break;
        }

        return this;
    }

    /// <inheritdoc/>
    public IWriteContext WriteBytes(Span<byte> context)
    {
        _count += context.Length;
        return this;
    }

    /// <inheritdoc/>
    public IWriteContext WriteDoubleBigEndian(double value) { _count += sizeof(double); return this; }

    /// <inheritdoc/>
    public IWriteContext WriteDoubleLittleEndian(double value) { _count += sizeof(double); return this; }

    /// <inheritdoc/>
    public IWriteContext WriteInt16BigEndian(short value) { _count += sizeof(short); return this; }

    /// <inheritdoc/>
    public IWriteContext WriteInt16LittleEndian(short value) { _count += sizeof(short); return this; }

    /// <inheritdoc/>
    public IWriteContext WriteInt32BigEndian(int value) { _count += sizeof(int); return this; }

    /// <inheritdoc/>
    public IWriteContext WriteInt32LittleEndian(int value) { _count += sizeof(int); return this; }

    /// <inheritdoc/>
    public IWriteContext WriteInt64BigEndian(long value) { _count += sizeof(long); return this; }

    /// <inheritdoc/>
    public IWriteContext WriteInt64LittleEndian(long value) { _count += sizeof(long); return this; }

    /// <inheritdoc/>
    public IWriteContext WriteInt8(sbyte value) { _count += 1; return this; }

    /// <inheritdoc/>
    public IWriteContext WriteSingleBigEndian(float value) { _count += sizeof(float); return this; }

    /// <inheritdoc/>
    public IWriteContext WriteSingleLittleEndian(float value) { _count += sizeof(float); return this; }

    /// <inheritdoc/>
    [System.Obsolete("Legacy byte-reversing string encoding, only correct for single-byte encodings. Use WriteStringU8/U16/U32 (UTF-8, length-prefixed) or the attribute serializer instead.")]
    public IWriteContext WriteStringBigEndian(ReadOnlySpan<char> context)
        => WriteStringBigEndian(context, Encoding.ASCII);

    /// <inheritdoc/>
    [System.Obsolete("Legacy byte-reversing string encoding, only correct for single-byte encodings. Use WriteStringU8/U16/U32 (UTF-8, length-prefixed) or the attribute serializer instead.")]
    public IWriteContext WriteStringBigEndian(ReadOnlySpan<char> context, Encoding encoding)
    {
        ArgumentNullException.ThrowIfNull(encoding);
        _count += encoding.GetByteCount(context.ToString());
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
        _count += length;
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
        _count += encoding.GetByteCount(context.ToString());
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
        _count += length;
        return this;
    }

    /// <inheritdoc/>
    public IWriteContext WriteUInt16BigEndian(ushort value) { _count += sizeof(ushort); return this; }

    /// <inheritdoc/>
    public IWriteContext WriteUInt16LittleEndian(ushort value) { _count += sizeof(ushort); return this; }

    /// <inheritdoc/>
    public IWriteContext WriteUInt64BigEndian(ulong value) { _count += sizeof(ulong); return this; }

    /// <inheritdoc/>
    public IWriteContext WriteUInt64LittleEndian(ulong value) { _count += sizeof(ulong); return this; }

    /// <inheritdoc/>
    public IWriteContext WriteUInt32BigEndian(uint value) { _count += sizeof(uint); return this; }

    /// <inheritdoc/>
    public IWriteContext WriteUInt32LittleEndian(uint value) { _count += sizeof(uint); return this; }

    /// <inheritdoc/>
    public IWriteContext WriteUInt8(byte value) { _count += 1; return this; }

    // ISpanWriteTarget over a reusable scratch buffer: payload writers encode
    // into it and Advance() only moves the counter.
    public Span<byte> GetSpan(int sizeHint)
    {
        if (sizeHint < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(sizeHint), "Size hint must be >= 0.");
        }

        if (_scratch is null || _scratch.Length < sizeHint)
        {
            if (_scratch is not null)
            {
                ArrayPool<byte>.Shared.Return(_scratch);
            }

            _scratch = ArrayPool<byte>.Shared.Rent(Math.Max(sizeHint, 1));
        }

        return _scratch.AsSpan();
    }

    public void Advance(int count)
    {
        if (count < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(count), "Advance count must be >= 0.");
        }

        _count += count;
    }

    // IStreamContext: lengths are real; byte access aborts the measure pass.
    public byte this[int index] => throw new MeasureFallbackException(
        "Byte access is not available during the measure pass.");

    public int Length => _count;

    public int Position => _count;

    public int Remaining => 0;

    public IEnumerator<byte> GetEnumerator() => throw new MeasureFallbackException(
        "Byte enumeration is not available during the measure pass.");

    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

    public bool Equals(IStreamContext? other)
    {
        if (other is null) return false;
        if (ReferenceEquals(this, other)) return true;
        if (other.Length != _count) return false;
        throw new MeasureFallbackException("Byte comparison is not available during the measure pass.");
    }

    public object Clone() => new MeasuringWriteContext(_count);

    public void Dispose()
    {
        var scratch = _scratch;
        _scratch = null;
        if (scratch is not null)
        {
            ArrayPool<byte>.Shared.Return(scratch);
        }
    }
}
