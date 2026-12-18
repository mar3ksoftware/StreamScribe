# StreamScribe

StreamScribe is a .NET binary I/O toolkit: zero-copy streams with explicit endianness, plus an attribute-driven serializer that turns annotated classes and structs into compact binary protocols — with a Roslyn source generator for trim-safe, allocation-lean code paths.

> **Work in progress:** version 3.0 is currently under development, focused on performance improvements through span-first serialization paths. The wire format remains compatible — data serialized with 2.x can be read by 3.0 and vice versa.

Targets `net9.0;net10.0;net11.0`. If you come from v1, see [MIGRATION-v2.md](MIGRATION-v2.md); for release history, see [CHANGELOG.md](CHANGELOG.md).

## Contents

- [Installation](#installation)
- [Quick start](#quick-start)
- [Streams](#streams)
  - [Creating streams](#creating-streams)
  - [Endianness](#endianness)
- [Attribute-driven serialization](#attribute-driven-serialization)
  - [Declaring a model](#declaring-a-model)
  - [Supported member types](#supported-member-types)
  - [Member options](#member-options)
  - [Integer formats](#integer-formats)
  - [Length framing](#length-framing)
  - [Fixed-size members and padding](#fixed-size-members-and-padding)
  - [Bit fields](#bit-fields)
  - [Counts from another field](#counts-from-another-field)
  - [Conditional members with When](#conditional-members-with-when)
  - [Protocol versioning with Optional](#protocol-versioning-with-optional)
  - [String encodings](#string-encodings)
  - [Custom converters](#custom-converters)
  - [Inline converters with lambdas](#inline-converters-with-lambdas)
  - [Checksums with ScribeCrc32Converter](#checksums-with-scribecrc32converter)
  - [Serializing and deserializing](#serializing-and-deserializing)
  - [Pipelines and buffer writers](#pipelines-and-buffer-writers)
  - [Tagged envelopes (opt-in)](#tagged-envelopes-opt-in)
  - [Safety limits](#safety-limits)
  - [Source generator and analyzer](#source-generator-and-analyzer)
  - [Diagnostics reference](#diagnostics-reference)
  - [Inspecting the wire format](#inspecting-the-wire-format)
  - [Platform notes (Unity, gRPC)](#platform-notes-unity-grpc)
  - [Locking the wire format with a baseline](#locking-the-wire-format-with-a-baseline)
  - [Error handling](#error-handling)
- [MemoryPartitioner](#using-memorypartitioner)
- [Building and testing](#building-and-testing)
- [Project layout](#project-layout)
- [Benchmarks](#benchmarks)

## Installation

```sh
dotnet add package StreamScribe --version 3.0.0
```

## Quick start

```csharp
using StreamScribe.Serialization;

// 1. Annotate the model.
[ScribeSerializable]
public sealed partial class PlayerState
{
    [ScribeField(0)] public int Health { get; set; }
    [ScribeField(1)] public string Name { get; set; } = "";
}

// 2. Serialize — no streams in sight.
byte[] bytes = ScribeSerializer.Serialize(state);

// 3. Deserialize.
PlayerState copy = ScribeSerializer.Deserialize<PlayerState>(bytes);
```

Because the type is `partial`, the bundled Roslyn generator emits the serialization code at compile time (see [Source generator and analyzer](#source-generator-and-analyzer)). Non-partial types work identically through the reflection backend.

## Streams

The low-level layer: `IImmutableStream` (read-only over a predefined context), `IMutableStream` (read/write), and `IInteractivePointer` tracking the cursor. `MemoryChunk` is a zero-copy slice (`ReadOnlyMemory<byte> Data` + `Position`); `MemoryPartitioner` cuts sources into chunks.

### Creating streams

Use `IStreamBuilder` / `StreamBuilder`, or the static shortcuts:

```csharp
using (var stream = StreamBuilder.GetInstance().BuildMutableStream())
{
    stream.WriteUInt8(0xFF);
}
```

With an initial context:

```csharp
IEnumerable<byte> context = new byte[1024];
using (var stream = StreamBuilder.GetInstance().WithContext(context).BuildMutableStream())
{
    stream.WriteUInt8(0xFF);
}
```

Same for `IImmutableStream`, except a context is always required:

```csharp
IEnumerable<byte> context = new byte[1024];
using (var stream = StreamBuilder.GetInstance().WithContext(context).BuildImmutableStream())
{
    var foo = stream.ReadUInt8();
}
```

`IStreamContext` exposes `Length`, `Position` and `Remaining`. Short reads throw `EndOfStreamException` (with position info) instead of `IndexOutOfRangeException`, and every read has a `Try*` twin.

### Endianness

Every `BigEndian`/`LittleEndian` pair is kept, but new code should pass the `Endian` parameter — required for mixed-endian protocols:

```csharp
stream.WriteInt32(value, Endian.Big);    // == WriteInt32BigEndian(value)
var v = stream.ReadInt32(Endian.Little); // == ReadInt32LittleEndian()
stream.WriteNative(value);               // host byte order
stream.WriteUInt24(rgb, Endian.Big);     // 24-bit fields
stream.WriteVarUInt32(len);              // LEB128 prefix
stream.WriteStringU32(text);             // endian-free length-prefixed UTF-8
```

## Attribute-driven serialization

Mark a type with `[ScribeSerializable]` and its members with `[ScribeField(order)]`. Declaration order does not matter — only `Order` defines the wire layout. This makes the format explicit, reviewable, and stable across refactors.

### Declaring a model

```csharp
using StreamScribe.Serialization;

[ScribeSerializable(DefaultEndian = Endian.Big)]
public sealed partial class TelemetryPacket
{
    [ScribeField(0)] public uint DeviceId { get; set; }

    [ScribeField(1, Format = ScribeFormat.VarUInt32)]
    public uint SequenceNumber { get; set; }

    [ScribeField(2, LengthPrefix = ScribeLengthPrefix.U16)]
    public string Label { get; set; } = "";

    [ScribeField(3)] public GpsCoordinate Location { get; set; } = new();

    [ScribeField(4, Endian = Endian.Little)] // per-member override
    public float BatteryVoltage { get; set; }
}

[ScribeSerializable]
public struct GpsCoordinate
{
    [ScribeField(0)] public double Latitude { get; set; }
    [ScribeField(1)] public double Longitude { get; set; }
}
```

Rules:

- `[ScribeSerializable]` applies to classes and structs. The type needs a parameterless constructor (it may be private); structs always qualify.
- Only members explicitly marked with `[ScribeField]` participate; everything else is ignored. Members without the attribute are skipped silently, unless they carry `[ScribeIgnore]` together with `[ScribeField]` (an error, `SS1003`).
- Fields and properties are equally supported, including non-public ones: properties need both a getter and a setter (either may be private); fields must not be read-only. Static members, indexers and init-only properties fail validation.
- `Order` must be unique within the type hierarchy and `>= 0`, written either as `[ScribeField(0)]` or `[ScribeField(Order = 0)]`. The default `-1` ("not set") fails validation.
- Inherited `[ScribeField]` members are supported by the reflection backend; the source generator reports `SS1011` and the type transparently falls back to reflection (identical bytes).
- Nested member types must also carry `[ScribeSerializable]` and must be non-null when serializing.

### Supported member types

| Category | Types | Wire encoding |
|---|---|---|
| Integers | `byte`, `sbyte`, `short`, `ushort`, `int`, `uint`, `long`, `ulong` | Natural fixed width by default; see [Integer formats](#integer-formats) |
| Other primitives | `float`, `double`, `Half`, `bool`, `char`, `Guid` | Fixed width (`bool` 1 byte, `char` UTF-16 code unit) |
| Time & money | `DateTime` (UTC milliseconds), `TimeSpan` (ticks), `DateTimeOffset`, `decimal` | Fixed width |
| Enums | Any enum | As its underlying integral type |
| Text | `string` | UTF-8 by default (`null` encodes as empty); see [String encodings](#string-encodings) |
| Blobs | `byte[]` | Raw bytes with length framing |
| Collections | `T[]`, `List<T>` (single-dimensional) | Element count prefix + elements; elements may be primitives, enums, `string`, or nested models (no jagged/nested collections, no nullable elements) |
| Nested | Any `[ScribeSerializable]` type | Inline, in field order |

Not supported: multi-dimensional arrays, dictionaries, nullable value types, and `object`. These fail validation with `ScribeSerializationException` at runtime (and `SS1006`/`SS1012` at compile time for generated types).

### Member options

All options live on `[ScribeField]` and are compile-time constants:

| Option | Applies to | Default | Meaning |
|---|---|---|---|
| `Order` | all | `-1` (required) | Wire position; ascending order defines the layout |
| `Endian` | multi-byte members | class `DefaultEndian` (`Little`) | `Endian.Little` / `Endian.Big`; also selects U16/U32 prefix order and UTF-16 byte order |
| `Format` | integrals + enums | `Default` | 24/48-bit packing or varints; see below |
| `LengthPrefix` | `string`, `byte[]`, collections | class `DefaultLengthPrefix` (`Default` → `VarUInt32`) | How the length/count is framed; see below |
| `FixedLength` | `string`, `byte[]`, collections | `0` (prefixed mode) | Exact byte count (`string`/`byte[]`) or exact element count (collections); no prefix is written |
| `BitOffset` / `BitWidth` | bit-capable types | `0` (whole member) | Packs the member into a shared bit unit; see below |
| `CountFrom` | `string`, `byte[]`, collections | `null` | Takes the count from an earlier integral member instead of a prefix |
| `When` | whole members | `null` | Present only when the condition over the named earlier bool/enum/integral member holds (`"Flag"`, `"Mode == Fast"`, `"Count != 0"`) |
| `Optional` | whole members | `false` | Trailing members may be absent; see versioning |
| `PadAfter` | whole members | `0` | Reserved zero bytes written after the member, skipped on read |
| `TextEncoding` | `string` (+ `string` elements) | `Utf8` | `Utf8`, `Ascii`, `Latin1`, `Utf16` |

Class-level defaults come from `[ScribeSerializable(DefaultEndian = ..., DefaultLengthPrefix = ...)]`.

### Integer formats

`Format` overrides the natural fixed-width encoding of integral and enum members:

| Format | Valid for | Encoding |
|---|---|---|
| `Default` | all | Native width (`int` → 32 bit, `long` → 64 bit, …) |
| `UInt24` | `int`, `uint`, enums on them | 24-bit unsigned |
| `Int24` | `int`, enums on it | 24-bit signed (two's complement) |
| `UInt48` | `int`, `uint`, `long`, `ulong`, enums | 48-bit unsigned |
| `Int48` | `int`, `long`, enums | 48-bit signed (two's complement) |
| `VarUInt32` | `uint`, non-negative `int`, enums | Unsigned LEB128, compact for small values |
| `VarInt32` | `int`, enums | ZigZag + LEB128, compact for small magnitudes |
| `SevenBit` | `int`, enums | 7-bit encoded integer (`BinaryWriter`-compatible) |

Out-of-range values and mismatched member types fail validation. Any other member type with a non-default `Format` is rejected.

### Length framing

`LengthPrefix` controls how `string`, `byte[]` and collection lengths appear on the wire. For collections the prefix stores the **element count**; `string` elements inside a collection reuse the member's prefix for their own lengths.

| Prefix | Framing |
|---|---|
| `Default` | Class default, ultimately `VarUInt32` |
| `VarUInt32` | LEB128 count — compact for small lengths; the effective default |
| `U8` | 1-byte count, max 255 |
| `U16` / `U32` | 2-/4-byte count in the member's endianness |
| `None` | No prefix. Requires `FixedLength` for `string`/`byte[]`; for collections only with a fixed element count of fixed-size elements (or self-delimiting nested elements) |

Variable-size members need real framing: `None` without `FixedLength` (and without `CountFrom`) fails validation.

### Fixed-size members and padding

`FixedLength` switches a member to exact-size mode with no length prefix:

```csharp
[ScribeSerializable]
public sealed partial class FixedRecord
{
    [ScribeField(0, FixedLength = 8)] public string Ticker { get; set; } = ""; // 8 bytes, zero-padded/truncated
    [ScribeField(1, FixedLength = 4)] public byte[] Tag { get; set; } = new byte[4];
    [ScribeField(2, FixedLength = 3)] public int[] Vec3 { get; set; } = new int[3]; // exactly 3 elements
    [ScribeField(3, PadAfter = 2)] public ushort Flags { get; set; } // 2 reserved zero bytes follow
}
```

Short `string`/`byte[]` payloads are zero-padded, long ones truncated. Collection payloads must contain exactly `FixedLength` elements on write.

### Bit fields

Give several members the same `Order` and carve them with `BitWidth`/`BitOffset` (bit 0 = least significant). They pack into one 8/16/32/64-bit storage unit — the smallest unit covering all fields:

```csharp
[ScribeSerializable]
public sealed partial class PacketHeader
{
    [ScribeField(0, BitWidth = 2)] public uint Kind { get; set; }                   // bits 0-1
    [ScribeField(0, BitOffset = 2, BitWidth = 3)] public uint Flags { get; set; }   // bits 2-4
    [ScribeField(0, BitOffset = 5, BitWidth = 27)] public uint Length { get; set; }  // bits 5-31
}
```

- Supported: `byte`/`sbyte`/`short`/`ushort`/`int`/`uint`/`long`/`ulong`, `bool` (exactly 1 bit), and enums. Signed types use two's complement; a field wider than its type is rejected.
- Gaps are reserved bits: written zero, ignored when reading.
- All fields in one unit must share the same endianness; overlapping fields fail validation; bit fields accept no other options (`Format`, `LengthPrefix`, `FixedLength`, `CountFrom`, `Optional`, `PadAfter`, `TextEncoding` are rejected).
- For manual packing outside the serializer, `StreamScribe.Stream.BitPack` offers validated `GetBits`/`SetBits` (unsigned and signed, 8–64 bit) plus `PackUInt32/64` / `UnpackUInt32/64`.

### Counts from another field

`CountFrom` reads the element/byte count from an earlier integral member instead of a prefix — the standard shape for protocol frames with an explicit length header. On write, the payload must match the count source:

```csharp
[ScribeSerializable]
public sealed partial class Frame
{
    [ScribeField(0)] public uint Length { get; set; }

    [ScribeField(1, CountFrom = nameof(Length))]
    public byte[] Payload { get; set; } = [];

    [ScribeField(2)] public uint Trailer { get; set; }
}
```

For `string` members the count is the **encoded byte count**; for collections it is the **element count**. The source must have a lower `Order` and be an integral (or enum) member.

### Conditional members with When

`When` gates a member on an earlier member: when the condition is not satisfied the member occupies zero bytes, and on read it keeps its default value. The condition is `Member`, `Member == literal` or `Member != literal` over a `bool`, enum or integral member — a bare name means `true` for `bool` and non-zero otherwise; enum literals may be member names:

```csharp
[ScribeSerializable]
public sealed partial class TelemetryOrDebug
{
    [ScribeField(0)] public bool HasDebug { get; set; }

    [ScribeField(1, When = nameof(HasDebug))] public string DebugLog { get; set; } = "";

    [ScribeField(2)] public uint Checksum { get; set; }
}
```

Rules: the condition member has a strictly lower `Order`, is bool/enum/integral and unconditional; conditions chain (a condition member may itself be conditional); a conditional member is a whole, non-optional member and cannot serve as a `CountFrom` source (its own `CountFrom` source must be unconditional). Bit-field condition members are allowed — only bit-field *dependents* are rejected.

### Protocol versioning with Optional

Trailing `Optional` members may be absent at the end of the stream — they keep their defaults when input runs out. New readers parse old data, and old readers simply stop before trailing bytes they do not know:

```csharp
// v2 of the protocol: v1 readers stop after Name; v2 readers get Level = 0 for old data.
[ScribeSerializable]
public sealed partial class PlayerProfile
{
    [ScribeField(0)] public string Name { get; set; } = "";
    [ScribeField(1, Optional = true)] public int Level { get; set; }
}
```

Rules: once one member is optional, every later member must be optional too; bit fields cannot be optional.

### Polymorphism with unions

An `abstract` `[ScribeSerializable]` root plus `[ScribeUnionCase(tag, typeof(Case))]` attributes gives you a self-describing discriminated union — a `VarUInt32` tag first, then the case payload. Always serialize through the root type; unknown tags on read throw a version-skew error instead of misreading:

```csharp
[ScribeSerializable]
[ScribeUnionCase(1, typeof(Circle))]
[ScribeUnionCase(2, typeof(Rect))]
public abstract partial class Shape { }

[ScribeSerializable]
public sealed partial class Circle : Shape
{
    [ScribeField(0)] public int Radius { get; set; }
}
```

Rules: the root carries no `[ScribeField]` members of its own; tags are unique; every case is a concrete type deriving from the root (union-in-union is rejected). Cases may themselves contain any member kind, including nested unions' siblings — nested models of a union type work too, since the tag travels with the payload.

### Protocol handshake with ScribeProtocol

`ScribeProtocol` turns the layout hash into a connection handshake: the dialing peer sends `ScribeProtocol.Fingerprint<T>()` first, and the listener calls `ScribeProtocol.EnsureCompatible<T>(remote)`. Matching versions connect; anything else throws `ScribeHandshakeException` carrying both fingerprints — a version-skew failure you can log and act on, instead of silently misreading packets:

```csharp
// Listener side, once per connection:
ScribeProtocol.EnsureCompatible<PlayerState>(peer.Hello.Fingerprint);
```

A handshake failure means "different protocol version", not "bad bytes" — so it is a separate exception hierarchy from `ScribeSerializationException`, which still means the data itself was invalid.

### String encodings

`TextEncoding` selects the `string` encoding; lengths are always **encoded byte counts**:

| Value | Encoding |
|---|---|
| `Utf8` (default) | UTF-8 — variable, portable |
| `Ascii` | 7-bit ASCII; characters outside 0–127 become `'?'` |
| `Latin1` | ISO-8859-1, one byte per character |
| `Utf16` | UTF-16 code units, byte-swapped for big-endian members |

`Endian` also selects the U16/U32 length-prefix byte order. Fixed-size strings are byte-exact and zero-padded.

### Custom converters

A converter owns a member's bytes completely. Implement `ScribeConverter<T>` (or `IScribeConverter` directly) and attach it with `[ScribeConverter]`:

```csharp
public sealed class UnixSecondsConverter : ScribeConverter<DateTime>
{
    protected override void WriteTyped(IWriteContext s, DateTime value, ScribeFieldAttribute f, Endian e)
        => s.WriteInt64((long)(value - DateTime.UnixEpoch).TotalSeconds, e);

    protected override DateTime ReadTyped(IReadContext s, ScribeFieldAttribute f, Endian e)
        => DateTime.UnixEpoch.AddSeconds(s.ReadInt64(e));
}

[ScribeSerializable]
public sealed partial class Event
{
    [ScribeField(0)]
    [ScribeConverter(typeof(UnixSecondsConverter))]
    public DateTime At { get; set; }
}
```

Framing options (`Format`, `LengthPrefix`, `FixedLength`, `BitWidth`, `CountFrom`) are rejected for converted members; `Endian`, `Optional` and `PadAfter` keep working and are passed in for the converter to honor.

### Inline converters with lambdas

Attribute arguments cannot carry lambdas, so the lambda form is registered in code and referenced by name — the same split as Entity Framework's `ValueConverter` configuration API:

```csharp
ScribeConverters.Register<DateTime>("unix-seconds",
    (s, value, f, e) => s.WriteInt64((long)(value - DateTime.UnixEpoch).TotalSeconds, e),
    (s, f, e) => DateTime.UnixEpoch.AddSeconds(s.ReadInt64(e)));

[ScribeSerializable]
public sealed partial class Event
{
    [ScribeField(0)]
    [ScribeConverter("unix-seconds")]
    public DateTime At { get; set; }
}
```

Names are case-sensitive and process-wide — register once at startup, before the first serialize/deserialize call (the plan stores the name; the lambdas resolve at use time, so registration order relative to model use does not matter). Unknown names and member-type mismatches throw `ScribeSerializationException` from both backends. Prefer converter classes for trimming and NativeAOT: registry lambdas compile to delegates the trimmer cannot see through. The analyzer cannot validate registry names (they are runtime data, so there is no dedicated diagnostic) — it only checks the same option restrictions as for class converters.

### Checksums with ScribeCrc32Converter

The built-in `ScribeCrc32Converter` appends an IEEE CRC32 trailer covering every byte written before it. Attach it to a `uint` member placed after the protected data — the member value is ignored on write, and a mismatch throws on read:

```csharp
[ScribeSerializable]
public sealed partial class SignedFrame
{
    [ScribeField(0)] public uint Length { get; set; }

    [ScribeField(1, CountFrom = nameof(Length))]
    public byte[] Data { get; set; } = [];

    [ScribeField(2)]
    [ScribeConverter(typeof(ScribeCrc32Converter))]
    public uint Checksum { get; set; } // value ignored; computed on write, verified on read
}
```

### Compressing payloads with ScribeBrotliConverter

The built-in `ScribeBrotliConverter` stores a `byte[]` member Brotli-compressed behind a `VarUInt32` compressed-length prefix. Use it for bulky, compressible data (snapshots, logs, batched events) — not for small or already-compressed payloads:

```csharp
[ScribeField(1)]
[ScribeConverter(typeof(ScribeBrotliConverter))]
public byte[] Snapshot { get; set; } = [];
```

Both the compressed length and the decompressed output are capped at `ScribeSerializerOptions.Default.MaxArrayLength`, so hostile inputs throw instead of exhausting memory. Note this is the process-wide default, not per-call options — converters never see the call's options instance.

For fast decompression, `ScribeLz4Converter` stores the same kind of member as a raw LZ4 block behind `VarUInt32` original-length and compressed-length prefixes (`[ScribeConverter(typeof(ScribeLz4Converter))]`). Prefer Brotli when size dominates; prefer LZ4 when decode speed matters more. The codec is implemented in-library (no extra dependency) and its output is a standard LZ4 block; the same `MaxArrayLength` caps apply to both declared lengths.

### Serializing and deserializing

```csharp
// Whole-buffer API — no streams in sight.
byte[] bytes = ScribeSerializer.Serialize(state);
var copy = ScribeSerializer.Deserialize<PlayerState>(bytes);

// ...or straight through a stream (IWriteContext / IReadContext).
stream.WriteObject(state);
var read = stream.ReadObject<PlayerState>();

// ReadOnlyMemory and per-call options are supported too.
var m = ScribeSerializer.Deserialize<PlayerState>(memory, options);
```

`ScribeSerializer` caches validated per-type plans (`ClearCache()` drops them, e.g. in tests). Model problems throw `ScribeSerializationException`; truncated input still throws `EndOfStreamException`.

### Framing a message stream

`ScribeFraming` sends whole models over any `Stream` (sockets, pipes, files) as 4-byte-little-endian-length + payload frames, and reads them back one by one or as an async sequence. Frame lengths are capped at `MaxArrayLength` on read:

```csharp
await ScribeFraming.WriteMessageAsync(socketStream, packet, ct);

await foreach (var incoming in ScribeFraming.ReadMessagesAsync<TelemetryPacket>(socketStream, cancellationToken: ct))
{
    Handle(incoming);
}
```

### Pipelines and buffer writers

`ScribePipeFraming` speaks the identical frames (4-byte little-endian length + payload) over `System.IO.Pipelines`, so pipe and stream peers share one protocol. Writing flushes and honors backpressure without completing the writer; reading uses incremental reads, so frames larger than the pipe pause threshold cannot deadlock:

```csharp
using System.IO.Pipelines;

var pipe = new Pipe();
await ScribePipeFraming.WriteMessageAsync(pipe.Writer, packet, ct);

var one = await ScribePipeFraming.ReadMessageAsync<TelemetryPacket>(pipe.Reader, cancellationToken: ct);
await foreach (var incoming in ScribePipeFraming.ReadMessagesAsync<TelemetryPacket>(pipe.Reader, cancellationToken: ct))
{
    Handle(incoming);
}
```

`ScribeSerializer.SerializeTo(value, destination)` appends the usual ordered bytes to any `IBufferWriter<byte>` (e.g. an `ArrayBufferWriter<byte>` or a `PipeWriter`). Serialization is staged first, so a failing model leaves the writer untouched; this is not a zero-copy path.

### Tagged envelopes (opt-in)

`ScribeTagged` is a separate, opt-in wire contract for independently versioned fields — it is **not** a retrofit into ordered models, whose bytes are unchanged. Each field is `tag (UInt32 LE) + length (UInt32 LE) + payload`, written in strictly increasing tag order (tag 0 is reserved); payloads are usually `ScribeSerializer.Serialize(...)` of a per-field model:

```csharp
var fields = new Dictionary<uint, ReadOnlyMemory<byte>>
{
    [1] = ScribeSerializer.Serialize(header),   // byte[] converts implicitly
    [2] = ScribeSerializer.Serialize(payload),
};
var sink = new ArrayBufferWriter<byte>();
ScribeTagged.Write(sink, fields);

// Read only the tags you know; unknown entries are skipped after validation.
var known = ScribeTagged.Read(sink.WrittenMemory, new HashSet<uint> { 1, 2 });
var headerCopy = ScribeSerializer.Deserialize<Header>(known[1]);
```

Readers get borrowed slices for the requested tags only, must check required tags themselves, and get `FormatException` for out-of-order tags and `EndOfStreamException` for truncated entries. Byte-level details: `docs/WIRE-SPEC.md` §14.

Tags retired from earlier protocol versions can be declared **reserved**: the `reservedTags` overloads of `ScribeTagged.Write`/`Read` refuse to write them (tag reuse becomes an `ArgumentException` before any bytes are emitted) and reject a tag that is both known and reserved. Reserved tags found in a message are skipped like unknown ones, so peers still running the older version keep working.

### Safety limits

Deserialization is bounded by `ScribeSerializerOptions`:

```csharp
var options = new ScribeSerializerOptions
{
    MaxArrayLength = 1_000_000, // max items/bytes per length-prefixed or fixed-size read
    MaxDepth = 64,              // max nesting depth (nested types, collection elements)
};
var value = ScribeSerializer.Deserialize<Frame>(bytes, options);
```

Mutate `ScribeSerializerOptions.Default` to change process-wide behavior, or pass an instance per call. Hostile length prefixes and runaway nesting throw `ScribeSerializationException` instead of over-allocating.

### Source generator and analyzer

The `StreamScribe.Generators` Roslyn component ships with the library (referenced as an analyzer — no runtime dependency). For every `partial` `[ScribeSerializable]` type with a clean model it emits `ScribeWriteTo`/`ScribeReadFrom` methods on top of the shared `ScribeWire` backend: byte-identical to `ScribeSerializer`, but with no runtime reflection, so trimming and NativeAOT keep working:

```csharp
[ScribeSerializable]
public sealed partial class PlayerState // <-- must be partial
{
    [ScribeField(0)] public int Health { get; set; }
}

byte[] bytes;
using (var stream = StreamBuilder.CreateMutable())
{
    state.ScribeWriteTo(stream);
    bytes = stream.ToArraySafe();
}
using (var read = StreamBuilder.CreateImmutable(bytes))
{
    var copy = PlayerState.ScribeReadFrom(read);
}
```

Anything the generator cannot emit silently keeps using the reflection `ScribeSerializer` — the wire format is identical either way. Fallback cases: non-partial types (and non-partial containing types), members inherited from a base type, generic types, and unsupported member shapes. For `SS1010` the IDE offers a "Make partial" code fix.

### Diagnostics reference

The analyzer reports model problems at compile time:

| ID | Severity | Meaning |
|---|---|---|
| `SS1001` | Error | Duplicate `[ScribeField]` Order values in one type |
| `SS1002` | Error | An `Order` mixes bit fields with whole members — keep only bit fields at one `Order` |
| `SS1003` | Error | A member has both `[ScribeField]` and `[ScribeIgnore]` — remove one |
| `SS1004` | Error | A required member follows an optional one — optional members must be trailing |
| `SS1005` | Error | A nested member type is missing `[ScribeSerializable]` |
| `SS1006` | Error | Unsupported serialization model (member type, shape, or option combination) |
| `SS1007` | Error | Invalid `CountFrom` (unknown source, wrong position, non-integral source, …) |
| `SS1008` | Error | Invalid bit field (width, offset, overlap, endianness, type, …) |
| `SS1009` | Warning | `[ScribeField]` on a member whose type is not `[ScribeSerializable]` — the member is ignored |
| `SS1010` | Info | The type cannot use source generation and falls back to reflection — make it (and its containers) `partial` |
| `SS1011` | Info | `[ScribeField]` members are inherited from a base type — the type uses the reflection serializer |
| `SS1012` | Error | Invalid serializable member (static, indexer, init-only, read-only field, …) |
| `SS1013` | Error | Invalid condition (`When` target missing, not bool/enum/integral, bad literal, not earlier, or illegal combination) |
| `SS1014` | Error | Wire baseline drift vs the checked-in `ScribeBaseline.txt` (removed/renumbered member, new required member, changed union cases) |
| `SS1015` | Error | Invalid union case (duplicate/negative tag, non-concrete or foreign case, case-in-union, …) |
| `SS1016` | Error | Union root declares `[ScribeField]` members — data lives on the case types |

Model errors also surface at runtime as `ScribeSerializationException` when the reflection path validates the plan.

### Inspecting the wire format

`ScribeDebug.DumpLayout<T>()` prints the resolved member layout when debugging a protocol:

```csharp
Console.WriteLine(ScribeDebug.DumpLayout<TelemetryPacket>());
```

`ScribeDebug.LayoutHash<T>()` returns a stable 16-hex-character hash of everything that affects wire bytes — record it in a test and treat any change as a protocol break. The byte-level contract lives in `docs/WIRE-SPEC.md`.

`ScribeDebug.Inspect<T>(bytes)` decodes a real payload and renders an annotated hex-dump — one line per member with byte offsets, dotted paths, decoded values and raw hex — for debugging captures from sockets, files or other platforms:

```csharp
Console.WriteLine(ScribeDebug.Inspect<TelemetryPacket>(captured));
```

```text
0000..0004  TelemetryPacket.Id : Int32 (Little) = 42  | 2a000000
0004..0007  TelemetryPacket.Name : string (Utf8, prefix VarUInt32) = "hi"  | 026869
...
----..----  TelemetryPacket.Maybe : <absent: end of input>
```

Absent `Optional`/`When` members show as `<absent: ...>` markers and truncated input ends with a `<truncated: ...>` marker instead of throwing. Anything fundamentally undecodable (unknown union tag, exceeded limits) still throws like the serializer.

### Platform notes (Unity, gRPC)

- [Unity](docs/UNITY.md) — plain-C# model assembly, IL2CPP `link.xml`, generated-vs-reflection backend notes, framing and handshake over game sockets.
- [gRPC](docs/GRPC.md) — Scribe bytes in a `bytes` field or a custom `Marshallers.Create` marshaller, fingerprint metadata for version skew, streaming snapshots.

### Locking the wire format with a baseline

`LayoutHash` tells you *that* something changed; a baseline tells you *what*. Dump the wire-relevant shape of your protocol entry points with `ScribeDebug.DumpBaseline()`, check the output into source control (e.g. `ScribeBaseline.txt`), and assert it in a test with `ScribeDebug.VerifyBaseline()`:

```csharp
// One-time: File.WriteAllText("ScribeBaseline.txt", ScribeDebug.DumpBaseline(typeof(PlayerState)));

[Fact]
public void Wire_Baseline_Holds()
{
    ScribeDebug.VerifyBaseline(File.ReadAllText("ScribeBaseline.txt"), typeof(PlayerState));
}
```

The evolution policy is strict on purpose: removing a type or member, renumbering an order, changing a union case set, or adding a *required* member fails; adding an *optional* member or a brand-new type passes. Regenerate the file only for intentional protocol changes and review the diff.

To catch drift even earlier, the analyzer reports `SS1014` at compile time when the models disagree with the checked-in file. Opt in by adding the baseline as an analyzer additional file in your project:

```xml
<ItemGroup>
  <AdditionalFiles Include="ScribeBaseline.txt" />
</ItemGroup>
```

Without that file the rule stays silent; with it, a removed member, a renumbered order, a new required member, or a changed case set is a build error pointing at the model.

Two saved baselines can also be compared directly with `ScribeDebug.BaselinesMatch(expected, actual)` — line order and comments are ignored, but additions count as differences (saved baselines do not record optionality). That is exactly what the command-line tool's `baseline compare` wraps.

### Exporting schemas (JSON Schema / TypeScript)

`ScribeSchema` exports a model's JSON shape for cross-language consumers — the property names and JSON types, not the byte layout (`Optional`/`When` members become non-required / `?`):

```csharp
string jsonSchema = ScribeSchema.ToJsonSchema<TelemetryPacket>(); // draft 2020-12
string ts = ScribeSchema.ToTypeScript<TelemetryPacket>();         // export interface ...
```

### Error handling

| Situation | Exception |
|---|---|
| Invalid model (bad orders, unsupported types, bad options, …) | `ScribeSerializationException` |
| Truncated input | `EndOfStreamException` (with position info) |
| Count/prefix exceeding `ScribeSerializerOptions` limits | `ScribeSerializationException` |
| `CountFrom` mismatch on write, CRC mismatch on read | `ScribeSerializationException` |
| Absent conditional read as default (`null` for nested) | by design, no exception |
| `null` nested member on write | `ScribeSerializationException` |

## Command-line tool

The `StreamScribe.Tool` package installs the `streamscribe` dotnet tool for protocol work without writing glue code:

```sh
dotnet tool install --global StreamScribe.Tool --version 3.0.0
```

| Command | Behavior |
|---|---|
| `streamscribe baseline compare OLD NEW` | Exit 0 when two saved baselines match, 1 when they differ (text files only — no assembly loading) |
| `streamscribe baseline verify BASELINE DLL TYPE [TYPE ...]` | `VerifyBaseline` against types loaded from your assembly |
| `streamscribe inspect DLL TYPE CAPTURE` | Annotated hex-dump (`ScribeDebug.Inspect`) of a capture file |
| `streamscribe schema json DLL TYPE` / `schema ts DLL TYPE` | JSON Schema / TypeScript for the model |

Type names are full type names (nested types use `+`, as in `Type.FullName`). Assembly-loading commands resolve dependencies from the target assembly's folder. Wrong arguments print usage to stderr and exit 2; load/parse failures print the error and exit 1.

## Using `MemoryPartitioner`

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

## Building and testing

```sh
dotnet build -c Release
dotnet test -c Release
```

The xUnit suite covers the stream primitives, the reflection serializer, generated/reflection parity, bit packing, and seeded fuzz round-trips. On top of that:

- **Golden wire vectors** (`tests/StreamScribe.Tests/WireVectors/*.bin`): frozen byte sequences every backend must reproduce. If you intentionally change the wire format, re-record with `SCRIBE_RECORD_VECTORS=1 dotnet test -c Release` and review the `git diff` of the `.bin` files.
- **Differential backend tests**: compile random models in-memory with the real `ScribeGenerator` and require reflection bytes == generated bytes. Invalid models must fail on both sides (no generated code + `ScribeSerializationException`).
- **Model fuzzer**: builds random valid/invalid types at runtime with `Reflection.Emit` and round-trips them through the reflection backend.
- **Benchmarks** (BenchmarkDotNet, incl. MemoryPack/MessagePack/protobuf-net comparisons): `dotnet run -c Release --project benchmarks/StreamScribe.Benchmarks -- --filter "*SerializationComparison*"`. Pipeline/buffer-writer framing paths: `--filter "*PipelineFraming*"`. Results so far: [Benchmarks](#benchmarks); how to run the suite: [`benchmarks/README.md`](benchmarks/README.md).
- **CI** (`.github/workflows/dotnet.yml`): build, test, `dotnet pack` with an analyzer-payload check (`analyzers/dotnet/cs/` inside the nupkg), a trimmed publish + run of `samples/TrimSmoke` (generated-path only), a NativeAOT publish of the same sample, and a tool smoke run (`baseline compare` exit codes 0/1).
- **Compatibility sample** (`samples/Compat230`, not in the solution): decodes the frozen G1 golden bytes through the published StreamScribe 2.3.0 NuGet package and re-encodes them — swap in a project reference to compare against a local build. The golden vectors above prove the same stability in-suite.

## Project layout

- `src/StreamScribe` — the library: `Stream/` (streams, builder, extensions, `BitPack`), `Serialization/` (attributes, `ScribeSerializer`, `ScribeWire` backend, converters, debug helpers).
- `src/StreamScribe.Generators` — the Roslyn component: `ScribeGenerator` (emits `ScribeWriteTo`/`ScribeReadFrom`), `ScribeAnalyzer` (`SS1001`–`SS1016`), the `SS1010` "Make partial" code fix, shared `ScribeModel`.
- `tests/StreamScribe.Tests` — xUnit suite, including golden vectors, differential tests and the model fuzzer.
- `benchmarks/StreamScribe.Benchmarks` — BenchmarkDotNet harnesses.
- `samples/TrimSmoke` — trimmed-publish smoke sample for the generated path.
- `samples/Compat230` — published-2.3.0 golden-bytes compatibility check (see its README).
- `samples/CrossLanguage/TypeScript` — reference wire-format decoder that decodes the G1 golden vector.
- `tools/StreamScribe.Tool` — the `streamscribe` dotnet tool: `baseline compare`/`verify`, `inspect`, `schema` export.
- `docs/WIRE-SPEC.md` — the byte-level encoding contract both backends implement.

## Benchmarks

Head-to-head serialization numbers (BenchmarkDotNet, full default job) for equivalent payloads — `Health` (int), `Name` (string, `"Nova"`), `Scores` (int[]) — in StreamScribe (reflection and generated backends), MemoryPack 1.22.0, MessagePack 4.1.1 and protobuf-net 3.4.52. Run them yourself with the commands in [`benchmarks/README.md`](benchmarks/README.md).

Environment: BenchmarkDotNet v0.15.0 on Linux CachyOS, Intel Core i7-7700HQ @ 2.80GHz (Kaby Lake, 4 physical / 8 logical cores), .NET SDK 11.0.100, .NET 10.0.16 (X64 RyuJIT, AVX2).

> The comparison tables below are from the earlier 3.0.0 run (before the span-first rebuild) and are being refreshed with a corrected harness; the framing table further down already uses post-rebuild numbers.

Scores with 4 elements:

| Method | Mean | Allocated |
|---|---:|---:|
| Scribe reflection — serialize | 25.445 µs | 1,288 B |
| Scribe reflection — deserialize | 19.011 µs | 1,376 B |
| Scribe generated — serialize | 19.801 µs | 1,128 B |
| Scribe generated — deserialize | 16.637 µs | 1,128 B |
| Scribe `SerializeTo` — serialize (`IBufferWriter`) | 27.240 µs | 1,232 B |
| Scribe `Deserialize(ReadOnlyMemory)` — deserialize | 20.389 µs | 1,376 B |
| MemoryPack — serialize | 10.355 µs | 800 B |
| MemoryPack — deserialize | 9.560 µs | 848 B |
| MessagePack — serialize | 4.437 µs | 776 B |
| MessagePack — deserialize | 10.619 µs | 848 B |
| protobuf-net — serialize | 11.261 µs | 1,120 B |
| protobuf-net — deserialize | 18.078 µs | 1,272 B |

Scores with 256 elements:

| Method | Mean | Allocated |
|---|---:|---:|
| Scribe reflection — serialize | 80.072 µs | 12,856 B |
| Scribe reflection — deserialize | 80.785 µs | 12,944 B |
| Scribe generated — serialize | 191.627 µs | 6,648 B |
| Scribe generated — deserialize | 80.165 µs | 4,488 B |
| Scribe `SerializeTo` — serialize (`IBufferWriter`) | 87.855 µs | 11,792 B |
| Scribe `Deserialize(ReadOnlyMemory)` — deserialize | 60.982 µs | 12,944 B |
| MemoryPack — serialize | 14.156 µs | 2,144 B |
| MemoryPack — deserialize | 5.498 µs | 2,192 B |
| MessagePack — serialize | 27.196 µs | 1,496 B |
| MessagePack — deserialize | 27.251 µs | 2,192 B |
| protobuf-net — serialize | 35.302 µs | 2,496 B |
| protobuf-net — deserialize | 32.603 µs | 2,616 B |

Read these honestly: this run was noisy (standard deviations reach ~50% of the mean and medians sit well below the means on this laptop), so treat individual rows as indicative rather than exact. On this payload MemoryPack and MessagePack remain much faster than StreamScribe, with protobuf-net in between. StreamScribe trades raw throughput for wire-layout control — per-field bit packing, conditional members, framing, and a documented byte-exact format. Within StreamScribe the generated backend keeps the lowest allocations at both sizes (4,488 B vs 12,944 B for reflection deserialize at 256 elements); its serialized size is also the smallest, as before. The generated-backend serialize row at 256 elements measured slower than reflection in this run (191.6 µs vs 80.1 µs) with very high variance — rerun on a quiet machine before quoting it. `Deserialize(ReadOnlyMemory)` was the fastest StreamScribe deserialize path at 256 elements (61.0 µs). One synthetic payload on one laptop CPU: treat as indicative, not universal.

Framing paths, same payload (4 scores), full default job:

| Method | Mean | Allocated |
|---|---:|---:|
| Serialize (plain) | 245.8 ns | 168 B |
| SerializeTo (`IBufferWriter`) | 267.2 ns | 424 B |
| Stream framing — serialize | 372.3 ns | 544 B |
| Stream framing — deserialize | 491.0 ns | 664 B |
| Pipelines framing — serialize | 759.8 ns | 672 B |
| Pipelines framing — deserialize (incl. pipe fill) | 1,082.1 ns | 1,240 B |

Framing overhead over plain serialize is small: `SerializeTo` costs about the same time as plain `Serialize` (+9%) but allocates more (424 B vs 168 B) — that's its staging copy, the price of the writer staying untouched on failure. Stream framing serialize adds ~51% over plain serialize. The Pipelines deserialize row includes creating and filling the `Pipe` (a `PipeReader` is consumed by reading), so read it as end-to-end cost from a fresh pipe, not pure decode cost.
