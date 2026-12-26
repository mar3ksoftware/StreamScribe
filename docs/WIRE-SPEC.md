# StreamScribe wire format specification (v2)

This document defines the byte-level encoding of attribute-driven
serialization (`StreamScribe.Serialization`). Both backends — the reflection
`ScribeSerializer` and the generated `ScribeWriteTo`/`ScribeReadFrom` — must
produce exactly these bytes; the golden vectors in
`tests/StreamScribe.Tests/WireVectors/*.bin` lock the contract.

Conventions: integers are little-endian unless the member says otherwise;
`LE(x)` / `BE(x)` below denote the byte order. All multi-byte framing follows
the member's resolved endianness (member `Endian`, else class `DefaultEndian`).

## 1. Model layout

Members serialize in ascending `Order`. Members sharing one `Order` with
`BitWidth` set form one bit group (section 6) occupying a single position.
Optional trailing members may be absent at the end of the stream. Conditional
(`When`) members are present if and only if their flag decoded to `true`.

## 2. Fixed-width primitives

| Type | Bytes |
|---|---|
| `bool` | 1 byte: `0x00` / `0x01` |
| `byte`, `sbyte` | 1 byte, raw value |
| `short`, `ushort` | 2 bytes, member endianness |
| `int`, `uint` | 4 bytes, member endianness |
| `long`, `ulong` | 8 bytes, member endianness |
| `char` | UTF-16 code unit, 2 bytes, member endianness |
| `float`, `double`, `Half` | IEEE-754, 4 / 8 / 2 bytes, member endianness |
| `Guid` | 16 bytes in .NET `Guid.ToByteArray()` order |
| `DateTime` | 8 bytes: Unix milliseconds (UTC), member endianness |
| `TimeSpan` | 8 bytes: ticks (`TimeSpan.Ticks`), member endianness |
| `DateTimeOffset` | 8 bytes UTC ticks + 2 bytes offset minutes (int16), member endianness |
| `decimal` | 16 bytes: four int32 words from `decimal.GetBits`, each member endianness |
| enums | encoded as their underlying integral type (section 3 applies) |

## 3. Integer formats (`ScribeFormat`)

| Format | Encoding |
|---|---|
| `Default` | natural width from section 2 |
| `UInt24` | 3 bytes unsigned, member endianness |
| `Int24` | 3 bytes signed two's complement, member endianness |
| `UInt48` | 6 bytes unsigned, member endianness |
| `Int48` | 6 bytes signed two's complement, member endianness |
| `VarUInt32` | unsigned LEB128 (7 bits per byte, low group first, high bit = continue) |
| `VarInt32` | ZigZag (`(n << 1) ^ (n >> 31)`) then unsigned LEB128 |
| `SevenBit` | 7-bit encoded integer, `BinaryWriter`-compatible |

Out-of-range values throw `ScribeSerializationException` on write.

## 4. Strings and blobs

`string`: encoded bytes in the member `TextEncoding` (UTF-8 default), framed
per section 5. `null` encodes as empty. Fixed-size strings are byte-exact:
short payloads zero-padded, long ones truncated.

`byte[]`: raw bytes, framed per section 5. Fixed-size buffers pad/truncate
the same way.

`char` is a fixed-width primitive (section 2), not a string.

## 5. Length framing (`ScribeLengthPrefix`)

For `string`/`byte[]` the prefix is the **encoded byte count**; for
collections it is the **element count**. `string` elements inside a collection
carry their own per-element prefix using the member's setting.

| Prefix | Framing |
|---|---|
| `VarUInt32` (effective default) | unsigned LEB128 count |
| `U8` | 1 byte, max 255 |
| `U16` / `U32` | 2 / 4 bytes in the member's endianness |
| `None` | no prefix; requires `FixedLength` (`string`/`byte[]`), or a fixed element count of fixed-size elements for collections |

`CountFrom = "Length"` replaces the prefix: the count comes from the decoded
earlier integral member (`string` = byte count, collections = element count).
On write the payload must match the source value. The source must be
unconditional and have a lower `Order`.

## 6. Bit groups

Members sharing one `Order` with `BitWidth` set pack into one unsigned storage
unit — the smallest of 8/16/32/64 bits covering `max(BitOffset + BitWidth)`.
Each field contributes `(encodedValue << BitOffset)`; signed types use two's
complement, `bool` is exactly 1 bit, values wider than the field throw.
The unit is written in the group's endianness (all fields must agree).
Gaps between fields are reserved: written zero, ignored on read. Overlapping
fields throw. Bit groups never carry other options.

## 7. Nested types

A nested `[ScribeSerializable]` member is encoded inline by recursively
applying this specification. Nested values (and nested collection elements)
must be non-null on write.

## 8. Conditional members (`When`)

`[ScribeField(k, When = "Flag")]` is present iff the condition over the earlier
member holds. Grammar: `Member`, `Member == literal` or `Member != literal`.
A bare name means `true` for a `bool` member and non-zero for an enum/integral
member; literals are `true`/`false` for `bool`, enum member names or numbers
for enums, and decimal/`0x` integers for integral members. Absent members
occupy zero bytes; on read they are reset to the CLR default. Rules: the
condition member has a strictly lower `Order`, is bool/enum/integral and
unconditional; the dependent member is a whole, non-optional member and cannot
serve as a `CountFrom` source; its own `CountFrom` source, if any, is
unconditional. Conditions chain (a condition member may itself be conditional).
Bare-bool conditions encode identically to earlier versions.

## 9. Polymorphic unions

A union root is an `abstract` `[ScribeSerializable]` class carrying
`[ScribeUnionCase(tag, typeof(Case))]` attributes and no `[ScribeField]`
members of its own. On the wire: a `VarUInt32` discriminator tag first,
followed by the case payload encoded per this specification. Tags are unique
per union, cases are concrete types deriving from the root, and nesting a
union inside a union is rejected. An unknown tag on read throws (the peer
speaks a newer protocol version); serializing an unlisted runtime type
throws. Always serialize and deserialize through the root type.

## 10. Versioning (`Optional`)

Trailing `Optional` members may be missing at the end of the stream and keep
their defaults — new readers parse old data. Old readers stop after the last
member they know and ignore trailing bytes. Once one member is optional, all
later members must be optional. Bit fields cannot be optional.

## 11. Converters and checksums

A member with `[ScribeConverter]` owns its bytes completely; the converter
sees the member endianness but no framing. The built-in
`ScribeCrc32Converter` (on a `uint` member) writes the IEEE CRC32 of all
stream bytes preceding the field; on read a mismatch throws. Place it after
the data it protects.

Class converters (`[ScribeConverter(typeof(...))]`) and named inline
converters (`[ScribeConverter("name")]`, lambdas from `ScribeConverters.Register`)
are indistinguishable on the wire: the layout hash records the converter type
name or `named:<name>`, so swapping either changes the hash.

Two built-in `byte[]` compression converters exist. `ScribeBrotliConverter`
stores a Brotli stream behind a `VarUInt32` compressed-length prefix (the
stream is self-terminating). `ScribeLz4Converter` stores a raw LZ4 block
behind two `VarUInt32` prefixes — original length, then compressed length —
because LZ4 blocks do not embed the decompressed size; an empty payload is
two zero prefixes and no block bytes. Both cap every declared length at the
§12 `MaxArrayLength` default, and the LZ4 decoder bounds-checks each literal
run, match offset and output position, throwing
`ScribeSerializationException` on any violation.

## 12. Limits and errors

Deserialization is bounded by `ScribeSerializerOptions` (`MaxArrayLength`
default 1,000,000 items/bytes per prefixed read; `MaxDepth` default 64).
Violations, invalid models and checksum/count mismatches throw
`ScribeSerializationException`; truncated input throws `EndOfStreamException`.

## 13. Layout hashing

`ScribeDebug.LayoutHash<T>()` returns a stable FNV-1a 64-bit hash (16 lowercase
hex characters) over everything in this document: orders, kinds, types,
endianness, formats, framing, fixed sizes, bit packing, count/condition
sources, optionality, padding, encodings, converters and union tags. Member *names* are
excluded (renames are compatible) except as `CountFrom`/`When` targets.
Record hashes in tests; a change means the wire format changed and the
protocol version must move. Nested types are covered by name only — hash them
separately.

## 14. Message framing and tagged envelopes

Message framing (both `ScribeFraming` over `Stream` and `ScribePipeFraming`
over pipelines) wraps one model payload per frame: a payload-length prefix
followed by the payload bytes defined in §1–§13. The default prefix is a
4-byte little-endian length (the format frozen by `G4_Framing.bin`);
`ScribeFramingOptions` selects a 1-byte (`U8`, max 255), 2-byte (`U16`, max
65,535) or 4-byte (`U32`) length and, for `U16`/`U32`, the byte order
(little-endian by default) — for transports whose frames carry narrower
length fields. The model encoding inside the frame is unchanged in all
modes. Writers throw `ScribeSerializationException` when a payload exceeds
the selected prefix's maximum. Frame lengths
are capped at `MaxArrayLength` on read; a clean end of input between frames
ends a message sequence, while a truncated header or payload throws
`EndOfStreamException`.

Tagged envelopes (`ScribeTagged`) are a distinct, opt-in contract for fields
that version independently — they do not reinterpret ordered models. An
envelope is a repetition of entries, each `tag (UInt32 LE) + length (UInt32 LE)
+ payload` with no enclosing length: the caller's message supplies the
boundary. Tag 0 is reserved; tags must be positive and strictly increasing
(writers sort, readers reject violations with `FormatException`). Truncated
headers and payloads throw `EndOfStreamException`. Readers return borrowed
payload slices for the tags they asked for and skip (after validating) unknown
entries, so newer peers can add fields without breaking older readers; which
tags are required is the caller's policy. The whole message is capped at
`MaxArrayLength` when serializer options are supplied. Payloads are opaque
bytes — typically a §1–§13 model encoding per field. Reserved (retired) tags
can be declared through the `reservedTags` overloads: writers refuse them
with `ArgumentException` before emitting any bytes, a tag that is both known
and reserved is a caller error (`ArgumentException`), and reserved tags
present in a message are skipped exactly like unknown entries.

Frame compression (`ScribeFramingOptions.Compression = Lz4`, all ports): each
frame payload is wrapped before the length prefix as VarUInt32 original length +
VarUInt32 compressed length + raw LZ4 block (the section 11 LZ4 block form; an empty
payload is two zero prefixes). The length prefix then covers the compressed
bytes; scanners report the compressed on-wire lengths. Both lengths are capped
at `MaxArrayLength` on read, trailing bytes after the block are rejected, and
the default (`None`) writes payloads verbatim — byte-identical to earlier
releases.

Determinism: equal values always produce identical bytes. The model surface
has no dictionary/map members; members serialize in declaration (order) sequence,
bit groups pack at their offsets, and tagged-envelope writers sort by tag.
There is no enumeration-order dependence anywhere in the format.

Unknown-field preservation (`ReadAllFields`/`WriteAllFields` in .NET,
`readAllFields`/`writeAllFields` in the ports): a tagged message can be read
into its full field list (payloads copied out), modified, and rewritten in wire
order — unknown fields survive the round-trip. This is the write-side dual of
the skip-unknown-entries read policy above.

## 15. JSON projection (informative)

The JSON mapping (`ScribeJson` in .NET; `serializeJson`/`deserializeJson` in
the ports) is not part of the wire format — it renders a model value as JSON
text and back: member names become property names in declaration order;
`When`-gated members are omitted when false; `Optional` members are omitted at
the CLR default and default when absent; unknown/read-missing properties are
lenient. Unions are `{"tag": CaseName, "value": {...}}`; enums are numbers;
`byte[]` is base64; `Guid`/`DateTime`/`DateTimeOffset`/`TimeSpan`/`char` are
strings (invariant "o"/"c" forms; `DateTimeOffset` uses clock ticks);
`decimal` crosses as a number; non-finite floats and converter members throw.
64-bit integers cross as JSON numbers.

## 16. Non-goals (future work)

Cross-language libraries: each language port is its own library and
repository — TypeScript: [StreamScribe.TypeScript](https://github.com/mar3ksoftware/StreamScribe.TypeScript)
(npm `@mar3ksoftware/streamscribe`, 3.0); Python: [StreamScribe.Python](https://github.com/mar3ksoftware/StreamScribe.Python)
(PyPI `streamscribe`); Go: streamscribe-go module; Dart: StreamScribe.Dart. This repo remains the source of truth for the format (this document +
the golden vectors); ports copy the vectors as fixtures and must never
change the format independently. (A minimal hand-written decoder sample
also lives in `samples/CrossLanguage/TypeScript`.)
