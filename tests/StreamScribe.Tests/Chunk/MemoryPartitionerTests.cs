using StreamScribe.Chunk;
using StreamScribe.Stream.Generic;
using StreamScribe.Tests.Attributes;

namespace StreamScribe.Tests.Chunk;

public sealed class MemoryPartitionerTests
{
    [Theory]
    [ScribeAutoData]
    public void GenerateChunks_Test(int size, IEnumerable<byte> source)
    {
        var chunkSize = Math.Abs(size % 1024) + 1;
        var chunks = MemoryPartitioner.GenerateChunks(chunkSize, source);
        Assert.NotEmpty(chunks);
    }

    [Theory]
    [ScribeAutoData]
    public async Task GenerateChunksAsync_Test(int size, IEnumerable<byte> source)
    {
        var chunkSize = Math.Abs(size % 1024) + 1;
        var chunks = await MemoryPartitioner.GenerateChunksAsync(chunkSize, source);
        Assert.NotEmpty(chunks);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(-1024)]
    public void GenerateChunks_InvalidSize_Throws(int chunkSize)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            MemoryPartitioner.GenerateChunks(chunkSize, (IEnumerable<byte>)new byte[16]).ToList());
    }

    [Fact]
    public void GenerateChunks_Empty_ReturnsEmpty()
    {
        Assert.Empty(MemoryPartitioner.GenerateChunks(16, (IEnumerable<byte>)Array.Empty<byte>()));
    }

    [Fact]
    public void GenerateChunks_ZeroCopy_SlicesShareMemory()
    {
        var source = Enumerable.Range(0, 100).Select(i => (byte)i).ToArray();
        var chunks = MemoryPartitioner.GenerateChunks(30, (ReadOnlyMemory<byte>)source).ToList();
        Assert.Equal(4, chunks.Count); // 30+30+30+10
        Assert.Equal(10, chunks[^1].Data.Length);
        Assert.Equal(90, chunks[^1].Position);
        // Slices, not copies: same underlying array.
        Assert.Equal(source[0], chunks[0].Data.Span[0]);
        Assert.Equal(source[95], chunks[^1].Data.Span[5]);
    }

    [Fact]
    public async Task GenerateChunksAsyncEnumerable_Works()
    {
        async IAsyncEnumerable<byte> Source()
        {
            for (var i = 0; i < 10; i++) yield return (byte)i;
            await Task.CompletedTask;
        }

        var chunks = new List<MemoryChunk>();
        await foreach (var c in MemoryPartitioner.GenerateChunksAsyncEnumerable(4, Source()))
        {
            chunks.Add(c);
        }
        Assert.Equal(3, chunks.Count); // 4+4+2
        Assert.Equal(2, chunks[^1].Data.Length);
    }
}
