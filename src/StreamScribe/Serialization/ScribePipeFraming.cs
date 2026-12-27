using System.Buffers;
using System.IO.Pipelines;
using System.Runtime.CompilerServices;
using StreamScribe.Stream.Generic;

namespace StreamScribe.Serialization;

/// <summary>Reads and writes the same frames as <see cref="ScribeFraming"/> over pipelines.</summary>
/// <remarks>
/// Frames are byte-identical to the <see cref="ScribeFraming"/> contract (by default a 4-byte
/// little-endian payload length followed by the model payload; the
/// <see cref="ScribeFramingOptions"/> overloads select narrower prefixes), so a pipe peer and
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
    [global::System.Diagnostics.CodeAnalysis.DynamicallyAccessedMembers(global::System.Diagnostics.CodeAnalysis.DynamicallyAccessedMemberTypes.All)]
    public static ValueTask WriteMessageAsync<T>(PipeWriter destination, T value, CancellationToken cancellationToken = default)
        => WriteMessageCoreAsync(destination, value, ScribeFramingOptions.Default, cancellationToken);

    /// <summary>Writes and flushes one frame with a configurable length prefix (see <see cref="ScribeFramingOptions"/>), waiting for pipe backpressure.</summary>
    /// <typeparam name="T">The annotated model type.</typeparam>
    /// <param name="destination">The pipe writer to send to.</param>
    /// <param name="value">The value to send. Must not be <c>null</c>.</param>
    /// <param name="framing">Length-prefix options, or <c>null</c> for <see cref="ScribeFramingOptions.Default"/> (4-byte little-endian).</param>
    /// <param name="cancellationToken">Cancellation token checked before writing and passed to the flush.</param>
    /// <exception cref="ScribeSerializationException">The type is not annotated, the value cannot be encoded, or the payload exceeds the maximum the selected length prefix can declare.</exception>
    /// <exception cref="ArgumentNullException"><paramref name="destination"/> is <c>null</c>.</exception>
    /// <exception cref="IOException">The destination reader completed before accepting the frame.</exception>
    /// <exception cref="OperationCanceledException">The operation was canceled before or during the flush.</exception>
    /// <remarks>Does not complete the writer. Cancellation after writing does not roll back bytes.</remarks>
    [global::System.Diagnostics.CodeAnalysis.DynamicallyAccessedMembers(global::System.Diagnostics.CodeAnalysis.DynamicallyAccessedMemberTypes.All)]
    public static ValueTask WriteMessageAsync<T>(PipeWriter destination, T value, ScribeFramingOptions? framing, CancellationToken cancellationToken = default)
        => WriteMessageCoreAsync(destination, value, ScribeFraming.ResolveFramingOptions(framing), cancellationToken);

    private static async ValueTask WriteMessageCoreAsync<T>(PipeWriter destination, T value, ScribeFramingOptions framing, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(destination);
        cancellationToken.ThrowIfCancellationRequested();
        using var payload = new PooledBufferWriter();
        ScribeSerializer.SerializeTo(value, payload);
        ReadOnlySpan<byte> toWrite = payload.WrittenSpan;
        byte[]? compressed = null;
        if (framing.Compression == ScribeFrameCompression.Lz4)
        {
            compressed = ScribeFraming.CompressFramePayload(toWrite);
            toWrite = compressed;
        }

        ScribeFraming.CheckPayloadLength(toWrite.Length, framing);
        var headerSize = ScribeFraming.FrameHeaderSize(framing.LengthPrefix);
        ScribeFraming.WriteFrameLength(destination.GetSpan(headerSize), toWrite.Length, framing);
        destination.Advance(headerSize);
        destination.Write(toWrite);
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
    [global::System.Diagnostics.CodeAnalysis.DynamicallyAccessedMembers(global::System.Diagnostics.CodeAnalysis.DynamicallyAccessedMemberTypes.All)]
    public static async Task<T> ReadMessageAsync<T>(PipeReader source, ScribeSerializerOptions? options = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(source);
        using var stream = source.AsStream(leaveOpen: true);
        return await ScribeFraming.ReadMessageAsync<T>(stream, options, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Reads one frame with a configurable length prefix (see <see cref="ScribeFramingOptions"/>), throwing if the source ends before a complete frame arrives.</summary>
    /// <typeparam name="T">The annotated model type.</typeparam>
    /// <param name="source">The pipe reader to read from.</param>
    /// <param name="options">Safety limits, or <c>null</c> for <see cref="ScribeSerializerOptions.Default"/>.</param>
    /// <param name="framing">Length-prefix options, or <c>null</c> for <see cref="ScribeFramingOptions.Default"/> (4-byte little-endian).</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The decoded value.</returns>
    /// <exception cref="ScribeSerializationException">The type is not annotated, the model is invalid, or a safety limit is exceeded.</exception>
    /// <exception cref="ArgumentNullException"><paramref name="source"/> is <c>null</c>.</exception>
    /// <exception cref="EndOfStreamException">The source ends before the frame is complete.</exception>
    /// <remarks>Leaves the reader open. Abandon the framing stream after cancellation or a malformed frame.</remarks>
    [global::System.Diagnostics.CodeAnalysis.DynamicallyAccessedMembers(global::System.Diagnostics.CodeAnalysis.DynamicallyAccessedMemberTypes.All)]
    public static async Task<T> ReadMessageAsync<T>(PipeReader source, ScribeSerializerOptions? options, ScribeFramingOptions? framing, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(source);
        using var stream = source.AsStream(leaveOpen: true);
        return await ScribeFraming.ReadMessageAsync<T>(stream, options, framing, cancellationToken).ConfigureAwait(false);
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
    [global::System.Diagnostics.CodeAnalysis.DynamicallyAccessedMembers(global::System.Diagnostics.CodeAnalysis.DynamicallyAccessedMemberTypes.All)]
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

    /// <summary>Reads frames with a configurable length prefix (see <see cref="ScribeFramingOptions"/>) until clean EOF, leaving the caller-owned reader open.</summary>
    /// <typeparam name="T">The annotated model type.</typeparam>
    /// <param name="source">The pipe reader to read from.</param>
    /// <param name="options">Safety limits, or <c>null</c> for <see cref="ScribeSerializerOptions.Default"/>.</param>
    /// <param name="framing">Length-prefix options, or <c>null</c> for <see cref="ScribeFramingOptions.Default"/> (4-byte little-endian).</param>
    /// <param name="cancellationToken">Cancellation token (honored via <see cref="IAsyncEnumerable{T}"/> enumeration).</param>
    /// <returns>Each decoded frame, in order. A clean end of stream ends the sequence.</returns>
    /// <exception cref="ScribeSerializationException">The type is not annotated, the model is invalid, or a safety limit is exceeded.</exception>
    /// <exception cref="ArgumentNullException"><paramref name="source"/> is <c>null</c>.</exception>
    /// <exception cref="EndOfStreamException">A frame is truncated mid-header or mid-payload.</exception>
    /// <remarks>Uses incremental stream reads so frames larger than the pipe pause threshold do not deadlock.</remarks>
    [global::System.Diagnostics.CodeAnalysis.DynamicallyAccessedMembers(global::System.Diagnostics.CodeAnalysis.DynamicallyAccessedMemberTypes.All)]
    public static async IAsyncEnumerable<T> ReadMessagesAsync<T>(PipeReader source, ScribeSerializerOptions? options, ScribeFramingOptions? framing,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(source);
        using var stream = source.AsStream(leaveOpen: true);
        await foreach (var item in ScribeFraming.ReadMessagesAsync<T>(stream, options, framing, cancellationToken).ConfigureAwait(false))
        {
            yield return item;
        }
    }
}
