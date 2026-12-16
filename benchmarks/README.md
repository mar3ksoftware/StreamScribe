# StreamScribe benchmarks

BenchmarkDotNet suite. Always run in Release (BenchmarkDotNet requires it);
keep the machine plugged in and unloaded for stable numbers. The first run
per filter is slow — BenchmarkDotNet builds and launches its own temp
projects.

## Run

From the repo root:

```sh
# Head-to-head serialization: StreamScribe (reflection + generated) vs
# MemoryPack 1.22, MessagePack, and protobuf-net on equivalent payloads
# (ScoresCount 4 and 256).
dotnet run -c Release --project benchmarks/StreamScribe.Benchmarks -- --filter "*SerializationComparison*"

# Framing paths: plain serialize vs SerializeTo(IBufferWriter) vs
# Stream framing vs Pipelines framing, both directions.
dotnet run -c Release --project benchmarks/StreamScribe.Benchmarks -- --filter "*PipelineFraming*"

# Low-level stream primitives and MemoryPartitioner chunking.
dotnet run -c Release --project benchmarks/StreamScribe.Benchmarks -- --filter "*Primitives*"
dotnet run -c Release --project benchmarks/StreamScribe.Benchmarks -- --filter "*MemoryPartitioner*"
```

Append `--job short` for a quicker, less accurate pass (useful smoke check).

## Results

Console summary tables are printed at the end of each run; machine-readable
exports (markdown, CSV, json) land in
`benchmarks/StreamScribe.Benchmarks/BenchmarkDotNet.Artifacts/results/`.
The header of each result file records the OS, CPU and .NET runtime used —
quote those alongside any numbers you publish.
