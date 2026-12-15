using System.IO.Compression;
using StreamScribe.Stream;
using StreamScribe.Stream.Generic;

namespace StreamScribe.Serialization;

/// <summary>
/// Built-in converter that stores a <c>byte[]</c> member Brotli-compressed with a
/// <c>VarUInt32</c> compressed-length prefix.
/// </summary>
/// <remarks>
/// <para>
/// Attach to a <c>byte[]</c> member holding bulky, compressible data (snapshots,
/// logs, batched events). Small or already-compressed payloads (images, encrypted
/// blobs) gain nothing and should skip this converter — the prefix plus container
/// overhead costs a few bytes.
/// </para>
/// <para>
/// Safety: both the compressed length and the decompressed output are capped at
/// <see cref="ScribeSerializerOptions.Default">ScribeSerializerOptions.Default</see>.<c>MaxArrayLength</c>,
/// so a hostile length prefix or a decompression bomb surfaces
/// <see cref="ScribeSerializationException"/> instead of an
/// <see cref="OutOfMemoryException"/>. Note this is the process-wide default, not
/// per-call options — converters do not receive the call's options instance. Mutate
/// <c>Default</c> when the transport needs a different ceiling.
/// </para>
/// </remarks>
/// <example>
/// <code>
/// [ScribeField(1)]
/// [ScribeConverter(typeof(ScribeBrotliConverter))]
/// public byte[] Snapshot { get; set; } = [];
/// </code>
/// </example>
public sealed class ScribeBrotliConverter : ScribeConverter<byte[]>
{
    /// <summary>
    /// Compresses the member with Brotli (optimal level) and writes the
    /// <c>VarUInt32</c> compressed length followed by the compressed bytes.
    /// </summary>
    /// <param name="stream">The stream to write to.</param>
    /// <param name="value">The member value (<c>null</c> is stored as empty).</param>
    /// <param name="field">The member's attribute options.</param>
    /// <param name="endian">The member's resolved endianness.</param>
    protected override void WriteTyped(IWriteContext stream, byte[]? value, ScribeFieldAttribute field, Endian endian)
    {
        var payload = value ?? [];
        using var compressed = new MemoryStream();
        using (var brotli = new BrotliStream(compressed, CompressionLevel.Optimal, leaveOpen: true))
        {
            brotli.Write(payload, 0, payload.Length);
        }

        var bytes = compressed.ToArray();
        stream.WriteVarUInt32((uint)bytes.Length);
        if (bytes.Length > 0)
        {
            stream.WriteBytes(bytes);
        }
    }

    /// <summary>
    /// Reads the compressed length and payload, then decompresses it.
    /// </summary>
    /// <param name="stream">The stream to read from.</param>
    /// <param name="field">The member's attribute options.</param>
    /// <param name="endian">The member's resolved endianness.</param>
    /// <returns>The decompressed member value.</returns>
    /// <exception cref="ScribeSerializationException">The declared size exceeds the configured maximum.</exception>
    /// <exception cref="EndOfStreamException">The stream ends before the value is complete.</exception>
    protected override byte[]? ReadTyped(IReadContext stream, ScribeFieldAttribute field, Endian endian)
    {
        var max = ScribeSerializerOptions.Default.MaxArrayLength;
        var length = stream.ReadVarUInt32();
        if (length > (uint)max)
        {
            throw new ScribeSerializationException(
                $"Compressed payload declares {length} bytes, which exceeds the maximum of {max}.");
        }

        var compressed = stream.ReadBytes((int)length).ToArray();
        using var input = new MemoryStream(compressed, writable: false);
        using var brotli = new BrotliStream(input, CompressionMode.Decompress);
        using var output = new MemoryStream();
        var chunk = new byte[8192];
        var total = 0;
        int read;
        while ((read = brotli.Read(chunk, 0, chunk.Length)) > 0)
        {
            total += read;
            if (total > max)
            {
                throw new ScribeSerializationException(
                    $"Decompressed payload exceeds the maximum of {max} bytes.");
            }

            output.Write(chunk, 0, read);
        }

        return output.ToArray();
    }
}
