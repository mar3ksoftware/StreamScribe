using BenchmarkDotNet.Attributes;
using StreamScribe.Serialization;

namespace StreamScribe.Benchmarks;

/// <summary>Nested benchmark model.</summary>
[ScribeSerializable]
public sealed partial class BenchInner
{
    /// <summary>Inner value.</summary>
    [ScribeField(0)] public int X { get; set; }

    /// <summary>Inner label.</summary>
    [ScribeField(1)] public string S { get; set; } = "";
}

/// <summary>Benchmark packet: primitives, string, bytes, list, nested model, gated and optional members.</summary>
[ScribeSerializable]
public sealed partial class BenchPacket
{
    /// <summary>Packet identifier.</summary>
    [ScribeField(0)] public int Id { get; set; }

    /// <summary>Packet name.</summary>
    [ScribeField(1)] public string Name { get; set; } = "";

    /// <summary>Payload bytes.</summary>
    [ScribeField(2)] public byte[] Data { get; set; } = [];

    /// <summary>Score list.</summary>
    [ScribeField(3)] public List<int> Scores { get; set; } = new();

    /// <summary>Nested header.</summary>
    [ScribeField(4)] public BenchInner Inner { get; set; } = new();

    /// <summary>Whether the trailer follows.</summary>
    [ScribeField(5)] public bool HasTrailer { get; set; }

    /// <summary>Optional trailer text.</summary>
    [ScribeField(6, When = nameof(HasTrailer))] public string Trailer { get; set; } = "";

    /// <summary>Trailing optional value.</summary>
    [ScribeField(7, Optional = true)] public double Tail { get; set; }
}

/// <summary>
/// Serialize / deserialize / frame-scan / inspect benchmarks over a fixed
/// representative packet. Run with:
/// <code>dotnet run --project benchmarks/StreamScribe.Benchmarks -c Release</code>
/// </summary>
[MemoryDiagnoser]
public class StreamScribeBenchmarks
{
    private BenchPacket _packet = null!;
    private byte[] _bytes = Array.Empty<byte>();
    private byte[] _framed = Array.Empty<byte>();

    /// <summary>Builds the sample packet, its raw payload, and a framed copy.</summary>
    [GlobalSetup]
    public void Setup()
    {
        _packet = new BenchPacket
        {
            Id = 42,
            Name = "benchmark-packet",
            Data = [1, 2, 3, 4, 5, 6, 7, 8],
            Scores = [10, 20, 30, 40],
            Inner = new BenchInner { X = -7, S = "inner" },
            HasTrailer = true,
            Trailer = "trailer",
            Tail = 2.5,
        };
        _bytes = ScribeSerializer.Serialize(_packet);
        using var stream = new MemoryStream();
        ScribeFraming.WriteMessageAsync(stream, _packet).GetAwaiter().GetResult();
        _framed = stream.ToArray();
    }

    /// <summary>Serializes the sample packet to a new byte array.</summary>
    [Benchmark]
    public byte[] SerializePacket() => ScribeSerializer.Serialize(_packet);

    /// <summary>Deserializes the sample payload.</summary>
    [Benchmark]
    public BenchPacket DeserializePacket() => ScribeSerializer.Deserialize<BenchPacket>(_bytes);

    /// <summary>Scans the framed capture (one frame).</summary>
    [Benchmark]
    public IReadOnlyList<ScribeFrameInfo> ScanFrames() => ScribeFraming.ScanFrames(_framed);

    /// <summary>Inspects (decodes without materializing) the sample payload.</summary>
    [Benchmark]
    public IReadOnlyList<ScribeInspectEntry> InspectEntries() => ScribeDebug.InspectEntries(typeof(BenchPacket), _bytes);
}
