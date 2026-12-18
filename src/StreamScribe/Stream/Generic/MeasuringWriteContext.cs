using System.Buffers;
using System.Buffers.Binary;
using System.Collections;
using System.Runtime.InteropServices;
using System.Text;
namespace StreamScribe.Stream.Generic;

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
