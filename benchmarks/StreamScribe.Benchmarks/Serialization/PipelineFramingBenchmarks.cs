using System.Buffers;
using System.Buffers.Binary;
using System.IO.Pipelines;

using BenchmarkDotNet.Attributes;

using StreamScribe.Serialization;

namespace StreamScribe.Benchmarks.Serialization;

// Framing/buffer-writer paths over the same BenchPlayerScribe payload used by
// SerializationComparisonBenchmarks. Run with:
// dotnet run -c Release --project benchmarks/StreamScribe.Benchmarks --filter *PipelineFraming*
[MemoryDiagnoser]
public class PipelineFramingBenchmarks
{
    private readonly BenchPlayerScribe _player = new() { Health = 87, Name = "Nova", Scores = new[] { 1, 2, 3, 4 } };

    private byte[] _framed = Array.Empty<byte>();

    private Pipe _readPipe = new();

    [GlobalSetup]
    public void Setup()
    {
        var payload = ScribeSerializer.Serialize(_player);
        _framed = new byte[4 + payload.Length];
        BinaryPrimitives.WriteUInt32LittleEndian(_framed, (uint)payload.Length);
        payload.CopyTo(_framed.AsSpan(4));
    }

    [IterationSetup]
    public void SetupReadPipe()
    {
        _readPipe = new Pipe();
        var span = _readPipe.Writer.GetSpan(_framed.Length);
        _framed.CopyTo(span);
        _readPipe.Writer.Advance(_framed.Length);
        _readPipe.Writer.Complete();
    }

    [Benchmark]
    public byte[] Serialize_Plain()
    {
        return ScribeSerializer.Serialize(_player);
    }

    [Benchmark]
    public int SerializeTo_BufferWriter()
    {
        var writer = new ArrayBufferWriter<byte>();
        ScribeSerializer.SerializeTo(_player, writer);
        return writer.WrittenCount;
    }

    [Benchmark]
    public async Task Stream_Framing_Serialize()
    {
        using var stream = new MemoryStream();
        await ScribeFraming.WriteMessageAsync(stream, _player);
    }

    [Benchmark]
    public async Task Pipe_Framing_Serialize()
    {
        var pipe = new Pipe();
        await ScribePipeFraming.WriteMessageAsync(pipe.Writer, _player);
        pipe.Writer.Complete();
        pipe.Reader.Complete();
    }

    [Benchmark]
    public async Task<BenchPlayerScribe> Stream_Framing_Deserialize()
    {
        using var stream = new MemoryStream(_framed);
        return await ScribeFraming.ReadMessageAsync<BenchPlayerScribe>(stream);
    }

    [Benchmark]
    public async Task<BenchPlayerScribe> Pipe_Framing_Deserialize()
    {
        return await ScribePipeFraming.ReadMessageAsync<BenchPlayerScribe>(_readPipe.Reader);
    }
}
