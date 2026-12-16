// Minimal StreamScribe wire reader for TypeScript, following docs/WIRE-SPEC.md.
// This is a reference implementation for the fixed-width primitives, VarUInt32
// and length-prefixed strings used by the golden vectors — enough to decode a
// model by hand-writing one function per type (see goldenDemo.ts). No
// dependencies; uses only DataView/TextDecoder from the platform.

export class WireReader {
  private readonly view: DataView;
  private position = 0;

  constructor(private readonly bytes: Uint8Array) {
    this.view = new DataView(bytes.buffer, bytes.byteOffset, bytes.byteLength);
  }

  get remaining(): number {
    return this.bytes.length - this.position;
  }

  private need(count: number): void {
    if (this.position + count > this.bytes.length) {
      throw new Error(`Truncated input: wanted ${count} byte(s) at offset ${this.position}.`);
    }
  }

  readUInt8(): number {
    this.need(1);
    return this.view.getUint8(this.position++);
  }

  readBoolean(): boolean {
    return this.readUInt8() !== 0;
  }

  readInt32LittleEndian(): number {
    this.need(4);
    const value = this.view.getInt32(this.position, true);
    this.position += 4;
    return value;
  }

  readUInt16BigEndian(): number {
    this.need(2);
    const value = this.view.getUint16(this.position, false);
    this.position += 2;
    return value;
  }

  /** Signed 24-bit little-endian integer (ScribeFormat.Int24). */
  readInt24LittleEndian(): number {
    this.need(3);
    let value =
      this.view.getUint8(this.position) |
      (this.view.getUint8(this.position + 1) << 8) |
      (this.view.getUint8(this.position + 2) << 16);
    this.position += 3;
    if (value & 0x800000) value -= 0x1000000;
    return value;
  }

  /** Unsigned LEB128 (ScribeFormat.VarUInt32). */
  readVarUInt32(): number {
    let result = 0;
    let shift = 0;
    for (;;) {
      const byte = this.readUInt8();
      result |= (byte & 0x7f) << shift;
      if ((byte & 0x80) === 0) return result >>> 0;
      shift += 7;
      if (shift > 28) throw new Error("VarUInt32 is too long.");
    }
  }

  /** String with a VarUInt32 byte-length prefix, UTF-8 payload (the default). */
  readString(): string {
    const length = this.readVarUInt32();
    this.need(length);
    const text = new TextDecoder().decode(this.bytes.subarray(this.position, this.position + length));
    this.position += length;
    return text;
  }

  /** One ScribeFraming/ScribePipeFraming frame: UInt32LE length + payload. */
  readFrame(): Uint8Array {
    this.need(4);
    const length = this.view.getUint32(this.position, true);
    this.position += 4;
    this.need(length);
    const payload = this.bytes.subarray(this.position, this.position + length);
    this.position += length;
    return payload;
  }
}
