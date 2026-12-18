# Changelog

## 3.1.0

- Framing: configurable frame length prefix. A new `ScribeFramingOptions`
  (`LengthPrefix` = `U8`/`U16`/`U32`, plus `Endian` for the multi-byte widths)
  can be passed to the `ScribeFraming` and `ScribePipeFraming` write/read
  overloads that take one, so frames embed in byte-oriented transports whose
  length fields are 1 or 2 bytes. The default remains 4-byte little-endian:
  default frames are byte-identical to earlier releases (the `G4_Framing`
  golden vector is unchanged) and the model encoding inside a frame does not
  change. Writers throw `ScribeSerializationException` when a payload exceeds
  the selected prefix's maximum (255 / 65,535 bytes) instead of truncating.

## 3.0.0

- Span-first fast paths: `Serialize`, `SerializeTo`, `Deserialize(byte[])` and
  `Deserialize(ReadOnlyMemory<byte>)` now run over span/buffer contexts instead of
  list-backed stream contexts — primitives are written directly into buffer spans
  and decoded from the source memory with no input copy. `SerializeTo` stages
  through a pooled buffer, so the destination is still untouched when serialization
  fails. Custom converters are unchanged (`IWriteContext`/`IReadContext` are
  implemented by the new contexts) and the wire format is unchanged — golden
  vectors pass unmodified; 2.x data remains readable.
- Generated span entry points: generated types now expose `ScribeSerialize()`,
  `ScribeSerializeTo(IBufferWriter<byte>)`, `ScribeSerializeToSpan(Span<byte>)`,
  `ScribeDeserialize(...)`, `ScribeDeserializeMemory(...)` and
  `ScribeDeserializeSpan(...)` over the span contexts (previously generated
  code only accepted stream contexts). Length-prefixed UTF-8 strings encode
  directly into destination spans/write buffers, and memory-backed string
  reads decode zero-copy. Wire format unchanged.
- Span-first directional APIs: `ScribeSerializer.SerializeToSpan` /
  `TrySerializeToSpan` write a value into a caller-provided span in a single
  pass (no staging buffer), `GetSerializedSize` measures the exact encoded
  length with a counting pass, and `Deserialize(ReadOnlySpan<byte>)` joins the
  `byte[]`/`ReadOnlyMemory` overloads. Existing APIs are unchanged and benefit
  too: pooled span contexts encode/decode primitive collections in bulk span
  operations instead of per-element dispatch, and the reflection plans skip
  their boxed element lists for concrete primitive arrays/lists.
- `WriteVarUInt32` encodes into a single span write; the length-prefixed UTF-8
  string writers encode short payloads on the stack without a heap array.
- **Breaking:** dropped the `net8.0` target (end of life) and added `net11.0`. The
  library now targets `net9.0;net10.0;net11.0` (the tool multi-targets
  `net10.0;net11.0`). Consumers on `net8.0` stay on 2.5.x. The
  `System.IO.Pipelines` package reference is also removed: on `net9.0` and later
  it ships in the shared framework (the 8.0.0 package was pruned there, NU1510).

## 2.5.2

- Packaging fix, again: the 2.5.0 and first 2.5.1 `StreamScribe` packages were produced without the Roslyn source generator (`analyzers/dotnet/cs/StreamScribe.Generators.dll`). The analyzer file was added to the package from a `BeforeTargets="GenerateNuspec"` target, which pack did not collect in this flow; it is now declared at evaluation time, and packing fails loudly if the generator DLL is missing. No code or wire-format changes versus 2.5.0/2.5.1.

## 2.5.1

- Packaging fix: the 2.5.0 `StreamScribe` package was published without the Roslyn source generator (`analyzers/dotnet/cs/StreamScribe.Generators.dll`), so consumers silently fell back to the reflection backend with no generation or diagnostics. 2.5.1 packs the analyzer again, and packing the library now fails loudly if the generator DLL is missing instead of shipping without it. No code or wire-format changes versus 2.5.0 — serialized data is fully compatible.
- README: note that 3.0 performance work is underway; the wire format remains compatible.

## 2.5.0

- `ScribeLz4Converter`: built-in LZ4 block compression for `byte[]` members (`VarUInt32` original/compressed lengths + a raw LZ4 block), capped at the default `MaxArrayLength` like the Brotli converter. The block codec is implemented in-library, so no new package dependency; output interoperates with any standard LZ4 decoder.
- Tagged envelopes: reserved tags. The `ScribeTagged.Write`/`Read` overloads taking `reservedTags` refuse to write retired tags (before emitting any bytes) and reject a tag that is both known and reserved; reserved tags found in a message are skipped like unknown tags, so older peers keep working.

## 2.4.0

- Pipelines: `ScribePipeFraming.WriteMessageAsync` / `ReadMessageAsync` /
  `ReadMessagesAsync` over `PipeWriter`/`PipeReader` — byte-identical frames to
  `ScribeFraming` (4-byte little-endian length + payload), backpressure-aware
  writes, incremental reads that cannot deadlock past the pause threshold.
- `ScribeSerializer.SerializeTo<T>(value, IBufferWriter<byte>)` appends ordered
  wire bytes to any buffer writer (staged: writer untouched on failure).
- Tagged envelopes: `ScribeTagged.Write` / `ScribeTagged.Read` — opt-in,
  independently versioned `tag + length + payload` fields as a **distinct**
  wire contract. The ordered model encoding is unchanged (golden vectors pass
  unmodified); see `docs/WIRE-SPEC.md` §14.
- `ScribeDebug.BaselinesMatch(expected, actual)` compares two saved baselines
  (line order ignored; additions count as differences).
- New `StreamScribe.Tool` package: the `streamscribe` dotnet tool
  (`baseline compare`/`verify`, `inspect`, `schema json|ts`).
- New dependency: `System.IO.Pipelines` 8.0.0 (transitive).
- Richer `When` conditions: `Member == literal` / `Member != literal` over
  earlier bool, enum (member names allowed) or integral members, in plan,
  generator, analyzer (`SS1013`) and layout hash — bare-bool conditions encode
  identically to before.
- Faster reflection fallback: compiled expression-tree accessors for member
  get/set (struct-safe, reflection fallback on any failure); generated code now
  calls nested generated `ScribeWriteTo`/`ScribeReadFrom` directly when the
  nested type is generated in the same compilation. Pipeline framing
  benchmarks added (no perf claims until measured).
- Reference TypeScript decoder sample (`samples/CrossLanguage/TypeScript`)
  decoding the G1 golden vector; CI pack-check for the tool package.
- Includes the 2.3.1 named-converter field-options parity fix below.

## 2.3.1

- Pass declared field options to generated named converters, matching reflection. Regenerate and rebuild consumers that use option-aware named converters; their generated output may change to match the declared options.

## 2.3.0

### Protocol toolkit
- `ScribeProtocol.Fingerprint<T>()` / `EnsureCompatible<T>(remote)`: layout-hash
  connection handshake. Version skew throws the new `ScribeHandshakeException`
  (separate hierarchy — handshake failure means "different protocol", not "bad bytes").
- `ScribeBrotliConverter`: built-in `byte[]` compression (Brotli + `VarUInt32`
  length prefix), capped at `ScribeSerializerOptions.Default.MaxArrayLength`
  for both the compressed and decompressed sizes.
- `ScribeSchema.ToJsonSchema<T>()` / `ToTypeScript<T>()`: JSON Schema (draft
  2020-12) and TypeScript interfaces from a model plan — names, JSON types,
  required vs optional, nested `$defs` — for cross-language consumers.
- `ScribeFraming`: length-prefixed async message framing over `Stream`
  (`WriteMessageAsync` / `ReadMessageAsync` / `ReadMessagesAsync`), with frame
  lengths capped at `MaxArrayLength` on read.
- Unions: `[ScribeUnionCase(tag, typeof(Case))]` on an abstract `[ScribeSerializable]`
  root; `VarUInt32` tag + case payload, enforced identically in plan, reflection,
  generator (`SS1015`/`SS1016`) and layout hash. Unknown tags read as version-skew errors.
- Wire baselines: `ScribeDebug.DumpBaseline()` / `VerifyBaseline()` capture member
  orders and union case sets in a checked-in `ScribeBaseline.txt`, enforced in tests
  and at compile time by the new `SS1014` analyzer rule (removals, renumbers and
  new required members fail; added-optional members and new types pass).
- `ScribeDebug.Inspect<T>()`: annotated hex-dump of real payloads (byte offsets,
  member paths, decoded values, absent/truncated markers) for protocol debugging.
- Platform guides: `docs/UNITY.md` (IL2CPP trimming, `link.xml`, analyzer fallback)
  and `docs/GRPC.md` (custom marshallers, fingerprint metadata, streaming).
- Inline converters: `ScribeConverters.Register<T>(name, write, read)` lambdas
  referenced by `[ScribeConverter("name")]` (resolved at use time; classes stay
  for AOT/trim, the analyzer checks shapes only — see the README trade-off note).

## 2.2.0 (unreleased)

### Wire-format hardening
- Golden wire vectors (`tests/StreamScribe.Tests/WireVectors/*.bin`): frozen byte sequences asserted on both backends. Re-record intentionally with `SCRIBE_RECORD_VECTORS=1`.
- `ScribeDebug.LayoutHash<T>()`: stable FNV-1a wire-layout hash for protocol-change detection.
- `docs/WIRE-SPEC.md`: byte-level encoding contract both backends implement.
- Differential backend tests: random models compiled in-memory with the real generator; reflection bytes must equal generated bytes.
- Model fuzzer: random valid/invalid `Reflection.Emit` types round-tripped through reflection; invalid models must throw.

### Expressiveness
- `ScribeFieldAttribute.When`: conditional members gated on an earlier `bool` (`SS1013` in all three engines: plan, generator, analyzer). Absent members read as default.
- Deterministic member ordering for bit groups (name tie-break), so layouts and hashes are stable.

### Tooling & packaging
- "Make partial" code fix for `SS1010`.
- Head-to-head BenchmarkDotNet suite vs MemoryPack/protobuf-net.
- NuGet pack wires the generator under `analyzers/dotnet/cs`, verified by CI; new CI workflow (build, test, pack-verify, trimmed `TrimSmoke` publish+run).

## 2.1.0 (unreleased)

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
- Attribute-driven serialization (`StreamScribe.Serialization`): `[ScribeSerializable]` + `[ScribeField(Order, Endian, Format, LengthPrefix, FixedLength)]` over fields and properties, nested types, enums, collections, `ScribeSerializer` (streams and `byte[]`) plus `WriteObject`/`ReadObject` stream extensions.
- Bit fields: `[ScribeField(Order, BitOffset, BitWidth)]` groups packing into one 8/16/32/64-bit unit (signed two's complement, `bool`, enums), plus validated `StreamScribe.Stream.BitPack` utilities (`Get/SetBits`, signed variants, `Pack/UnpackUInt32/64`).
- Serializer expressiveness: `CountFrom` (count stored in another member), trailing `Optional` members (version tolerance), `PadAfter` reserved bytes, `TextEncoding` (`Ascii`/`Latin1`/`Utf16`), custom `IScribeConverter`s with built-in `ScribeCrc32Converter`, new `TimeSpan`/`DateTimeOffset`/`decimal` codecs, `ScribeDebug.DumpLayout`.
- Source generator + analyzer (`src/StreamScribe.Generators`, Roslyn 4.8, diagnostics `SS1001`-`SS1012`): emits trim-safe `ScribeWriteTo`/`ScribeReadFrom` for `partial` models via the shared `ScribeWire` backend (byte-identical to reflection, verified by `ScribeGeneratedTests` parity tests incl. seeded fuzz); everything else falls back to reflection.
- Safety limits: `ScribeSerializerOptions` (`MaxArrayLength`, `MaxDepth`) on all `Deserialize` overloads; hostile prefixes throw instead of over-allocating.
- New `Crc32C` (Castagnoli, hardware-accelerated) alongside unchanged `Crc32`; span helpers `ReadInto`/`ReadExactly`/`WriteSpan`.
- `[Obsolete]` on the legacy byte-reversing `Read/WriteString*Endian` methods (use the `U8/U16/U32` helpers).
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
