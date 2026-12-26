using System.Buffers;
using System.Buffers.Binary;
using System.Collections;
using System.Runtime.InteropServices;
using System.Text;
namespace StreamScribe.Stream.Generic;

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
        ScribeFloatPrimitives.WriteDoubleBigEndian(span, value);
        _writer.Advance(sizeof(double));
        return this;
    }

    /// <inheritdoc/>
    public IWriteContext WriteDoubleLittleEndian(double value)
    {
        var span = _writer.GetSpan(sizeof(double));
        ScribeFloatPrimitives.WriteDoubleLittleEndian(span, value);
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
        ScribeFloatPrimitives.WriteSingleBigEndian(span, value);
        _writer.Advance(sizeof(float));
        return this;
    }

    /// <inheritdoc/>
    public IWriteContext WriteSingleLittleEndian(float value)
    {
        var span = _writer.GetSpan(sizeof(float));
        ScribeFloatPrimitives.WriteSingleLittleEndian(span, value);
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
