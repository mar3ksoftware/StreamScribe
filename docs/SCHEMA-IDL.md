# StreamScribe schema IDL (`.scribe`)

A small text grammar for declaring StreamScribe models without code,
for schema-first workflows and cross-language contract files. The
parser exists in every port with identical grammar and validation:

- .NET: `ScribeIdl.Parse(text)` → `ScribeTypePlan[]` (+ `EmitTypes` for
  runtime CLR types); CLI: `streamscribe schema idl FILE.scribe [--format F] [--model M] [--out FILE]`.
- TypeScript: `parseIdl(text)` → `{ models, enums, unions }`.
- Python: `parse_idl(text)` → `{"models", "enums", "unions"}`.
- Go: `ParseIDL(text)` → `IdlDocument{Models, Enums, Unions}`.
- Dart: `parseIdl(text)` → `IdlDocument`.

The resulting definitions feed the normal serializer and every
`ScribeSchema` exporter (JSON Schema, C#, TypeScript, Python, Go,
Rust, Dart, Kotlin, proto3, annotated model generators). All parse
failures throw the port's format error with the line number
(`IDL line N: …`).

## Grammar

```text
document  := declaration*
declaration := enumDecl | modelDecl | unionDecl

enumDecl  := "enum" IDENT ":" integralType "{" enumMember (sep enumMember)* "}"
enumMember:= IDENT "=" ["-"] NUMBER

modelDecl := "model" IDENT "{" field* "}"
field     := NUMBER ":" type IDENT ["(" options ")"]
type      := scalar | IDENT | type "[]" | "list" "<" type ">"
unionDecl := "union" IDENT "{" (NUMBER ":" IDENT sep)* "}"

options   := option ("," option)*
option    := IDENT ["=" (IDENT | NUMBER | STRING)]
sep       := ";" | ","
```

Semicolons and commas are optional separators; `#` starts a line
comment. Identifiers are `[A-Za-z_][A-Za-z0-9_]*`.

## Types

Scalar names (aliases in parentheses):

| IDL | Wire type |
|---|---|
| `bool`, `byte`, `sbyte` | bool, byte, sbyte |
| `int16` (`short`), `uint16` (`ushort`) | int16, uint16 |
| `int32` (`int`), `uint32` (`uint`) | int32, uint32 |
| `int64` (`long`), `uint64` (`ulong`) | int64, uint64 |
| `float` | float32 |
| `double` | float64 |
| `half` | float16 |
| `char`, `string`, `bytes`, `guid`, `datetime`, `timespan`, `datetimeoffset`, `decimal` | as named |

A declared enum/model/union name is a nested type. `T[]` is an array,
`list<T>` a list (identical wire bytes; different layout-hash kind).
`bytes` may not be a collection element type. Enum underlying types
must be integral.

## Field options

| Option | Values | Meaning |
|---|---|---|
| `format` | `uint24`, `int24`, `uint48`, `int48`, `varUInt32`, `varInt32`, `sevenBit` (case-insensitive) | integer encoding |
| `endian` | `little`, `big` | byte order |
| `prefix` | `varUInt32`, `u8`, `u16`, `u32`, `none` (case-insensitive) | length prefix |
| `encoding` | `utf8`, `ascii`, `latin1`, `utf16` | text encoding |
| `fixedLength` | integer | exact byte/element count, no prefix |
| `countFrom` | member name | count supplied by an earlier integral member |
| `when` | quoted condition string | conditional member (see WIRE-SPEC §8) |
| `optional` | `true`, `false` | trailing optional member |
| `padAfter` | integer | zero bytes after the member |
| `bitOffset`, `bitWidth` | integers | bit-field packing (members sharing an order) |

Bit fields take no `when`/`optional`/`countFrom`/`padAfter` (the
model validators enforce this); signed bit fields range-check as in
the wire spec.

## Validation

Duplicate declarations, duplicate field names, duplicate orders
(non-bit-field), duplicate enum members/values, duplicate union tags,
unknown types/options/formats/prefixes/encodings, a model used as a
case of two unions, and malformed syntax all fail with the line
number. Models may reference types declared later in the document.

## Example

```text
# chat.scribe
enum Color : byte { Red = 1, Blue = 2, Green = 3 }

model Inner { 0: string note; 1: float score }
model Ping { 0: int32 seq }

union Signal { 1: Ping; 2: Reading }

model Reading { 0: int32 value; 1: string unit (encoding=latin1) }

model Outer {
  0: int32 id
  1: Color kind
  2: bytes blob
  3: Inner inner
  4: Signal signal
  5: list<int32> values
  6: bool armed
  7: uint32 flags (bitOffset=0, bitWidth=3)
  7: uint32 mode (bitOffset=3, bitWidth=5)
  8: int64 big (format=varInt32, endian=big)
  9: string tail (optional)
}
```

Generate the annotated model code for your target language from this
one file — `.NET`:

```sh
streamscribe schema idl chat.scribe --model Outer --format csharp --out Outer.cs
streamscribe schema idl chat.scribe --model Outer --format json-schema
streamscribe schema idl chat.scribe --model Outer --format typescript-model
```
