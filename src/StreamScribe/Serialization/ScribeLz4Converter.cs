using System.Buffers.Binary;
using StreamScribe.Stream;
using StreamScribe.Stream.Generic;

namespace StreamScribe.Serialization;

/// <summary>
/// Built-in converter that stores a <c>byte[]</c> member LZ4-block-compressed with
/// <c>VarUInt32</c> original-length and compressed-length prefixes.
/// </summary>
/// <remarks>
/// <para>
/// Attach to a <c>byte[]</c> member holding bulky, compressible data where fast
/// decompression matters more than the last few percent of ratio — prefer
/// <see cref="ScribeBrotliConverter"/> when size dominates. The LZ4 block codec is
/// implemented in-library, so this converter adds no package dependency; its output
/// is a standard LZ4 block that interoperates with any LZ4 decoder once the two
/// length prefixes are consumed. Empty payloads are stored as two zero prefixes
/// with no compressed bytes.
/// </para>
/// <para>
/// Safety: both declared lengths are capped at
/// <see cref="ScribeSerializerOptions.Default">ScribeSerializerOptions.Default</see>.<c>MaxArrayLength</c>
/// and the block decoder bounds-checks every literal run, match offset and output
/// position, so hostile inputs surface <see cref="ScribeSerializationException"/>
/// instead of reading/writing out of range. As with all converters the cap is the
/// process-wide default, not per-call options.
/// </para>
/// </remarks>
/// <example>
/// <code>
/// [ScribeField(1)]
/// [ScribeConverter(typeof(ScribeLz4Converter))]
/// public byte[] Snapshot { get; set; } = [];
/// </code>
/// </example>
public sealed class ScribeLz4Converter : ScribeConverter<byte[]>
{
    /// <summary>
    /// Compresses the member as an LZ4 block and writes the <c>VarUInt32</c>
    /// original length, the <c>VarUInt32</c> compressed length, then the block bytes.
    /// </summary>
    /// <param name="stream">The stream to write to.</param>
    /// <param name="value">The member value (<c>null</c> is stored as empty).</param>
    /// <param name="field">The member's attribute options.</param>
    /// <param name="endian">The member's resolved endianness.</param>
    protected override void WriteTyped(IWriteContext stream, byte[]? value, ScribeFieldAttribute field, Endian endian)
    {
        var payload = value ?? [];
        if (payload.Length == 0)
        {
            stream.WriteVarUInt32(0);
            stream.WriteVarUInt32(0);
            return;
        }

        var compressed = ScribeLz4Block.Encode(payload);
        stream.WriteVarUInt32((uint)payload.Length);
        stream.WriteVarUInt32((uint)compressed.Length);
        stream.WriteBytes(compressed);
    }

    /// <summary>
    /// Reads the two length prefixes and the LZ4 block, then decompresses it.
    /// </summary>
    /// <param name="stream">The stream to read from.</param>
    /// <param name="field">The member's attribute options.</param>
    /// <param name="endian">The member's resolved endianness.</param>
    /// <returns>The decompressed member value.</returns>
    /// <exception cref="ScribeSerializationException">A declared size exceeds the configured maximum, or the block is malformed.</exception>
    /// <exception cref="EndOfStreamException">The stream ends before the value is complete.</exception>
    protected override byte[]? ReadTyped(IReadContext stream, ScribeFieldAttribute field, Endian endian)
    {
        var max = ScribeSerializerOptions.Default.MaxArrayLength;
        var originalLength = stream.ReadVarUInt32();
        if (originalLength > (uint)max)
        {
            throw new ScribeSerializationException(
                $"LZ4 payload declares {originalLength} original bytes, which exceeds the maximum of {max}.");
        }

        var compressedLength = stream.ReadVarUInt32();
        if (compressedLength > (uint)max)
        {
            throw new ScribeSerializationException(
                $"LZ4 payload declares {compressedLength} compressed bytes, which exceeds the maximum of {max}.");
        }

        var compressed = stream.ReadBytes((int)compressedLength).ToArray();
        if (compressedLength == 0)
        {
            if (originalLength != 0)
            {
                throw new ScribeSerializationException(
                    $"LZ4 payload declares {originalLength} original bytes but carries no compressed data.");
            }

            return [];
        }

        return ScribeLz4Block.Decode(compressed, (int)originalLength);
    }
}

/// <summary>
/// Minimal LZ4 block codec (compress/decompress) with hash-table match search.
/// Blocks follow the LZ4 block format: sequences of token, literals, optional
/// 2-byte little-endian match offset and match extension bytes, ending with a
/// literals-only sequence; matches never touch the last five bytes of the input
/// so the final literals stand alone. Every decode bounds-check is explicit:
/// malformed input throws <see cref="ScribeSerializationException"/>.
/// </summary>
internal static class ScribeLz4Block
{
    private const int HashBits = 12;
    private const int HashSize = 1 << HashBits; // 4096 slots, stores position + 1 (0 = empty)
    private const uint HashMultiplier = 2654435761;

    /// <summary>
    /// Compresses <paramref name="source"/> into a standalone LZ4 block.
    /// An empty source encodes as the single zero token.
    /// </summary>
    /// <param name="source">The bytes to compress.</param>
    /// <returns>The LZ4 block bytes.</returns>
    public static byte[] Encode(ReadOnlySpan<byte> source)
    {
        var n = source.Length;
        if (n == 0)
        {
            return [0];
        }

        using var output = new MemoryStream(n + 16);
        var table = new int[HashSize];
        var anchor = 0;
        var ip = 0;
        while (ip <= n - 12)
        {
            var sequence = BinaryPrimitives.ReadUInt32LittleEndian(source.Slice(ip, 4));
            var hash = (int)(unchecked(sequence * HashMultiplier) >> (32 - HashBits)) & (HashSize - 1);
            var candidate = table[hash] - 1;
            table[hash] = ip + 1;
            if (candidate >= 0
                && ip - candidate <= ushort.MaxValue
                && source[candidate] == source[ip]
                && source[candidate + 1] == source[ip + 1]
                && source[candidate + 2] == source[ip + 2]
                && source[candidate + 3] == source[ip + 3])
            {
                var matchLength = 4;
                var endMax = n - 5;
                while (ip + matchLength < endMax && source[candidate + matchLength] == source[ip + matchLength])
                {
                    matchLength++;
                }

                var literalLength = ip - anchor;
                var matchCode = matchLength - 4;
                output.WriteByte((byte)((Math.Min(literalLength, 15) << 4) | Math.Min(matchCode, 15)));
                if (literalLength >= 15)
                {
                    WriteLengthExtension(output, literalLength - 15);
                }

                output.Write(source.Slice(anchor, literalLength));
                var offset = ip - candidate;
                output.WriteByte((byte)offset);
                output.WriteByte((byte)(offset >> 8));
                if (matchCode >= 15)
                {
                    WriteLengthExtension(output, matchCode - 15);
                }

                ip += matchLength;
                anchor = ip;
                continue;
            }

            ip++;
        }

        var lastLiterals = n - anchor;
        if (lastLiterals >= 15)
        {
            output.WriteByte(0xF0);
            WriteLengthExtension(output, lastLiterals - 15);
        }
        else
        {
            output.WriteByte((byte)(lastLiterals << 4));
        }

        output.Write(source.Slice(anchor, lastLiterals));
        return output.ToArray();
    }

    /// <summary>
    /// Decompresses an LZ4 block, requiring exactly <paramref name="expectedLength"/>
    /// output bytes.
    /// </summary>
    /// <param name="source">The LZ4 block bytes.</param>
    /// <param name="expectedLength">The exact decompressed size (already capped by the caller).</param>
    /// <returns>The decompressed bytes.</returns>
    /// <exception cref="ScribeSerializationException">The block is truncated, overruns the expected output, uses a bad match offset, or ends at the wrong length.</exception>
    public static byte[] Decode(ReadOnlySpan<byte> source, int expectedLength)
    {
        var output = new byte[expectedLength];
        var sp = 0;
        var dp = 0;

        while (sp < source.Length)
        {
            var token = source[sp++];
            var literalLength = ReadLength(source, ref sp, expectedLength, token >> 4);
            if (literalLength > source.Length - sp)
            {
                throw Malformed("literal run overruns the compressed input");
            }

            if (literalLength > expectedLength - dp)
            {
                throw Malformed("literal run overruns the expected output");
            }

            source.Slice(sp, literalLength).CopyTo(output.AsSpan(dp, literalLength));
            sp += literalLength;
            dp += literalLength;
            if (sp >= source.Length)
            {
                break;
            }

            if (source.Length - sp < 2)
            {
                throw Malformed("truncated match offset");
            }

            var offset = BinaryPrimitives.ReadUInt16LittleEndian(source.Slice(sp, 2));
            sp += 2;
            if (offset == 0 || offset > dp)
            {
                throw Malformed($"match offset {offset} at output position {dp} is out of range");
            }

            var matchLength = ReadLength(source, ref sp, expectedLength, token & 15) + 4;
            if (matchLength > expectedLength - dp)
            {
                throw Malformed("match overruns the expected output");
            }

            var remaining = matchLength;
            while (remaining > 0)
            {
                var chunk = Math.Min(remaining, offset);
                output.AsSpan(dp - offset, chunk).CopyTo(output.AsSpan(dp, chunk));
                dp += chunk;
                remaining -= chunk;
            }
        }

        if (dp != expectedLength)
        {
            throw Malformed($"block produced {dp} bytes, expected {expectedLength}");
        }

        return output;
    }

    private static int ReadLength(ReadOnlySpan<byte> source, ref int sp, int expectedLength, int first)
    {
        if (first < 15)
        {
            return first;
        }

        long sum = first;
        while (true)
        {
            if (sp >= source.Length)
            {
                throw Malformed("truncated length extension");
            }

            var b = source[sp++];
            sum += b;
            if (sum > expectedLength)
            {
                throw Malformed("length exceeds the expected output size");
            }

            if (b < 255)
            {
                return (int)sum;
            }
        }
    }

    private static void WriteLengthExtension(global::System.IO.Stream output, int remainder)
    {
        while (remainder >= 255)
        {
            output.WriteByte(255);
            remainder -= 255;
        }

        output.WriteByte((byte)remainder);
    }

    private static ScribeSerializationException Malformed(string detail)
        => new($"Malformed LZ4 block: {detail}.");
}
