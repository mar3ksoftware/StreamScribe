using StreamScribe.Stream.Generic;
using System.Buffers;
#if NET5_0_OR_GREATER
using System.Runtime.Intrinsics.X86;
#endif
using System.Text;
namespace StreamScribe.Stream;

public static partial class ScribeExtensions
{
    // ── CRC32 (IEEE) over stream bytes ──

    private static readonly uint[] CrcTable = BuildCrcTable();

    private static readonly uint[] Crc32CTable = BuildCrc32CTable();

    private static uint[] BuildCrc32CTable()
    {
        var table = new uint[256];
        for (uint i = 0; i < 256; i++)
        {
            var c = i;
            for (var k = 0; k < 8; k++)
                c = (c & 1) != 0 ? (0x82F63B78u ^ (c >> 1)) : (c >> 1);
            table[i] = c;
        }

        return table;
    }

    /// <summary>Compute the CRC32 (IEEE) checksum of the stream.</summary>
    /// <param name="s">The stream context.</param>
    /// <returns>The CRC32 checksum.</returns>
    public static uint Crc32(this IStreamContext s)
    {
        ArgumentNullException.ThrowIfNull(s);
        var crc = 0xFFFFFFFFu;
        foreach (var b in s)
        {
            crc = (crc >> 8) ^ CrcTable[(crc ^ b) & 0xFF];
        }
        return crc ^ 0xFFFFFFFFu;
    }

    /// <summary>Compute the CRC32C (Castagnoli) checksum of the stream.</summary>
    /// <remarks>
    /// Uses the Castagnoli polynomial, which differs from the IEEE polynomial used by
    /// <see cref="Crc32"/>. Hardware acceleration (SSE4.2) is used when available,
    /// with an identical software fallback otherwise.
    /// </remarks>
    /// <param name="s">The stream context.</param>
    /// <returns>The CRC32C checksum.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="s"/> is <c>null</c>.</exception>
    public static uint Crc32C(this IStreamContext s)
    {
        ArgumentNullException.ThrowIfNull(s);
        var bytes = s.ToArraySafe();
#if NET5_0_OR_GREATER
        if (Sse42.X64.IsSupported && bytes.Length >= 8)
        {
            return Crc32CHardware(bytes);
        }
#endif

        var crc = 0xFFFFFFFFu;
        foreach (var b in bytes)
        {
            crc = (crc >> 8) ^ Crc32CTable[(crc ^ b) & 0xFF];
        }

        return crc ^ 0xFFFFFFFFu;
    }

    // CRC32 (IEEE) over a slice; shared by Crc32 and the checksum converter.
    internal static uint Crc32Range(byte[] data, int offset, int count)
    {
        ArgumentNullException.ThrowIfNull(data);
        if (offset < 0 || count < 0 || offset + count > data.Length)
        {
            throw new ArgumentOutOfRangeException(nameof(offset), $"Slice [{offset},{offset + count}) is outside length {data.Length}.");
        }

        var crc = 0xFFFFFFFFu;
        for (var i = offset; i < offset + count; i++)
        {
            crc = (crc >> 8) ^ CrcTable[(crc ^ data[i]) & 0xFF];
        }

        return crc ^ 0xFFFFFFFFu;
    }

#if NET5_0_OR_GREATER
    private static uint Crc32CHardware(byte[] bytes)
    {
        // The CRC32 instruction processes bytes LSB-first identically to the
        // software loop, so 64-bit chunks and trailing bytes can be mixed.
        var wide = 0xFFFFFFFFUL;
        var i = 0;
        var bulk = bytes.Length & ~7;
        for (; i < bulk; i += 8)
        {
            wide = Sse42.X64.Crc32(wide, BitConverter.ToUInt64(bytes, i));
        }

        var crc = (uint)wide;
        for (; i < bytes.Length; i++)
        {
            crc = Sse42.Crc32(crc, bytes[i]);
        }

        return crc ^ 0xFFFFFFFFu;
    }
#endif

    /// <summary>Reads up to <c>destination.Length</c> bytes, returning the count actually read.</summary>
    /// <remarks>Unlike <c>ReadBytes</c>, a short stream ends the copy instead of throwing.</remarks>
    /// <param name="s">The read context.</param>
    /// <param name="destination">The buffer to fill.</param>
    /// <returns>The number of bytes copied (0 when already at the end).</returns>
    /// <exception cref="ArgumentNullException"><paramref name="s"/> is <c>null</c>.</exception>
    public static int ReadInto(this IReadContext s, Span<byte> destination)
    {
        ArgumentNullException.ThrowIfNull(s);
        var count = 0;
        while (count < destination.Length && s.TryReadUInt8(out var b))
        {
            destination[count++] = b;
        }

        return count;
    }

    /// <summary>Reads exactly <c>destination.Length</c> bytes or throws.</summary>
    /// <param name="s">The read context.</param>
    /// <param name="destination">The buffer to fill completely.</param>
    /// <exception cref="ArgumentNullException"><paramref name="s"/> is <c>null</c>.</exception>
    /// <exception cref="EndOfStreamException">The stream ends before the buffer is full.</exception>
    public static void ReadExactly(this IReadContext s, Span<byte> destination)
    {
        ArgumentNullException.ThrowIfNull(s);
        var read = s.ReadInto(destination);
        if (read < destination.Length)
        {
            var position = s is IStreamContext context ? context.Position : -1;
            throw new EndOfStreamException($"Cannot read {destination.Length} bytes at position {position} (got {read}).");
        }
    }

    /// <summary>Writes raw bytes to the stream.</summary>
    /// <param name="s">The write context.</param>
    /// <param name="data">The bytes to write.</param>
    /// <returns>The write context.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="s"/> is <c>null</c>.</exception>
    public static IWriteContext WriteSpan(this IWriteContext s, ReadOnlySpan<byte> data)
    {
        ArgumentNullException.ThrowIfNull(s);
        if (!data.IsEmpty)
        {
            s.WriteBytes(data.ToArray().AsSpan());
        }

        return s;
    }

    private static uint[] BuildCrcTable()
    {
        var table = new uint[256];
        for (uint i = 0; i < 256; i++)
        {
            var c = i;
            for (var k = 0; k < 8; k++)
                c = (c & 1) != 0 ? (0xEDB88320u ^ (c >> 1)) : (c >> 1);
            table[i] = c;
        }
        return table;
    }
}
