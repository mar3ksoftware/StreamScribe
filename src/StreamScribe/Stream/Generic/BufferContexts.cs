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
