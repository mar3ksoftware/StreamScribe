using BenchmarkDotNet.Attributes;

using MemoryPack;

using ProtoBuf;

using StreamScribe.Serialization;
using StreamScribe.Stream;

namespace StreamScribe.Benchmarks.Serialization;

[MemoryPackable]
public sealed partial class BenchPlayerMemoryPack
{
    public int Health { get; set; }

    public string Name { get; set; } = "";

    public int[] Scores { get; set; } = Array.Empty<int>();
}

[ProtoContract]
public sealed class BenchPlayerProto
{
    [ProtoMember(1)]
    public int Health { get; set; }

    [ProtoMember(2)]
    public string Name { get; set; } = "";

    [ProtoMember(3)]
    public int[] Scores { get; set; } = Array.Empty<int>();
}

[ScribeSerializable]
public sealed partial class BenchPlayerScribe
{
    [ScribeField(0)] public int Health { get; set; }

    [ScribeField(1)] public string Name { get; set; } = "";

    [ScribeField(2)] public int[] Scores { get; set; } = Array.Empty<int>();
}

// Head-to-head of equivalent payloads. Run with:
// dotnet run -c Release --project benchmarks/StreamScribe.Benchmarks --filter *SerializationComparison*
[MemoryDiagnoser]
public class SerializationComparisonBenchmarks
{
    private readonly BenchPlayerScribe _scribe = new() { Health = 87, Name = "Nova", Scores = new[] { 1, 2, 3, 4 } };
    private readonly BenchPlayerMemoryPack _memoryPack = new() { Health = 87, Name = "Nova", Scores = new[] { 1, 2, 3, 4 } };
    private readonly BenchPlayerProto _proto = new() { Health = 87, Name = "Nova", Scores = new[] { 1, 2, 3, 4 } };

    private byte[] _scribeBytes = Array.Empty<byte>();
    private byte[] _memoryPackBytes = Array.Empty<byte>();
    private byte[] _protoBytes = Array.Empty<byte>();

    [GlobalSetup]
    public void Setup()
    {
        _scribeBytes = ScribeSerializer.Serialize(_scribe);
        _memoryPackBytes = MemoryPackSerializer.Serialize(_memoryPack);
        using var stream = new MemoryStream();
        Serializer.Serialize(stream, _proto);
        _protoBytes = stream.ToArray();
    }

    [Benchmark]
    public byte[] Scribe_Reflection_Serialize()
    {
        return ScribeSerializer.Serialize(_scribe);
    }

    [Benchmark]
    public BenchPlayerScribe Scribe_Reflection_Deserialize()
    {
        return ScribeSerializer.Deserialize<BenchPlayerScribe>(_scribeBytes);
    }

    [Benchmark]
    public byte[] Scribe_Generated_Serialize()
    {
        using var stream = StreamBuilder.CreateMutable();
        _scribe.ScribeWriteTo(stream);
        return stream.ToArraySafe();
    }

    [Benchmark]
    public BenchPlayerScribe Scribe_Generated_Deserialize()
    {
        using var read = StreamBuilder.CreateImmutable(_scribeBytes);
        return BenchPlayerScribe.ScribeReadFrom(read);
    }

    [Benchmark]
    public byte[] MemoryPack_Serialize()
    {
        return MemoryPackSerializer.Serialize(_memoryPack);
    }

    [Benchmark]
    public BenchPlayerMemoryPack? MemoryPack_Deserialize()
    {
        return MemoryPackSerializer.Deserialize<BenchPlayerMemoryPack>(_memoryPackBytes);
    }

    [Benchmark]
    public byte[] Protobuf_Serialize()
    {
        using var stream = new MemoryStream();
        Serializer.Serialize(stream, _proto);
        return stream.ToArray();
    }

    [Benchmark]
    public BenchPlayerProto Protobuf_Deserialize()
    {
        using var stream = new MemoryStream(_protoBytes);
        return Serializer.Deserialize<BenchPlayerProto>(stream);
    }
}
