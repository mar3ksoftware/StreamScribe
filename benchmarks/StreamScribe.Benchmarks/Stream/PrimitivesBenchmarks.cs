using BenchmarkDotNet.Attributes;

using StreamScribe.Chunk;
using StreamScribe.Stream;
using StreamScribe.Stream.Generic;

namespace StreamScribe.Benchmarks.Stream;

[MemoryDiagnoser]
public class PrimitivesBenchmarks
{
    private readonly byte[] _source = Enumerable.Range(0, 4096).Select(i => (byte)i).ToArray();

    [Benchmark]
    public void WriteInt32_Endianness_Enum()
    {
        using var s = StreamBuilder.GetInstance().BuildMutableStream();
        for (var i = 0; i < 100; i++) s.WriteInt32(i, Endian.Little);
    }

    [Benchmark]
    public void WriteInt32_Legacy_Pair()
    {
        using var s = StreamBuilder.GetInstance().BuildMutableStream();
        for (var i = 0; i < 100; i++) s.WriteInt32LittleEndian(i);
    }

    [Benchmark]
    public void WriteVarUInt32_100()
    {
        using var s = StreamBuilder.GetInstance().BuildMutableStream();
        for (var i = 0; i < 100; i++) s.WriteVarUInt32((uint)i);
    }

    [Benchmark]
    public void Partitioner_ZeroCopy_4K()
    {
        foreach (var _ in MemoryPartitioner.GenerateChunks(256, (ReadOnlyMemory<byte>)_source)) { }
    }

    [Benchmark]
    public void Partitioner_Compat_4K()
    {
        foreach (var _ in MemoryPartitioner.GenerateChunks(256, (IEnumerable<byte>)_source)) { }
    }
}
