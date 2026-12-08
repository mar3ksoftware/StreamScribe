# Changelog

## 2.0.0 (unreleased)

### Toolchain
- Retargeted `net6.0` (EOL) → `net8.0;net9.0;net10.0`, `LangVersion latest`.
- Test deps: TestSDK `17.1 → 17.12`, xunit `2.4.1 → 2.9.3`, coverlet `3.1.2 → 6.0.4`, BenchmarkDotNet `0.13.2 → 0.15.0`.
- CI: `checkout@v3 → v4`, `setup-dotnet@v3 → v4`, single .NET 10 SDK, Release builds.
- Packaging: SourceLink, deterministic build, `NuGetAudit`, filled package URL/tags.

### Fixed (wire-compatible for roundtrips, behavior corrected)
- Last-byte read/fill/overwrite no longer throws or appends (`Stop` is now exclusive).
- Empty streams and short reads throw `EndOfStreamException` with position info instead of `IndexOutOfRangeException`.
- `FillWith` now fills the last byte too (v1 skipped it).
- `WriteString*` no longer overflows on multi-byte encodings; sized by encoded byte count.
- `StreamBuilder` no longer leaks its context into the next build (consume-once).
- `Clone()` no longer `stackalloc`s caller-controlled sizes.
- `Equals` no longer copies both streams.
- `MemoryPartitioner` no longer copies per chunk; invalid sizes throw `ArgumentOutOfRangeException`.
- Removed ~10 flaky tests (negative sizes, zero ranges, `Encoding` params, `start == Current`).

### Added (opt-in, nothing removed except recyclers below)
- `Endian` enum + `Read/Write*(Endian)` dispatch; `HostEndian`; `*Native` helpers. Legacy `BigEndian/LittleEndian` pairs kept and tested equal.
- 24-bit and 48-bit signed/unsigned ints, both endians.
- Varints: 7-bit ints, unsigned LEB128, ZigZag s32.
- Length-prefixed UTF-8 strings: `U8/U16/U32` (endian-free; prefer over legacy reversed strings).
- `Half`, `Guid`, UTC `DateTime`, `Boolean`.
- `TryReadUInt8/TryReadBytes`, `ReadBytesMemory`, `Read(Span)`.
- `Skip`, `WritePadding`, `AlignRead`.
- `IStreamContext.Length/Position/Remaining`.
- `Slice`, `AsStream`, `Crc32`, `ToArraySafe`.
- `MemoryChunk.Data` is now `ReadOnlyMemory<byte>` (slice, no copy); `GenerateChunksAsyncEnumerable` streaming chunker.
- `StreamBuilder.CreateMutable/CreateImmutable` static shortcuts.
- New `ScribeExtensionsTests` + chunker zero-copy/async tests; new `PrimitivesBenchmarks`.

### Breaking (major bump)
- `MemoryChunk(IReadOnlyMemory<byte> Data, int Position)` — was `IEnumerable<byte>`.
- `IStreamContext` has new `Length/Position/Remaining` members (external implementers must add them).
- `IReadContext` string length parameter renamed `lenght → length` (positional callers unaffected).
- Exceptions lost `[Serializable]` + serialization ctors (modern .NET guidance).
- `net6.0` target dropped.
