using System.Text;

namespace StreamScribe.Stream.Generic;

/// <summary>
///     Interface for reading data from a stream with various data types and endianness.
/// </summary>
public interface IReadContext
{
    /// <summary>
    ///     Gets the current position in the stream.
    /// </summary>
    /// <param name="offset">Move the pointer positon by the value of the offset.</param>
    void MoveBy(int offset);

    /// <summary>
    ///     Moves the current position in the stream to the specified position.
    /// </summary>
    /// <param name="position">The position to move to in the stream.</param>
    void MoveTo(int position);

    /// <summary>
    ///     Reads a specified number of bytes from the stream.
    /// </summary>
    /// <param name="amount">The number of bytes to read.</param>
    /// <returns>An enumerable collection of bytes read from the stream.</returns>
    IEnumerable<byte> ReadBytes(int amount);

    /// <summary>
    ///     Reads a specified number of bytes from the stream and returns them as an array.
    /// </summary>
    /// <returns>The double value read from the stream.</returns>
    double ReadDoubleBigEndian();

    /// <summary>
    ///     Reads a specified number of bytes from the stream and returns them as an array.
    /// </summary>
    /// <returns>The double value read from the stream.</returns>
    double ReadDoubleLittleEndian();

    /// <summary>
    ///     Reads a specified number of bytes from the stream and returns them as an array.
    /// </summary>
    /// <returns>The short value read from the stream.</returns>
    short ReadInt16BigEndian();

    /// <summary>
    ///     Reads a specified number of bytes from the stream and returns them as an array.
    /// </summary>
    /// <returns>The short value read from the stream.</returns>
    short ReadInt16LittleEndian();

    /// <summary>
    ///     Reads a specified number of bytes from the stream and returns them as an array.
    /// </summary>
    /// <returns>The int value read from the stream.</returns>
    int ReadInt32BigEndian();

    /// <summary>
    ///     Reads a specified number of bytes from the stream and returns them as an array.
    /// </summary>
    /// <returns>The int value read from the stream.</returns>
    int ReadInt32LittleEndian();

    /// <summary>
    ///     Reads a specified number of bytes from the stream and returns them as an array.
    /// </summary>
    /// <returns>The long value read from the stream.</returns>
    long ReadInt64BigEndian();

    /// <summary>
    ///     Reads a specified number of bytes from the stream and returns them as an array.
    /// </summary>
    /// <returns>The long value read from the stream.</returns>
    long ReadInt64LittleEndian();

    /// <summary>
    ///     Reads a specified number of bytes from the stream and returns them as an array.
    /// </summary>
    /// <returns>The sbyte value read from the stream.</returns>
    sbyte ReadInt8();

    /// <summary>
    ///     Reads a specified number of bytes from the stream and returns them as an array.
    /// </summary>
    /// <returns>The float value read from the stream.</returns>
    float ReadSingleBigEndian();

    /// <summary>
    ///     Reads a specified number of bytes from the stream and returns them as an array.
    /// </summary>
    /// <returns>The float value read from the stream.</returns>
    float ReadSingleLittleEndian();

    /// <summary>
    ///     Reads a specified number of bytes from the stream and returns them as an array.
    /// </summary>
    /// <returns>The string value read from the stream.</returns>
    [System.Obsolete("Legacy byte-reversing string encoding, only correct for single-byte encodings. Use ReadStringU8/U16/U32 (UTF-8, length-prefixed) or the attribute serializer instead.")]
    string ReadStringBigEndian(int length);

    /// <summary>
    ///     Reads a specified number of bytes from the stream and returns them as an array.
    /// </summary>
    /// <returns>The string value read from the stream.</returns>
    [System.Obsolete("Legacy byte-reversing string encoding, only correct for single-byte encodings. Use ReadStringU8/U16/U32 (UTF-8, length-prefixed) or the attribute serializer instead.")]
    string ReadStringBigEndian(int length, Encoding encoding);

    /// <summary>
    ///     Reads a specified number of bytes from the stream and returns them as an array.
    /// </summary>
    /// <returns>The string value read from the stream.</returns>
    [System.Obsolete("Legacy byte-reversing string encoding, only correct for single-byte encodings. Use ReadStringU8/U16/U32 (UTF-8, length-prefixed) or the attribute serializer instead.")]
    string ReadStringLittleEndian(int length);

    /// <summary>
    ///     Reads a specified number of bytes from the stream and returns them as an array.
    /// </summary>
    /// <returns>The string value read from the stream.</returns>
    [System.Obsolete("Legacy byte-reversing string encoding, only correct for single-byte encodings. Use ReadStringU8/U16/U32 (UTF-8, length-prefixed) or the attribute serializer instead.")]
    string ReadStringLittleEndian(int length, Encoding encoding);

    /// <summary>
    ///     Reads a specified number of bytes from the stream and returns them as an array.
    /// </summary>
    /// <returns>The ushort value read from the stream.</returns>
    ushort ReadUInt16BigEndian();

    /// <summary>
    ///     Reads a specified number of bytes from the stream and returns them as an array.
    /// </summary>
    /// <returns>The ushort value read from the stream.</returns>
    ushort ReadUInt16LittleEndian();

    /// <summary>
    ///     Reads a specified number of bytes from the stream and returns them as an array.
    /// </summary>
    /// <returns>The uint value read from the stream.</returns>
    uint ReadUInt32BigEndian();

    /// <summary>
    ///     Reads a specified number of bytes from the stream and returns them as an array.
    /// </summary>
    /// <returns>The uint value read from the stream.</returns>
    uint ReadUInt32LittleEndian();

    /// <summary>
    ///     Reads a specified number of bytes from the stream and returns them as an array.
    /// </summary>
    /// <returns>The ulong value read from the stream.</returns>
    ulong ReadUInt64BigEndian();

    /// <summary>
    ///     Reads a specified number of bytes from the stream and returns them as an array.
    /// </summary>
    /// <returns>The ulong value read from the stream.</returns>
    ulong ReadUInt64LittleEndian();

    /// <summary>
    ///     Reads a specified number of bytes from the stream and returns them as an array.
    /// </summary>
    /// <returns>The byte value read from the stream.</returns>
    byte ReadUInt8();
}
