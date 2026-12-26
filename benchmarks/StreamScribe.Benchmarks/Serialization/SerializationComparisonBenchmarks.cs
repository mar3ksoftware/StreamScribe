using System.Buffers;

using BenchmarkDotNet.Attributes;

using MemoryPack;
using MessagePack;

using ProtoBuf;

using StreamScribe.Serialization;

namespace StreamScribe.Benchmarks.Serialization;

// Equivalent payloads shaped the same way in every library:
// Health (int), Name (string), Scores (int[]).
[MemoryPackable]
public sealed partial class BenchPlayerMemoryPack
{
    public int Health { get; set; }

    public string Name { get; set; } = "";

    public int[] Scores { get; set; } = Array.Empty<int>();
}

[MessagePackObject]
public sealed class BenchPlayerMsgPack
{
    [Key(0)]
    public int Health { get; set; }

    [Key(1)]
    public string Name { get; set; } = "";

    [Key(2)]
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

// Head-to-head of equivalent payloads at two sizes (ScoresCount 4 and 256).
// Run with:
// dotnet run -c Release --project benchmarks/StreamScribe.Benchmarks -- --filter "*SerializationComparison*"
// Add --job short for a quicker, less accurate pass.
[MemoryDiagnoser]
public class SerializationComparisonBenchmarks
{
    [Params(4, 256)]
    public int ScoresCount { get; set; }

    private BenchPlayerScribe _scribe = null!;
    private BenchPlayerMemoryPack _memoryPack = null!;
    private BenchPlayerMsgPack _msgPack = null!;
    private BenchPlayerProto _proto = null!;

    private byte[] _scribeBytes = Array.Empty<byte>();
    private byte[] _memoryPackBytes = Array.Empty<byte>();
    private byte[] _msgPackBytes = Array.Empty<byte>();
    private byte[] _protoBytes = Array.Empty<byte>();

    private readonly ArrayBufferWriter<byte> _bufferWriter = new();
    private readonly byte[] _spanBuffer = new byte[8192];

    private static int[] MakeScores(int count)
    {
        var scores = new int[count];
        for (var i = 0; i < count; i++)
        {
            scores[i] = i + 1;
        }

        return scores;
    }

    [GlobalSetup]
    public void Setup()
    {
        _scribe = new BenchPlayerScribe { Health = 87, Name = "Nova", Scores = MakeScores(ScoresCount) };
        _memoryPack = new BenchPlayerMemoryPack { Health = 87, Name = "Nova", Scores = MakeScores(ScoresCount) };
        _msgPack = new BenchPlayerMsgPack { Health = 87, Name = "Nova", Scores = MakeScores(ScoresCount) };
        _proto = new BenchPlayerProto { Health = 87, Name = "Nova", Scores = MakeScores(ScoresCount) };

        _scribeBytes = ScribeSerializer.Serialize(_scribe);
        _memoryPackBytes = MemoryPackSerializer.Serialize(_memoryPack);
        _msgPackBytes = MessagePackSerializer.Serialize(_msgPack);
        using var stream = new MemoryStream();
        Serializer.Serialize(stream, _proto);
        _protoBytes = stream.ToArray();
    }

    // NOTE: no [IterationSetup] here - BenchmarkDotNet forces InvocationCount=1
    // when iteration setup/cleanup is present, which makes every row noisy
    // (single-op iterations). The buffer reset lives inside Scribe_SerializeTo.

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
        return _scribe.ScribeSerialize();
    }

    [Benchmark]
    public BenchPlayerScribe Scribe_Generated_Deserialize()
    {
        return BenchPlayerScribe.ScribeDeserialize(_scribeBytes);
    }

    // Span-cursor generated paths (3.3): direct cursor writes/reads.
    [Benchmark]
    public int Scribe_Generated_SerializeToSpan()
    {
        return _scribe.ScribeSerializeToSpan(_spanBuffer.AsSpan());
    }

    [Benchmark]
    public BenchPlayerScribe Scribe_Generated_DeserializeSpan()
    {
        return BenchPlayerScribe.ScribeDeserializeSpan(_scribeBytes.AsSpan());
    }

    // 3.0 span-first paths: pooled staging write + zero-copy memory read.
    [Benchmark]
    public int Scribe_SerializeTo()
    {
        _bufferWriter.ResetWrittenCount();
        ScribeSerializer.SerializeTo(_scribe, _bufferWriter);
        return _bufferWriter.WrittenCount;
    }

    [Benchmark]
    public int Scribe_SerializeToSpan()
    {
        return ScribeSerializer.SerializeToSpan(_scribe, _spanBuffer.AsSpan());
    }

    [Benchmark]
    public BenchPlayerScribe Scribe_DeserializeMemory()
    {
        return ScribeSerializer.Deserialize<BenchPlayerScribe>(_scribeBytes.AsMemory());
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
    public byte[] MsgPack_Serialize()
    {
        return MessagePackSerializer.Serialize(_msgPack);
    }

    [Benchmark]
    public BenchPlayerMsgPack MsgPack_Deserialize()
    {
        return MessagePackSerializer.Deserialize<BenchPlayerMsgPack>(_msgPackBytes);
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
