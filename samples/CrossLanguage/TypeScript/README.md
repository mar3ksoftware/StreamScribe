# Cross-language reference decoder (TypeScript)

`wireReader.ts` is a minimal, dependency-free reader for the StreamScribe
wire format primitives defined in [`docs/WIRE-SPEC.md`](../../docs/WIRE-SPEC.md):
fixed-width integers in both endiannesses, signed 24-bit integers,
`VarUInt32` (LEB128), length-prefixed UTF-8 strings, and length-prefixed
message frames.

`goldenDemo.ts` decodes the frozen G1 golden vector
(`tests/StreamScribe.Tests/WireVectors/G1_Primitives.bin`) — the same bytes
the .NET suite asserts on both the reflection and generated backends — and
checks every field. It is the template for writing a decoder for any model:
export the model shape with `ScribeSchema.ToTypeScript<T>()` (or the
`streamscribe schema ts` CLI command), then write one decode function per
type following member order.

Run it with any TypeScript runner:

```sh
npx tsx samples/CrossLanguage/TypeScript/goldenDemo.ts
# { A: 16909060, B: 1286, C: 300, D: -1, E: 'Hi', F: true }
# TS DECODER OK
```

This sample is a reference for implementers: a full schema-driven TypeScript
library now ships in its own repository,
[StreamScribe.TypeScript](https://github.com/mar3ksoftware/StreamScribe.TypeScript)
(same wire format, verified against the golden vectors). The golden vectors
and `docs/WIRE-SPEC.md` remain the stability contract such ports must preserve.
