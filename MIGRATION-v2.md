# Migrating from StreamScribe v1 to v2

v2 keeps the overall shape of the library (streams, builder, extensions) but
fixes several long-standing bugs, drops `net6.0`, and adds attribute-driven
serialization. Most call sites compile unchanged; this guide covers the cases
that do not.

## Target framework

`net6.0` (end-of-life) is dropped. v2 targets `net8.0;net9.0;net10.0` — retarget
your projects and make sure a matching SDK is installed.

## Breaking API changes

- `MemoryChunk` is now constructed as `MemoryChunk(ReadOnlyMemory<byte> Data, int Position)`.
  It used to take `IEnumerable<byte>`; chunks are now guaranteed zero-copy slices.
- `IStreamContext` has three new members: `Length`, `Position` and `Remaining`.
  If you implement this interface yourself, add them. Consumers only gain
  capabilities (bounds checks, position info in exceptions).
- The `IReadContext` string length parameter was renamed `lenght` → `length`.
  Named-argument callers using the old typo must update; positional callers are
  unaffected.
- Exceptions no longer carry `[Serializable]` or serialization constructors
  (modern .NET guidance). Binary-formatter-based serialization of these
  exceptions is not supported anymore.

## Behavior fixes that may affect you

These change runtime behavior to the documented/correct one — review call sites
that depended on the old quirks:

- Short reads now throw `EndOfStreamException` with position info instead of
  `IndexOutOfRangeException`. Catch blocks on the old type need updating.
- `Stop` is now exclusive: last-byte read/fill/overwrite no longer throws or
  appends.
- `FillWith` now fills the last byte too (v1 skipped it).
- `WriteString*` methods are sized by **encoded byte count**, so multi-byte
  encodings no longer overflow.
- `StreamBuilder` context is consume-once: building a stream no longer leaks the
  context into the next build.
- `Clone()` no longer uses `stackalloc` for caller-controlled sizes; `Equals`
  no longer copies both streams (observable only in pathological cases).

## Obsolete string helpers

The old byte-reversing `Read/WriteString*Endian` methods are marked
`[Obsolete]`. Switch to the endian-free `U8/U16/U32` helpers:

```csharp
// v1 (obsolete in v2)
stream.WriteStringBigEndian(text);

// v2
stream.WriteStringU32(text);
```

New code should also prefer the `Endian` parameter over the legacy
`BigEndian`/`LittleEndian` method pairs, which are kept and tested equal:

```csharp
stream.WriteInt32(value, Endian.Big);
var v = stream.ReadInt32(Endian.Little);
```

## New in v2 (opt-in, nothing removed)

- Attribute-driven serialization (`StreamScribe.Serialization`): annotate models
  with `[ScribeSerializable]` / `[ScribeField]` and use `ScribeSerializer` or
  the `WriteObject` / `ReadObject` stream extensions. See the
  [README](README.md#attribute-driven-serialization) for the full guide.
- Source generator + analyzer (`SS1001`–`SS1012`): `partial` models get
  trim-safe `ScribeWriteTo` / `ScribeReadFrom` for free.
- `Endian` enum with `Read/Write*(Endian)` dispatch, `HostEndian`, `*Native`
  helpers; 24/48-bit ints; LEB128 / ZigZag / 7-bit varints; `Half`, `Guid`,
  UTC `DateTime`, `Boolean`; `Try*` read twins; `ReadBytesMemory`;
  `Skip`, `WritePadding`, `AlignRead`; `Slice`, `AsStream`, `Crc32`/`Crc32C`,
  `ToArraySafe`.
- `MemoryChunk.Data` is `ReadOnlyMemory<byte>`; new async chunk streaming via
  `MemoryPartitioner.GenerateChunksAsyncEnumerable`.
- `StreamBuilder.CreateMutable` / `CreateImmutable` static shortcuts.

## Checklist

1. Retarget to `net8.0` or later.
2. Fix any `MemoryChunk(...)` constructions and custom `IStreamContext`
   implementations.
3. Search for `lenght` (named argument) and `*String*Endian` (obsolete) call sites.
4. Review `catch (IndexOutOfRangeException)` around reads → `EndOfStreamException`.
5. `dotnet build -c Release`, then `dotnet test -c Release`.
