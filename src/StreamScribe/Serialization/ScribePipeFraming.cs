using System.Buffers;
using System.Buffers.Binary;
using System.IO.Pipelines;
using System.Runtime.CompilerServices;
using StreamScribe.Stream.Generic;

namespace StreamScribe.Serialization;

/// <summary>Reads and writes the same frames as <see cref="ScribeFraming"/> over pipelines.</summary>
/// <remarks>
/// Frames are byte-identical to the <see cref="ScribeFraming"/> contract (4-byte
/// little-endian payload length followed by the model payload), so a pipe peer and
/// a stream peer can share one protocol implementation.
/// </remarks>
public static class ScribePipeFraming
{
    /// <summary>Writes and flushes one frame, waiting for pipe backpressure.</summary>
    /// <typeparam name="T">The annotated model type.</typeparam>
    /// <param name="destination">The pipe writer to send to.</param>
    /// <param name="value">The value to send. Must not be <c>null</c>.</param>
    /// <param name="cancellationToken">Cancellation token checked before writing and passed to the flush.</param>
    /// <exception cref="ScribeSerializationException">The type is not annotated or the value cannot be encoded.</exception>
    /// <exception cref="ArgumentNullException"><paramref name="destination"/> is <c>null</c>.</exception>
    /// <exception cref="IOException">The destination reader completed before accepting the frame.</exception>
    /// <exception cref="OperationCanceledException">The operation was canceled before or during the flush.</exception>
    /// <remarks>Does not complete the writer. Cancellation after writing does not roll back bytes.</remarks>
    public static async ValueTask WriteMessageAsync<T>(PipeWriter destination, T value, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(destination);
        cancellationToken.ThrowIfCancellationRequested();
        using var payload = new PooledBufferWriter();
        ScribeSerializer.SerializeTo(value, payload);
        BinaryPrimitives.WriteUInt32LittleEndian(destination.GetSpan(4), (uint)payload.WrittenCount);
        destination.Advance(4);
        destination.Write(payload.WrittenSpan);
        var flush = await destination.FlushAsync(cancellationToken).ConfigureAwait(false);
        if (flush.IsCanceled)
        {
            throw new OperationCanceledException(cancellationToken);
        }
        if (flush.IsCompleted)
        {
            throw new IOException("The destination reader completed before accepting the frame.");
        }
    }

    /// <summary>Reads one frame, throwing if the source ends before a complete frame arrives.</summary>
    /// <typeparam name="T">The annotated model type.</typeparam>
    /// <param name="source">The pipe reader to read from.</param>
    /// <param name="options">Safety limits, or <c>null</c> for <see cref="ScribeSerializerOptions.Default"/>.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The decoded value.</returns>
    /// <exception cref="ScribeSerializationException">The type is not annotated, the model is invalid, or a safety limit is exceeded.</exception>
    /// <exception cref="ArgumentNullException"><paramref name="source"/> is <c>null</c>.</exception>
    /// <exception cref="EndOfStreamException">The source ends before the frame is complete.</exception>
    /// <remarks>Leaves the reader open. Abandon the framing stream after cancellation or a malformed frame.</remarks>
    public static async Task<T> ReadMessageAsync<T>(PipeReader source, ScribeSerializerOptions? options = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(source);
        using var stream = source.AsStream(leaveOpen: true);
        return await ScribeFraming.ReadMessageAsync<T>(stream, options, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Reads frames until clean EOF, leaving the caller-owned reader open.</summary>
    /// <typeparam name="T">The annotated model type.</typeparam>
    /// <param name="source">The pipe reader to read from.</param>
    /// <param name="options">Safety limits, or <c>null</c> for <see cref="ScribeSerializerOptions.Default"/>.</param>
    /// <param name="cancellationToken">Cancellation token (honored via <see cref="IAsyncEnumerable{T}"/> enumeration).</param>
    /// <returns>Each decoded frame, in order. A clean end of stream ends the sequence.</returns>
    /// <exception cref="ScribeSerializationException">The type is not annotated, the model is invalid, or a safety limit is exceeded.</exception>
    /// <exception cref="ArgumentNullException"><paramref name="source"/> is <c>null</c>.</exception>
    /// <exception cref="EndOfStreamException">A frame is truncated mid-header or mid-payload.</exception>
    /// <remarks>Uses incremental stream reads so frames larger than the pipe pause threshold do not deadlock.</remarks>
    public static async IAsyncEnumerable<T> ReadMessagesAsync<T>(PipeReader source, ScribeSerializerOptions? options = null,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(source);
        using var stream = source.AsStream(leaveOpen: true);
        await foreach (var item in ScribeFraming.ReadMessagesAsync<T>(stream, options, cancellationToken).ConfigureAwait(false))
        {
            yield return item;
        }
    }
}
