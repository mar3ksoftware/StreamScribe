using System.Buffers.Binary;
using StreamScribe.Stream.Generic;

namespace StreamScribe.Serialization;

/// <summary>
/// Length-prefixed message framing over <see cref="global::System.IO.Stream"/>: write whole models as
/// frames, read them back one by one or as an async stream.
/// </summary>
/// <remarks>
/// <para>
/// By default each frame is a 4-byte little-endian payload length followed by the payload
/// (<see cref="ScribeSerializer"/> bytes of the model). The 4 GiB frame space is
/// capped at the configured <c>MaxArrayLength</c> on read, so a corrupt length
/// prefix cannot force a huge allocation. The overloads taking
/// <see cref="ScribeFramingOptions"/> select a 1-, 2- or 4-byte length prefix (and
/// its byte order) for transports with narrower length fields; the default
/// remains byte-identical to earlier releases.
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
    [global::System.Diagnostics.CodeAnalysis.DynamicallyAccessedMembers(global::System.Diagnostics.CodeAnalysis.DynamicallyAccessedMemberTypes.All)]
    public static Task WriteMessageAsync<T>(
        global::System.IO.Stream destination,
        T value,
        CancellationToken cancellationToken = default)
        => WriteMessageCoreAsync(destination, value, ScribeFramingOptions.Default, cancellationToken);

    /// <summary>
    /// Writes one model as a single length-prefixed frame with a configurable
    /// length prefix (see <see cref="ScribeFramingOptions"/>).
    /// </summary>
    /// <typeparam name="T">The annotated model type.</typeparam>
    /// <param name="destination">The stream to write to.</param>
    /// <param name="value">The value to send. Must not be <c>null</c>.</param>
    /// <param name="framing">Length-prefix options, or <c>null</c> for <see cref="ScribeFramingOptions.Default"/> (4-byte little-endian).</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <exception cref="ScribeSerializationException">The type is not annotated, the value cannot be encoded, or the payload exceeds the maximum the selected length prefix can declare.</exception>
    /// <exception cref="ArgumentNullException"><paramref name="destination"/> is <c>null</c>.</exception>
    [global::System.Diagnostics.CodeAnalysis.DynamicallyAccessedMembers(global::System.Diagnostics.CodeAnalysis.DynamicallyAccessedMemberTypes.All)]
    public static Task WriteMessageAsync<T>(
        global::System.IO.Stream destination,
        T value,
        ScribeFramingOptions? framing,
        CancellationToken cancellationToken = default)
        => WriteMessageCoreAsync(destination, value, ResolveFramingOptions(framing), cancellationToken);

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
    [global::System.Diagnostics.CodeAnalysis.DynamicallyAccessedMembers(global::System.Diagnostics.CodeAnalysis.DynamicallyAccessedMemberTypes.All)]
    public static async Task<T> ReadMessageAsync<T>(
        global::System.IO.Stream source,
        ScribeSerializerOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(source);
        var payload = await ReadFrameAsync(source, options ?? ScribeSerializerOptions.Default, ScribeFramingOptions.Default, cancellationToken).ConfigureAwait(false);
        return ScribeSerializer.Deserialize<T>(payload, options);
    }

    /// <summary>
    /// Reads one length-prefixed frame with a configurable length prefix (see
    /// <see cref="ScribeFramingOptions"/>) and deserializes it.
    /// </summary>
    /// <typeparam name="T">The annotated model type.</typeparam>
    /// <param name="source">The stream to read from.</param>
    /// <param name="options">Safety limits, or <c>null</c> for <see cref="ScribeSerializerOptions.Default"/>.</param>
    /// <param name="framing">Length-prefix options, or <c>null</c> for <see cref="ScribeFramingOptions.Default"/> (4-byte little-endian).</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The decoded value.</returns>
    /// <exception cref="ScribeSerializationException">The type is not annotated, the model is invalid, or a safety limit is exceeded.</exception>
    /// <exception cref="EndOfStreamException">The stream ends before the frame is complete.</exception>
    [global::System.Diagnostics.CodeAnalysis.DynamicallyAccessedMembers(global::System.Diagnostics.CodeAnalysis.DynamicallyAccessedMemberTypes.All)]
    public static async Task<T> ReadMessageAsync<T>(
        global::System.IO.Stream source,
        ScribeSerializerOptions? options,
        ScribeFramingOptions? framing,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(source);
        var payload = await ReadFrameAsync(source, options ?? ScribeSerializerOptions.Default, ResolveFramingOptions(framing), cancellationToken).ConfigureAwait(false);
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
    [global::System.Diagnostics.CodeAnalysis.DynamicallyAccessedMembers(global::System.Diagnostics.CodeAnalysis.DynamicallyAccessedMemberTypes.All)]
    public static async IAsyncEnumerable<T> ReadMessagesAsync<T>(
        global::System.IO.Stream source,
        ScribeSerializerOptions? options = null,
        [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(source);
        var limits = options ?? ScribeSerializerOptions.Default;
        await foreach (var item in ReadMessagesCoreAsync<T>(source, limits, ScribeFramingOptions.Default, options, cancellationToken).ConfigureAwait(false))
        {
            yield return item;
        }
    }

    /// <summary>
    /// Reads length-prefixed frames with a configurable length prefix (see
    /// <see cref="ScribeFramingOptions"/>) until the stream ends cleanly.
    /// </summary>
    /// <typeparam name="T">The annotated model type.</typeparam>
    /// <param name="source">The stream to read from.</param>
    /// <param name="options">Safety limits, or <c>null</c> for <see cref="ScribeSerializerOptions.Default"/>.</param>
    /// <param name="framing">Length-prefix options, or <c>null</c> for <see cref="ScribeFramingOptions.Default"/> (4-byte little-endian).</param>
    /// <param name="cancellationToken">Cancellation token (honored via <see cref="IAsyncEnumerable{T}"/> enumeration).</param>
    /// <returns>Each decoded frame, in order. A clean end of stream ends the sequence.</returns>
    /// <exception cref="ScribeSerializationException">The type is not annotated, the model is invalid, or a safety limit is exceeded.</exception>
    /// <exception cref="EndOfStreamException">A frame is truncated mid-header or mid-payload.</exception>
    [global::System.Diagnostics.CodeAnalysis.DynamicallyAccessedMembers(global::System.Diagnostics.CodeAnalysis.DynamicallyAccessedMemberTypes.All)]
    public static async IAsyncEnumerable<T> ReadMessagesAsync<T>(
        global::System.IO.Stream source,
        ScribeSerializerOptions? options,
        ScribeFramingOptions? framing,
        [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(source);
        var limits = options ?? ScribeSerializerOptions.Default;
        await foreach (var item in ReadMessagesCoreAsync<T>(source, limits, ResolveFramingOptions(framing), options, cancellationToken).ConfigureAwait(false))
        {
            yield return item;
        }
    }

    private static async Task WriteMessageCoreAsync<T>(
        global::System.IO.Stream destination,
        T value,
        ScribeFramingOptions framing,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(destination);
        var payload = ScribeSerializer.Serialize(value);
        if (framing.Compression == ScribeFrameCompression.Lz4)
        {
            payload = CompressFramePayload(payload);
        }

        CheckPayloadLength(payload.Length, framing);
        var header = new byte[FrameHeaderSize(framing.LengthPrefix)];
        WriteFrameLength(header, payload.Length, framing);
        await destination.WriteAsync(header, cancellationToken).ConfigureAwait(false);
        if (payload.Length > 0)
        {
            await destination.WriteAsync(payload, cancellationToken).ConfigureAwait(false);
        }
    }

    private static async IAsyncEnumerable<T> ReadMessagesCoreAsync<T>(
        global::System.IO.Stream source,
        ScribeSerializerOptions limits,
        ScribeFramingOptions framing,
        ScribeSerializerOptions? options,
        [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var headerSize = FrameHeaderSize(framing.LengthPrefix);
        while (true)
        {
            var header = new byte[headerSize];
            var read = await source.ReadAsync(header, cancellationToken).ConfigureAwait(false);
            if (read == 0)
            {
                yield break;
            }

            if (read < headerSize)
            {
                await source.ReadExactlyAsync(header.AsMemory(read, headerSize - read), cancellationToken).ConfigureAwait(false);
            }

            var length = ReadFrameLength(header, framing);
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

            if (framing.Compression == ScribeFrameCompression.Lz4)
            {
                payload = DecompressFramePayload(payload, limits);
            }

            yield return ScribeSerializer.Deserialize<T>(payload, options);
        }
    }

    private static async Task<byte[]> ReadFrameAsync(
        global::System.IO.Stream source, ScribeSerializerOptions limits, ScribeFramingOptions framing, CancellationToken cancellationToken)
    {
        var header = new byte[FrameHeaderSize(framing.LengthPrefix)];
        await source.ReadExactlyAsync(header, cancellationToken).ConfigureAwait(false);
        var length = ReadFrameLength(header, framing);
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

        if (framing.Compression == ScribeFrameCompression.Lz4)
        {
            payload = DecompressFramePayload(payload, limits);
        }

        return payload;
    }

    internal static ScribeFramingOptions ResolveFramingOptions(ScribeFramingOptions? framing)
        => framing ?? ScribeFramingOptions.Default;

    internal static int FrameHeaderSize(ScribeFrameLengthPrefix prefix)
        => prefix switch
        {
            ScribeFrameLengthPrefix.U8 => 1,
            ScribeFrameLengthPrefix.U16 => 2,
            _ => 4,
        };

    internal static void WriteFrameLength(Span<byte> header, int payloadLength, ScribeFramingOptions framing)
    {
        switch (framing.LengthPrefix)
        {
            case ScribeFrameLengthPrefix.U8:
                header[0] = (byte)payloadLength;
                break;
            case ScribeFrameLengthPrefix.U16:
                if (framing.Endian == Endian.Big)
                {
                    BinaryPrimitives.WriteUInt16BigEndian(header, (ushort)payloadLength);
                }
                else
                {
                    BinaryPrimitives.WriteUInt16LittleEndian(header, (ushort)payloadLength);
                }

                break;
            default:
                if (framing.Endian == Endian.Big)
                {
                    BinaryPrimitives.WriteUInt32BigEndian(header, (uint)payloadLength);
                }
                else
                {
                    BinaryPrimitives.WriteUInt32LittleEndian(header, (uint)payloadLength);
                }

                break;
        }
    }

    internal static uint ReadFrameLength(ReadOnlySpan<byte> header, ScribeFramingOptions framing)
    {
        switch (framing.LengthPrefix)
        {
            case ScribeFrameLengthPrefix.U8:
                return header[0];
            case ScribeFrameLengthPrefix.U16:
                return framing.Endian == Endian.Big
                    ? BinaryPrimitives.ReadUInt16BigEndian(header)
                    : BinaryPrimitives.ReadUInt16LittleEndian(header);
            default:
                return framing.Endian == Endian.Big
                    ? BinaryPrimitives.ReadUInt32BigEndian(header)
                    : BinaryPrimitives.ReadUInt32LittleEndian(header);
        }
    }

    internal static void CheckPayloadLength(int payloadLength, ScribeFramingOptions framing)
    {
        var max = framing.LengthPrefix switch
        {
            ScribeFrameLengthPrefix.U8 => (uint)byte.MaxValue,
            ScribeFrameLengthPrefix.U16 => (uint)ushort.MaxValue,
            _ => uint.MaxValue,
        };
        if ((uint)payloadLength > max)
        {
            throw new ScribeSerializationException(
                $"Frame payload is {payloadLength} bytes, which exceeds the maximum of {max} bytes for a {framing.LengthPrefix} length prefix. Use a wider ScribeFrameLengthPrefix (ScribeFramingOptions.LengthPrefix).");
        }
    }

    internal static byte[] CompressFramePayload(ReadOnlySpan<byte> payload)
    {
        if (payload.IsEmpty)
        {
            return new byte[] { 0, 0 };
        }

        var compressed = ScribeLz4Block.Encode(payload);
        var buffer = new byte[VarUInt32Size((uint)payload.Length) + VarUInt32Size((uint)compressed.Length) + compressed.Length];
        var pos = 0;
        pos += WriteFrameVarUInt32(buffer, pos, (uint)payload.Length);
        pos += WriteFrameVarUInt32(buffer, pos, (uint)compressed.Length);
        compressed.AsSpan().CopyTo(buffer.AsSpan(pos));
        return buffer;
    }

    internal static byte[] DecompressFramePayload(ReadOnlySpan<byte> payload, ScribeSerializerOptions limits)
    {
        var pos = 0;
        var originalLength = ReadFrameVarUInt32(payload, ref pos);
        if (originalLength > (uint)limits.MaxArrayLength)
        {
            throw new ScribeSerializationException(
                $"Compressed frame declares {originalLength} original bytes, which exceeds the maximum of {limits.MaxArrayLength}.");
        }

        var compressedLength = ReadFrameVarUInt32(payload, ref pos);
        if (compressedLength > (uint)(payload.Length - pos))
        {
            throw new ScribeSerializationException("Truncated compressed frame payload.");
        }

        if ((uint)(payload.Length - pos) != compressedLength)
        {
            throw new ScribeSerializationException("Compressed frame payload has trailing bytes after the compressed block.");
        }

        if (compressedLength == 0)
        {
            if (originalLength != 0)
            {
                throw new ScribeSerializationException(
                    $"Compressed frame declares {originalLength} original bytes but carries no compressed data.");
            }

            return [];
        }

        return ScribeLz4Block.Decode(payload.Slice(pos, (int)compressedLength), (int)originalLength);
    }

    private static int VarUInt32Size(uint value)
    {
        var size = 1;
        while (value >= 0x80)
        {
            value >>= 7;
            size++;
        }

        return size;
    }

    private static int WriteFrameVarUInt32(byte[] buffer, int pos, uint value)
    {
        var start = pos;
        while (value >= 0x80)
        {
            buffer[pos++] = (byte)(value | 0x80);
            value >>= 7;
        }

        buffer[pos++] = (byte)value;
        return pos - start;
    }

    private static uint ReadFrameVarUInt32(ReadOnlySpan<byte> payload, ref int pos)
    {
        uint result = 0;
        var shift = 0;
        while (true)
        {
            if (pos >= payload.Length)
            {
                throw new ScribeSerializationException("Truncated compressed frame header.");
            }

            var b = payload[pos++];
            if (shift == 28 && (b & 0x7F) > 0x0F)
            {
                throw new ScribeSerializationException("Invalid VarUInt32 in compressed frame header.");
            }

            result |= (uint)(b & 0x7F) << shift;
            if ((b & 0x80) == 0)
            {
                return result;
            }

            shift += 7;
            if (shift > 28)
            {
                throw new ScribeSerializationException("Invalid VarUInt32 in compressed frame header.");
            }
        }
    }

    /// <summary>
    /// Scans a buffer of concatenated length-prefixed frames and reports where
    /// each frame starts, without decoding any payload.
    /// </summary>
    /// <remarks>
    /// Diagnostic counterpart of <c>ReadMessagesAsync</c>: it never throws on malformed input and applies no length cap, so it is
    /// safe on untrusted captures. Scanning stops after the first truncated
    /// frame (marked <see cref="ScribeFrameInfo.IsTruncated"/>); an empty buffer
    /// yields an empty list. Pair each entry's
    /// <see cref="ScribeFrameInfo.PayloadOffset"/>/<see cref="ScribeFrameInfo.DeclaredLength"/>
    /// with <c>ScribeSerializer.Deserialize</c> to decode frame by frame.
    /// When <see cref="ScribeFramingOptions.Compression"/> is
    /// <see cref="ScribeFrameCompression.Lz4"/>, declared lengths and payload
    /// slices are the compressed on-wire bytes; decompress before decoding.
    /// </remarks>
    /// <param name="data">The complete captured bytes to scan.</param>
    /// <param name="framing">Length-prefix options, or <c>null</c> for <see cref="ScribeFramingOptions.Default"/> (4-byte little-endian).</param>
    /// <returns>The frames found, in order.</returns>
    public static IReadOnlyList<ScribeFrameInfo> ScanFrames(ReadOnlySpan<byte> data, ScribeFramingOptions? framing = null)
    {
        var options = ResolveFramingOptions(framing);
        var headerSize = FrameHeaderSize(options.LengthPrefix);
        var result = new List<ScribeFrameInfo>();
        var offset = 0;
        while (offset < data.Length)
        {
            var remaining = data.Length - offset;
            if (remaining < headerSize)
            {
                result.Add(new ScribeFrameInfo { Index = result.Count, Offset = offset, HeaderLength = remaining, DeclaredLength = 0, IsTruncated = true });
                break;
            }

            var declared = ReadFrameLength(data.Slice(offset, headerSize), options);
            if (declared > (uint)(remaining - headerSize))
            {
                result.Add(new ScribeFrameInfo { Index = result.Count, Offset = offset, HeaderLength = headerSize, DeclaredLength = declared, IsTruncated = true });
                break;
            }

            result.Add(new ScribeFrameInfo { Index = result.Count, Offset = offset, HeaderLength = headerSize, DeclaredLength = declared, IsTruncated = false });
            offset += headerSize + (int)declared;
        }

        return result;
    }
}
