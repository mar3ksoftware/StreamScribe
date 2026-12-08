namespace StreamScribe.Stream.Generic;

/// <summary>
///     Interface for reading and writing data to a stream with various data types and endianness.
/// </summary>
public interface IStreamContext : IEnumerable<byte>, IEquatable<IStreamContext>, ICloneable, IDisposable
{
    /// <summary>
    ///     Gets or sets the byte at the specified index in the stream.
    /// </summary>
    byte this[int index] { get; }

    /// <summary>Total number of bytes currently stored.</summary>
    int Length { get; }

    /// <summary>Current read/write position (0..Length).</summary>
    int Position { get; }

    /// <summary>Bytes remaining from <see cref="Position"/> to the end.</summary>
    int Remaining { get; }
}
