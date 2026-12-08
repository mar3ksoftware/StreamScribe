## StreamScribe v2 — Mutable and Immutable binary stream operations.

Targets `net8.0;net9.0;net10.0`. See [MIGRATION-v2.md](MIGRATION-v2.md) if you come from v1, and [CHANGELOG.md](CHANGELOG.md) for what changed.

#### Installation:

```sh
dotnet add package StreamScribe --version 2.0.0
```

#### Contents:
* `IImmutableStream` - Stream with predefined `context`, usually it's used for read-only operations.
* `IMutableStream` - Stream without predefined `context`, used for read and write operations.
* `IInteractivePointer` - Used internally to keep track of the current pointer position for either the `IImmutableStream` or `IMutableStream`.
* `MemoryPartitioner` - Zero-copy 'cut' of any `IEnumerable<byte>` / `ReadOnlyMemory<byte>` into separate chunks (+ `IAsyncEnumerable` streaming variant).
* `MemoryChunk` - A `readonly record struct` with `ReadOnlyMemory<byte> Data` (slice, no copy) and `Position`.
* `Endian` + `ScribeExtensions` - Endian-dispatch reads/writes, native-order helpers, 24/48-bit ints, varints (7-bit/LEB128/ZigZag), length-prefixed UTF-8 strings, Half/Guid/DateTime/Boolean, padding/alignment, `Slice`/`AsStream`/`Crc32`.

#### How to create streams:
To create `IImmutableStream` or `IMutableStream` we'll use the `IStreamBuilder` and it's implementation `StreamBuilder` (or the static `StreamBuilder.CreateMutable/CreateImmutable` shortcuts).

`IMutableStream` without initial `context`:
```csharp
using (var stream = StreamBuilder.GetInstance().BuildMutableStream())
{
    stream.WriteUInt8(0xFF);
}
```
or with `context`:
```csharp
IEnumerable<byte> context = new byte[1024];
using (var stream = StreamBuilder.GetInstance().WithContext(context).BuildMutableStream())
{
    stream.WriteUInt8(0xFF);
}
```

Same goes for `IImmutableStream`:
```csharp
using (var stream = StreamBuilder.GetInstance().BuildImmutableStream())
{
   var foo = stream.ReadUInt8();
}
```

With one exception, since `IImmutableStream` needs some kind of context to be provided.
`context` can be provided using `WithContext(IEnumerable<byte> context)`.
```csharp
IEnumerable<byte> context = new byte[1024];
using (var stream = StreamBuilder.GetInstance().WithContext(context).BuildImmutableStream())
{
    var foo = stream.ReadUInt8();
}
```

Endianness: every `BigEndian/LittleEndian` pair is kept, but new code should use the `Endian` parameter, which is required by mixed-endian protocols:
```csharp
stream.WriteInt32(value, Endian.Big);   // == WriteInt32BigEndian(value)
var v = stream.ReadInt32(Endian.Little); // == ReadInt32LittleEndian()
stream.WriteNative(value);               // host order
stream.WriteUInt24(rgb, Endian.Big);     // 24-bit fields
stream.WriteVarUInt32(len);              // LEB128 prefix
stream.WriteStringU32(text);             // endian-free length-prefixed UTF-8
```

`IStreamContext` now exposes `Length`, `Position` and `Remaining`, and short reads throw `EndOfStreamException` (with position info) instead of `IndexOutOfRangeException`. Every read has a `Try*` twin.

### Using `MemoryPartitioner`:

```csharp
using (var stream = StreamBuilder.GetInstance().BuildMutableStream())
{
    stream.WriteBytes((IEnumerable<byte>)context);
    var chunks = MemoryPartitioner.GenerateChunks(100, stream);
}
```

The above code will generate X number of chunks, each up to 100 entries long.
Chunks are zero-copy slices: `chunk.Data` is the source memory, `chunk.Position` its offset.

```csharp
await foreach (var chunk in MemoryPartitioner.GenerateChunksAsyncEnumerable(4096, asyncSource, ct))
{
    await socket.SendAsync(chunk.Data, ct);
}
```
