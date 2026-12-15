using System.Buffers.Binary;

namespace StreamScribe.Serialization;

/// <summary>
/// Length-prefixed message framing over <see cref="global::System.IO.Stream"/>: write whole models as
/// frames, read them back one by one or as an async stream.
/// </summary>
/// <remarks>
/// <para>
/// Each frame is a 4-byte little-endian payload length followed by the payload
/// (<see cref="ScribeSerializer"/> bytes of the model). The 4 GiB frame space is
/// capped at the configured <c>MaxArrayLength</c> on read, so a corrupt length
/// prefix cannot force a huge allocation.
/// </para>
/// <para>
/// A clean end of stream (zero bytes where a frame header is expected) ends
/// <c>ReadMessagesAsync</c> normally; a truncated header or payload throws
/// <see cref="EndOfStreamException"/>, matching the serializer's own behavior.
/// </para>
/// </remarks>
/// <example>
/// <code>
/// await using var net = tcpClient.GetStream();
/// await ScribeFraming.WriteMessageAsync(net, packet, ct);
/// await foreach (var incoming in ScribeFraming.ReadMessagesAsync&lt;TelemetryPacket&gt;(net, cancellationToken: ct))
/// {
///     Handle(incoming);
/// }
/// </code>
/// </example>
public static class ScribeFraming
{
    /// <summary>
    /// Writes one model as a single length-prefixed frame.
    /// </summary>
    /// <typeparam name="T">The annotated model type.</typeparam>
    /// <param name="destination">The stream to write to.</param>
    /// <param name="value">The value to send. Must not be <c>null</c>.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <exception cref="ScribeSerializationException">The type is not annotated or the value cannot be encoded.</exception>
    /// <exception cref="ArgumentNullException"><paramref name="destination"/> is <c>null</c>.</exception>
    public static async Task WriteMessageAsync<T>(
        global::System.IO.Stream destination,
        T value,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(destination);
        var payload = ScribeSerializer.Serialize(value);
        var header = new byte[4];
        BinaryPrimitives.WriteUInt32LittleEndian(header, (uint)payload.Length);
        await destination.WriteAsync(header, cancellationToken).ConfigureAwait(false);
        if (payload.Length > 0)
        {
            await destination.WriteAsync(payload, cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// Reads one length-prefixed frame and deserializes it.
    /// </summary>
    /// <typeparam name="T">The annotated model type.</typeparam>
    /// <param name="source">The stream to read from.</param>
    /// <param name="options">Safety limits, or <c>null</c> for <see cref="ScribeSerializerOptions.Default"/>.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The decoded value.</returns>
    /// <exception cref="ScribeSerializationException">The type is not annotated, the model is invalid, or a safety limit is exceeded.</exception>
    /// <exception cref="EndOfStreamException">The stream ends before the frame is complete.</exception>
    public static async Task<T> ReadMessageAsync<T>(
        global::System.IO.Stream source,
        ScribeSerializerOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(source);
        var payload = await ReadFrameAsync(source, options ?? ScribeSerializerOptions.Default, cancellationToken).ConfigureAwait(false);
        return ScribeSerializer.Deserialize<T>(payload, options);
    }

    /// <summary>
    /// Reads length-prefixed frames until the stream ends cleanly.
    /// </summary>
    /// <typeparam name="T">The annotated model type.</typeparam>
    /// <param name="source">The stream to read from.</param>
    /// <param name="options">Safety limits, or <c>null</c> for <see cref="ScribeSerializerOptions.Default"/>.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Each decoded frame, in order. A clean end of stream ends the sequence.</returns>
    /// <exception cref="ScribeSerializationException">The type is not annotated, the model is invalid, or a safety limit is exceeded.</exception>
    /// <exception cref="EndOfStreamException">A frame is truncated mid-header or mid-payload.</exception>
    public static async IAsyncEnumerable<T> ReadMessagesAsync<T>(
        global::System.IO.Stream source,
        ScribeSerializerOptions? options = null,
        [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(source);
        var limits = options ?? ScribeSerializerOptions.Default;
        while (true)
        {
            var header = new byte[4];
            var read = await source.ReadAsync(header, cancellationToken).ConfigureAwait(false);
            if (read == 0)
            {
                yield break;
            }

            if (read < 4)
            {
                await source.ReadExactlyAsync(header.AsMemory(read), cancellationToken).ConfigureAwait(false);
            }

            var length = BinaryPrimitives.ReadUInt32LittleEndian(header);
            if (length > (uint)limits.MaxArrayLength)
            {
                throw new ScribeSerializationException(
                    $"Frame declares {length} bytes, which exceeds the maximum of {limits.MaxArrayLength}.");
            }

            var payload = new byte[length];
            if (length > 0)
            {
                await source.ReadExactlyAsync(payload, cancellationToken).ConfigureAwait(false);
            }

            yield return ScribeSerializer.Deserialize<T>(payload, options);
        }
    }

    private static async Task<byte[]> ReadFrameAsync(
        global::System.IO.Stream source, ScribeSerializerOptions limits, CancellationToken cancellationToken)
    {
        var header = new byte[4];
        await source.ReadExactlyAsync(header, cancellationToken).ConfigureAwait(false);
        var length = BinaryPrimitives.ReadUInt32LittleEndian(header);
        if (length > (uint)limits.MaxArrayLength)
        {
            throw new ScribeSerializationException(
                $"Frame declares {length} bytes, which exceeds the maximum of {limits.MaxArrayLength}.");
        }

        var payload = new byte[length];
        if (length > 0)
        {
            await source.ReadExactlyAsync(payload, cancellationToken).ConfigureAwait(false);
        }

        return payload;
    }
}
