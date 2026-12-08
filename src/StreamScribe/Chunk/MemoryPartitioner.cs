using System.Runtime.CompilerServices;

namespace StreamScribe.Chunk;

/// <summary>
///     Provides methods for partitioning memory into chunks.
/// </summary>
public static class MemoryPartitioner
{
    /// <summary>
    ///     Generates chunks with the specified size. Last chunk may be smaller if data is not aligned.
    ///     Zero-copy: chunk slices share the single source array.
    /// </summary>
    /// <param name="chunkSize">Size of a single chunk. Must be &gt; 0.</param>
    /// <param name="data">Data to partition into chunks.</param>
    public static IEnumerable<MemoryChunk> GenerateChunks(int chunkSize, IEnumerable<byte> data)
    {
        ArgumentNullException.ThrowIfNull(data);
        if (chunkSize <= 0) throw new ArgumentOutOfRangeException(nameof(chunkSize), "Chunk size must be > 0.");
        // Single copy for arbitrary enumerables (v1 did the same ToArray, then
        // copied AGAIN per chunk — this version slices the one array instead).
        var source = data as byte[] ?? [.. data];
        return GenerateChunks(chunkSize, (ReadOnlyMemory<byte>)source);
    }

    /// <summary>
    ///     Zero-copy overload. Chunk slices share <paramref name="data"/> (no per-chunk copy).
    /// </summary>
    public static IEnumerable<MemoryChunk> GenerateChunks(int chunkSize, ReadOnlyMemory<byte> data)
    {
        if (chunkSize <= 0) throw new ArgumentOutOfRangeException(nameof(chunkSize), "Chunk size must be > 0.");
        return GenerateChunksCore(chunkSize, data);
    }

    /// <summary>
    ///     Asynchronously generates chunks. Kept for v1 compatibility; prefer
    ///     <see cref="GenerateChunksAsyncEnumerable"/> for large inputs.
    /// </summary>
    public static Task<IEnumerable<MemoryChunk>> GenerateChunksAsync(int chunkSize, IEnumerable<byte> data)
    {
        ArgumentNullException.ThrowIfNull(data);
        if (chunkSize <= 0) throw new ArgumentOutOfRangeException(nameof(chunkSize), "Chunk size must be > 0.");
        return Task.Run(() => GenerateChunks(chunkSize, data));
    }

    /// <summary>Async overload with cancellation.</summary>
    public static Task<IEnumerable<MemoryChunk>> GenerateChunksAsync(int chunkSize, IEnumerable<byte> data, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(data);
        if (chunkSize <= 0) throw new ArgumentOutOfRangeException(nameof(chunkSize), "Chunk size must be > 0.");
        return Task.Run(() => GenerateChunks(chunkSize, data), cancellationToken);
    }

    /// <summary>
    ///     Streaming chunker: yields slices without ever materializing a list.
    /// </summary>
    public static async IAsyncEnumerable<MemoryChunk> GenerateChunksAsyncEnumerable(
        int chunkSize,
        IAsyncEnumerable<byte> data,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        if (chunkSize <= 0) throw new ArgumentOutOfRangeException(nameof(chunkSize), "Chunk size must be > 0.");
        ArgumentNullException.ThrowIfNull(data);

        var buffer = new byte[chunkSize];
        var filled = 0;
        var offset = 0;

        await foreach (var b in data.WithCancellation(cancellationToken).ConfigureAwait(false))
        {
            buffer[filled++] = b;
            if (filled == chunkSize)
            {
                yield return new MemoryChunk(new ReadOnlyMemory<byte>(buffer.ToArray()), offset);
                offset += chunkSize;
                filled = 0;
            }
        }

        if (filled > 0)
        {
            yield return new MemoryChunk(new ReadOnlyMemory<byte>(buffer.Take(filled).ToArray()), offset);
        }
    }

    private static IEnumerable<MemoryChunk> GenerateChunksCore(int chunkSize, ReadOnlyMemory<byte> data)
    {
        var dataLength = data.Length;
        if (dataLength == 0) yield break;

        var chunkCount = dataLength / chunkSize;
        var lastChunkSize = dataLength % chunkSize;

        for (var i = 0; i < chunkCount; i++)
        {
            var chunkOffset = i * chunkSize;
            yield return new MemoryChunk(data.Slice(chunkOffset, chunkSize), chunkOffset);
        }

        if (lastChunkSize <= 0)
            yield break;

        var lastChunkOffset = chunkCount * chunkSize;
        yield return new MemoryChunk(data.Slice(lastChunkOffset, lastChunkSize), lastChunkOffset);
    }
}
