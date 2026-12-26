using System.Buffers.Binary;

namespace StreamScribe;

/// <summary>
/// Float/double span primitives built on the integer <see cref="BinaryPrimitives"/>
/// methods. The BCL's own <c>WriteSingle*</c>/<c>WriteDouble*</c>/<c>ReadSingle*</c>/
/// <c>ReadDouble*</c> helpers do not exist on netstandard2.1, so the library routes
/// every float span access through here; behavior (and bytes) are identical on all
/// target frameworks.
/// </summary>
internal static class ScribeFloatPrimitives
{
    /// <summary>Writes a <see cref="float"/> in little-endian byte order.</summary>
    /// <param name="destination">The destination span (at least 4 bytes).</param>
    /// <param name="value">The value to write.</param>
    public static void WriteSingleLittleEndian(Span<byte> destination, float value)
        => BinaryPrimitives.WriteInt32LittleEndian(destination, BitConverter.SingleToInt32Bits(value));

    /// <summary>Writes a <see cref="float"/> in big-endian byte order.</summary>
    /// <param name="destination">The destination span (at least 4 bytes).</param>
    /// <param name="value">The value to write.</param>
    public static void WriteSingleBigEndian(Span<byte> destination, float value)
        => BinaryPrimitives.WriteInt32BigEndian(destination, BitConverter.SingleToInt32Bits(value));

    /// <summary>Reads a <see cref="float"/> in little-endian byte order.</summary>
    /// <param name="source">The source span (at least 4 bytes).</param>
    /// <returns>The decoded value.</returns>
    public static float ReadSingleLittleEndian(ReadOnlySpan<byte> source)
        => BitConverter.Int32BitsToSingle(BinaryPrimitives.ReadInt32LittleEndian(source));

    /// <summary>Reads a <see cref="float"/> in big-endian byte order.</summary>
    /// <param name="source">The source span (at least 4 bytes).</param>
    /// <returns>The decoded value.</returns>
    public static float ReadSingleBigEndian(ReadOnlySpan<byte> source)
        => BitConverter.Int32BitsToSingle(BinaryPrimitives.ReadInt32BigEndian(source));

    /// <summary>Writes a <see cref="double"/> in little-endian byte order.</summary>
    /// <param name="destination">The destination span (at least 8 bytes).</param>
    /// <param name="value">The value to write.</param>
    public static void WriteDoubleLittleEndian(Span<byte> destination, double value)
        => BinaryPrimitives.WriteInt64LittleEndian(destination, BitConverter.DoubleToInt64Bits(value));

    /// <summary>Writes a <see cref="double"/> in big-endian byte order.</summary>
    /// <param name="destination">The destination span (at least 8 bytes).</param>
    /// <param name="value">The value to write.</param>
    public static void WriteDoubleBigEndian(Span<byte> destination, double value)
        => BinaryPrimitives.WriteInt64BigEndian(destination, BitConverter.DoubleToInt64Bits(value));

    /// <summary>Reads a <see cref="double"/> in little-endian byte order.</summary>
    /// <param name="source">The source span (at least 8 bytes).</param>
    /// <returns>The decoded value.</returns>
    public static double ReadDoubleLittleEndian(ReadOnlySpan<byte> source)
        => BitConverter.Int64BitsToDouble(BinaryPrimitives.ReadInt64LittleEndian(source));

    /// <summary>Reads a <see cref="double"/> in big-endian byte order.</summary>
    /// <param name="source">The source span (at least 8 bytes).</param>
    /// <returns>The decoded value.</returns>
    public static double ReadDoubleBigEndian(ReadOnlySpan<byte> source)
        => BitConverter.Int64BitsToDouble(BinaryPrimitives.ReadInt64BigEndian(source));
}
