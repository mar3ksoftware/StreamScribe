namespace StreamScribe.Chunk;

/// <summary>
///     Chunk of bytes with its offset in the original data.
/// </summary>
/// <param name="Data">
///     Data for this chunk. Slices share the source array (no per-chunk copy).
/// </param>
/// <param name="Position">
///     Offset of this chunk in the original data.
/// </param>
public readonly record struct MemoryChunk(ReadOnlyMemory<byte> Data, int Position);
