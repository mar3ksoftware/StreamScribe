using System.Buffers;
using System.Buffers.Binary;
using System.IO.Pipelines;

using BenchmarkDotNet.Attributes;

using StreamScribe.Serialization;

namespace StreamScribe.Benchmarks.Serialization;

// Sync framing/buffer-writer paths over the same BenchPlayerScribe payload
// used by SerializationComparisonBenchmarks. Kept in its own class (no async
// methods) so it measures under the default job, directly comparable with
// Scribe_Reflection_Serialize there (~1.2 us for this payload).
// Run with:
// dotnet run -c Release --project benchmarks/StreamScribe.Benchmarks -- --filter "*PipelineFraming*"
[MemoryDiagnoser]
public class PipelineFramingSyncBenchmarks
{
    private readonly BenchPlayerScribe _player = new() { Health = 87, Name = "Nova", Scores = new[] { 1, 2, 3, 4 } };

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
}

// Async framing paths over the same payload. Run with:
// dotnet run -c Release --project benchmarks/StreamScribe.Benchmarks -- --filter "*PipelineFraming*"
// NOTE: Pipe_Framing_Deserialize creates and fills its Pipe inside the
// measured method (a PipeReader can only be consumed once), so its numbers
// include pipe setup — comparable to Stream_Framing_Deserialize, which
// likewise creates its MemoryStream per call.
[MemoryDiagnoser]
public class PipelineFramingBenchmarks
{
    private readonly BenchPlayerScribe _player = new() { Health = 87, Name = "Nova", Scores = new[] { 1, 2, 3, 4 } };

    private byte[] _framed = Array.Empty<byte>();

    [GlobalSetup]
    public void Setup()
    {
        var payload = ScribeSerializer.Serialize(_player);
        _framed = new byte[4 + payload.Length];
        BinaryPrimitives.WriteUInt32LittleEndian(_framed, (uint)payload.Length);
        payload.CopyTo(_framed.AsSpan(4));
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
        var pipe = new Pipe();
        var span = pipe.Writer.GetSpan(_framed.Length);
        _framed.CopyTo(span);
        pipe.Writer.Advance(_framed.Length);
        pipe.Writer.Complete();
        return await ScribePipeFraming.ReadMessageAsync<BenchPlayerScribe>(pipe.Reader);
    }
}
