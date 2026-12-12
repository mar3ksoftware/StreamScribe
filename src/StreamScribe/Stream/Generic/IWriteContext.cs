using System.Text;

namespace StreamScribe.Stream.Generic;

/// <summary>
///     Interface for writing data to a stream with various data types and endianness.
/// </summary>
public interface IWriteContext
{
    /// <summary>
    ///     Fills the stream with the specified byte value.
    /// </summary>
    /// <param name="value">The byte value to fill the stream with.</param>
    /// <returns>The updated write context.</returns>
    IWriteContext FillWith(byte value);

    /// <summary>
    ///     Writes the specified bytes to the stream.
    /// </summary>
    /// <param name="context">The bytes to write to the stream.</param>
    /// <returns>The updated write context.</returns>
    IWriteContext WriteBytes(IEnumerable<byte> context);

    /// <summary>
    ///     Writes the specified bytes to the stream.
    /// </summary>
    /// <param name="context">The bytes to write to the stream.</param>
    /// <returns>The updated write context.</returns>
    IWriteContext WriteBytes(Span<byte> context);

    /// <summary>
    ///     Writes the specified double value to the stream.
    /// </summary>
    /// <param name="value">The double value to write to the stream.</param>
    /// <returns>The updated write context.</returns>
    IWriteContext WriteDoubleBigEndian(double value);

    /// <summary>
    ///     Writes the specified double value to the stream.
    /// </summary>
    /// <param name="value">The double value to write to the stream.</param>
    /// <returns>The updated write context.</returns>
    IWriteContext WriteDoubleLittleEndian(double value);

    /// <summary>
    ///     Writes the specified float value to the stream.
    /// </summary>
    /// <param name="value">The float value to write to the stream.</param>
    /// <returns>The updated write context.</returns>
    IWriteContext WriteInt16BigEndian(short value);

    /// <summary>
    ///     Writes the specified float value to the stream.
    /// </summary>
    /// <param name="value">The float value to write to the stream.</param>
    /// <returns>The updated write context.</returns>
    IWriteContext WriteInt16LittleEndian(short value);

    /// <summary>
    ///     Writes the specified int value to the stream.
    /// </summary>
    /// <param name="value">The int value to write to the stream.</param>
    /// <returns>The updated write context.</returns>
    IWriteContext WriteInt32BigEndian(int value);

    /// <summary>
    ///     Writes the specified int value to the stream.
    /// </summary>
    /// <param name="value">The int value to write to the stream.</param>
    /// <returns>The updated write context.</returns>
    IWriteContext WriteInt32LittleEndian(int value);

    /// <summary>
    ///     Writes the specified long value to the stream.
    /// </summary>
    /// <param name="value">The long value to write to the stream.</param>
    /// <returns>The updated write context.</returns>
    IWriteContext WriteInt64BigEndian(long value);

    /// <summary>
    ///     Writes the specified long value to the stream.
    /// </summary>
    /// <param name="value">The long value to write to the stream.</param>
    /// <returns>The updated write context.</returns>
    IWriteContext WriteInt64LittleEndian(long value);

    /// <summary>
    ///     Writes the specified sbyte value to the stream.
    /// </summary>
    /// <param name="value">The sbyte value to write to the stream.</param>
    /// <returns>The updated write context.</returns>
    IWriteContext WriteInt8(sbyte value);

    /// <summary>
    ///     Writes the specified float value to the stream.
    /// </summary>
    /// <param name="value">The float value to write to the stream.</param>
    /// <returns>The updated write context.</returns>
    IWriteContext WriteSingleBigEndian(float value);

    /// <summary>
    ///     Writes the specified float value to the stream.
    /// </summary>
    /// <param name="value">The float value to write to the stream.</param>
    /// <returns>The updated write context.</returns>
    IWriteContext WriteSingleLittleEndian(float value);

    /// <summary>
    ///     Writes the specified string to the stream with big-endian encoding.
    /// </summary>
    /// <param name="context">The string to write to the stream.</param>
    /// <returns>The updated write context.</returns>
    [System.Obsolete("Legacy byte-reversing string encoding, only correct for single-byte encodings. Use WriteStringU8/U16/U32 (UTF-8, length-prefixed) or the attribute serializer instead.")]
    IWriteContext WriteStringBigEndian(ReadOnlySpan<char> context);

    /// <summary>
    ///     Writes the specified string to the stream with big-endian encoding and a specified encoding.
    /// </summary>
    /// <param name="context">The string to write to the stream.</param>
    /// <param name="encoding">The encoding to use for the string.</param>
    /// <returns>The updated write context.</returns>
    [System.Obsolete("Legacy byte-reversing string encoding, only correct for single-byte encodings. Use WriteStringU8/U16/U32 (UTF-8, length-prefixed) or the attribute serializer instead.")]
    IWriteContext WriteStringBigEndian(ReadOnlySpan<char> context, Encoding encoding);

    /// <summary>
    ///     Writes the specified string to the stream with big-endian encoding and a specified length.
    /// </summary>
    /// <param name="length">The length of the string to write to the stream.</param>
    /// <param name="context">The string to write to the stream.</param>
    /// <returns>The updated write context.</returns>
    [System.Obsolete("Legacy byte-reversing string encoding, only correct for single-byte encodings. Use WriteStringU8/U16/U32 (UTF-8, length-prefixed) or the attribute serializer instead.")]
    IWriteContext WriteStringBigEndian(int length, ReadOnlySpan<char> context);

    /// <summary>
    ///     Writes the specified string to the stream with big-endian encoding, a specified length, and a specified encoding.
    /// </summary>
    /// <param name="length">The length of the string to write to the stream.</param>
    /// <param name="context">The string to write to the stream.</param>
    /// <param name="encoding">The encoding to use for the string.</param>
    /// <returns>The updated write context.</returns>
    [System.Obsolete("Legacy byte-reversing string encoding, only correct for single-byte encodings. Use WriteStringU8/U16/U32 (UTF-8, length-prefixed) or the attribute serializer instead.")]
    IWriteContext WriteStringBigEndian(int length, ReadOnlySpan<char> context, Encoding encoding);

    /// <summary>
    ///     Writes the specified string to the stream with little-endian encoding.
    /// </summary>
    /// <param name="context">The string to write to the stream.</param>
    /// <returns>The updated write context.</returns>
    [System.Obsolete("Legacy byte-reversing string encoding, only correct for single-byte encodings. Use WriteStringU8/U16/U32 (UTF-8, length-prefixed) or the attribute serializer instead.")]
    IWriteContext WriteStringLittleEndian(ReadOnlySpan<char> context);

    /// <summary>
    ///     Writes the specified string to the stream with little-endian encoding and a specified encoding.
    /// </summary>
    /// <param name="context">The string to write to the stream.</param>
    /// <param name="encoding">The encoding to use for the string.</param>
    /// <returns>The updated write context.</returns>
    [System.Obsolete("Legacy byte-reversing string encoding, only correct for single-byte encodings. Use WriteStringU8/U16/U32 (UTF-8, length-prefixed) or the attribute serializer instead.")]
    IWriteContext WriteStringLittleEndian(ReadOnlySpan<char> context, Encoding encoding);

    /// <summary>
    ///     Writes the specified string to the stream with little-endian encoding and a specified length.
    /// </summary>
    /// <param name="length">The length of the string to write to the stream.</param>
    /// <param name="context">The string to write to the stream.</param>
    /// <returns>The updated write context.</returns>
    [System.Obsolete("Legacy byte-reversing string encoding, only correct for single-byte encodings. Use WriteStringU8/U16/U32 (UTF-8, length-prefixed) or the attribute serializer instead.")]
    IWriteContext WriteStringLittleEndian(int length, ReadOnlySpan<char> context);

    /// <summary>
    ///     Writes the specified string to the stream with little-endian encoding and a specified length and encoding.
    /// </summary>
    /// <param name="length">The length of the string to write to the stream.</param>
    /// <param name="context">The string to write to the stream.</param>
    /// <param name="encoding">The encoding to use for the string.</param>
    /// <returns>The updated write context.</returns>
    [System.Obsolete("Legacy byte-reversing string encoding, only correct for single-byte encodings. Use WriteStringU8/U16/U32 (UTF-8, length-prefixed) or the attribute serializer instead.")]
    IWriteContext WriteStringLittleEndian(int length, ReadOnlySpan<char> context, Encoding encoding);

    /// <summary>
    ///     Writes the specified ushort value to the stream with big-endian encoding.
    /// </summary>
    /// <param name="value">The ushort value to write to the stream.</param>
    /// <returns>The updated write context.</returns>
    IWriteContext WriteUInt16BigEndian(ushort value);

    /// <summary>
    ///     Writes the specified ushort value to the stream with little-endian encoding.
    /// </summary>
    /// <param name="value">The ushort value to write to the stream.</param>
    /// <returns>The updated write context.</returns>
    IWriteContext WriteUInt16LittleEndian(ushort value);

    /// <summary>
    ///     Writes the specified uint value to the stream with big-endian encoding.
    /// </summary>
    /// <param name="value">The uint value to write to the stream.</param>
    /// <returns>The updated write context.</returns>
    IWriteContext WriteUInt32BigEndian(uint value);

    /// <summary>
    ///     Writes the specified uint value to the stream with little-endian encoding.
    /// </summary>
    /// <param name="value">The uint value to write to the stream.</param>
    /// <returns>The updated write context.</returns>
    IWriteContext WriteUInt32LittleEndian(uint value);

    /// <summary>
    ///     Writes the specified ulong value to the stream with big-endian encoding.
    /// </summary>
    /// <param name="value">The ulong value to write to the stream.</param>
    /// <returns>The updated write context.</returns>
    IWriteContext WriteUInt64BigEndian(ulong value);

    /// <summary>
    ///     Writes the specified ulong value to the stream with little-endian encoding.
    /// </summary>
    /// <param name="value">The ulong value to write to the stream.</param>
    /// <returns>The updated write context.</returns>
    IWriteContext WriteUInt64LittleEndian(ulong value);

    /// <summary>
    ///     Writes the specified byte value to the stream.
    /// </summary>
    /// <param name="value">The byte value to write to the stream.</param>
    /// <returns>The updated write context.</returns>
    IWriteContext WriteUInt8(byte value);
}
