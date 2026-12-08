namespace StreamScribe.Stream.Generic;

/// <summary>
/// Represents a mutable stream that supports reading and writing operations.
/// </summary>
public interface IMutableStream : IStreamContext, IReadContext, IWriteContext
{
}
