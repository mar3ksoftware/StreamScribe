namespace StreamScribe.Stream.Generic;

/// <summary>
/// Represents a stream that is immutable and can be read from.
/// </summary>
public interface IImmutableStream : IStreamContext, IReadContext
{
}
