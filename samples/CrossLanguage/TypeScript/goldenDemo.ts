// Decodes the frozen G1 golden vector
// (tests/StreamScribe.Tests/WireVectors/G1_Primitives.bin) — the same bytes
// the .NET test suite asserts on both backends.
//
// Model (docs/WIRE-SPEC.md §2/§3/§4):
//   A: Int32 little-endian        -> 04 03 02 01
//   B: UInt16 big-endian          -> 05 06
//   C: VarUInt32                  -> AC 02
//   D: Int24 little-endian        -> FF FF FF
//   E: string (VarUInt32 + UTF8)  -> 02 48 69
//   F: bool                       -> 01
//
// Run with any TypeScript runner, e.g. `npx tsx goldenDemo.ts`.

import { WireReader } from "./wireReader";

interface GoldenPrimitives {
  A: number;
  B: number;
  C: number;
  D: number;
  E: string;
  F: boolean;
}

function decodeGoldenPrimitives(bytes: Uint8Array): GoldenPrimitives {
  const reader = new WireReader(bytes);
  const value: GoldenPrimitives = {
    A: reader.readInt32LittleEndian(),
    B: reader.readUInt16BigEndian(),
    C: reader.readVarUInt32(),
    D: reader.readInt24LittleEndian(),
    E: reader.readString(),
    F: reader.readBoolean(),
  };
  if (reader.remaining !== 0) {
    throw new Error(`Trailing ${reader.remaining} byte(s) after the model.`);
  }
  return value;
}

function fromHex(hex: string): Uint8Array {
  const bytes = new Uint8Array(hex.length / 2);
  for (let i = 0; i < bytes.length; i++) {
    bytes[i] = parseInt(hex.substr(i * 2, 2), 16);
  }
  return bytes;
}

// The G1 vector bytes, hex-encoded.
const value = decodeGoldenPrimitives(fromHex("040302010506AC02FFFFFF02486901"));
console.log(value);

if (
  value.A !== 0x01020304 ||
  value.B !== 0x0506 ||
  value.C !== 300 ||
  value.D !== -1 ||
  value.E !== "Hi" ||
  value.F !== true
) {
  throw new Error("Decoded values differ from the golden vector.");
}

console.log("TS DECODER OK");
