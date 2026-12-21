# StreamScribe.Tool

Command-line tool for working with [StreamScribe](https://github.com/mar3ksoftware/StreamScribe)
serialized protocols: wire baselines, payload inspection, framing/tagged scanning,
layout hashes, and schema export — without writing glue code.

## Install

```sh
dotnet tool install --global StreamScribe.Tool
```

Then run it as `streamscribe`. To pin a version or install locally instead:

```sh
dotnet tool install --global StreamScribe.Tool --version 3.2.0
dotnet tool install streamscribe --tool-path ./tools --version 3.2.0   # local, no --global
```

## Commands

Arguments in `CAPS` are file paths or full type names (see *Type and assembly arguments*).
Options may appear before or after the positional arguments, in either form:
`--offset 16` or `--offset=16`. A bare `--` stops option parsing.

### `streamscribe baseline compare OLD NEW [--quiet]`

Compares two saved baseline text files (as produced by `ScribeDebug.DumpBaseline`).
Line order is ignored; additions count as differences. **Exit 0** when they match,
**exit 1** when they differ. Text files only — no assembly is loaded, so this is cheap
enough for CI drift checks:

```sh
streamscribe baseline compare ScribeBaseline.txt.expected ScribeBaseline.txt
```

### `streamscribe baseline diff OLD NEW [--quiet]`

Like `compare`, but prints every baseline line that exists only in `OLD` (prefixed `-`)
or only in `NEW` (prefixed `+`), sorted. Exit 0 when the baselines match, 1 when they
differ (or a baseline is malformed):

```sh
streamscribe baseline diff ScribeBaseline.txt.expected ScribeBaseline.txt
```

### `streamscribe baseline dump DLL TYPE [TYPE ...] [--all] [--out FILE]`

Prints the wire baseline for the given model types (`ScribeDebug.DumpBaseline`) —
member orders and union cases, sorted. This is the text you check into source control:

```sh
streamscribe baseline dump bin/Release/net8.0/MyApp.dll MyApp.Protocol.Packet \
    --out ScribeBaseline.txt
```

With `--out FILE` the baseline is written to the file instead of stdout (handy in CI
to regenerate, then `git diff` the result). With `--all`, every
`[ScribeSerializable]` type in the assembly is used (plus any named explicitly).

### `streamscribe baseline verify BASELINE DLL TYPE [TYPE ...] [--all]`

Checks the given model types in your built assembly against a baseline file
(`ScribeDebug.VerifyBaseline`): removed members, renumbered orders, removed union
cases and newly required members fail; added optional members and new types pass.

```sh
streamscribe baseline verify ScribeBaseline.txt bin/Release/net8.0/MyApp.dll \
    MyApp.Protocol.Packet MyApp.Protocol.Header
```

`--all` verifies against every `[ScribeSerializable]` type discovered in the assembly
instead of (or in addition to) the named ones:

```sh
streamscribe baseline verify ScribeBaseline.txt bin/Release/net8.0/MyApp.dll --all
```

Exit 0 = baseline holds; exit 1 = mismatch or load error (message on stderr).

### `streamscribe inspect DLL TYPE CAPTURE [--json] [--offset N] [--length N] [--frame N|all] [--prefix u8|u16|u32] [--endian little|big]`

Decodes a capture file (raw bytes of one serialized `TYPE`) and prints an annotated
hex-dump — byte offsets, member paths, decoded values, and absent/truncated markers
(`ScribeDebug.Inspect`):

```sh
streamscribe inspect bin/Release/net8.0/MyApp.dll MyApp.Protocol.Packet capture.bin
```

Options:

- `--json` prints the structured decode instead (`ScribeDebug.InspectEntries`):
  an `entries` array with `offset`, `endOffset`, `path`, `description`, `preview`
  and `marker` per member — for piping into scripts and other tools.
- `--offset N` / `--length N` inspect only that slice of the capture (the length is
  clamped to the end of the file).
- `--frame INDEX` inspects the payload of one length-prefixed frame from a framed
  capture; `--frame all` inspects every frame, headed by its index/offset. Exit 1
  when the selected frame is truncated.
- `--prefix u8|u16|u32` and `--endian little|big` select the frame header shape
  (defaults: `u32`, `little`) for `--frame` and `scan`.

```sh
# third frame payload, as JSON, from a big-endian u16-framed capture
streamscribe inspect bin/Release/net8.0/MyApp.dll MyApp.Protocol.Packet capture.bin \
    --frame 2 --prefix u16 --endian big --json
```

### `streamscribe schema json DLL TYPE [--out FILE]` / `ts` / `python` / `go` / `rust` / `dart` / `kotlin` / `csharp` / `proto` / `ts-model` / `python-model` / `go-model`

Prints the model's schema, generated from the model's wire plan: JSON Schema
(draft 2020-12), TypeScript interfaces, Python dataclasses (`ScribeSchema.ToPython`),
Go structs with JSON tags (`ScribeSchema.ToGo`, package `schema`), Rust serde
structs (`ToRust`), Dart classes with `fromJson`/`toJson` (`ToDart`), Kotlin
kotlinx.serialization data classes (`ToKotlin`), annotated C# model classes
carrying the wire attributes (`ToCSharp`), a proto3 schema describing the
field layout (`ToProto`; note StreamScribe wire bytes are not protobuf encoding),
or annotated model code in each runtime's native idiom — TypeScript `defineModel`
definitions (`ts-model`), Python `@scribe_model` dataclasses with `scribe_field`
metadata (`python-model`), Go structs with `scribe:"..."` tags (`go-model`) —
which can be pasted into a project and used with the matching StreamScribe
runtime directly.
`--out FILE` writes to a file instead of stdout:

```sh
streamscribe schema json   bin/Release/net8.0/MyApp.dll MyApp.Protocol.Packet > packet.schema.json
streamscribe schema ts     bin/Release/net8.0/MyApp.dll MyApp.Protocol.Packet --out packet.ts
streamscribe schema python bin/Release/net8.0/MyApp.dll MyApp.Protocol.Packet --out packet.py
streamscribe schema go     bin/Release/net8.0/MyApp.dll MyApp.Protocol.Packet --out packet.go
streamscribe schema rust   bin/Release/net8.0/MyApp.dll MyApp.Protocol.Packet --out packet.rs
streamscribe schema dart   bin/Release/net8.0/MyApp.dll MyApp.Protocol.Packet --out packet.dart
streamscribe schema kotlin bin/Release/net8.0/MyApp.dll MyApp.Protocol.Packet --out packet.kt
streamscribe schema csharp bin/Release/net8.0/MyApp.dll MyApp.Protocol.Packet --out packet.cs
streamscribe schema proto  bin/Release/net8.0/MyApp.dll MyApp.Protocol.Packet --out packet.proto
streamscribe schema ts-model bin/Release/net8.0/MyApp.dll MyApp.Protocol.Packet --out packet.model.ts
streamscribe schema python-model bin/Release/net8.0/MyApp.dll MyApp.Protocol.Packet --out packet.model.py
streamscribe schema go-model bin/Release/net8.0/MyApp.dll MyApp.Protocol.Packet --out packet.model.go
```

### `streamscribe layout DLL TYPE [TYPE ...] [--all]`

Prints the wire layout of each type (`ScribeDebug.DumpLayout`): members in wire
order with orders, encodings, optionality and conditions. Types are separated by a
blank line. `--all` covers every `[ScribeSerializable]` type in the assembly.

### `streamscribe hash DLL TYPE [TYPE ...] [--all]`

Prints one `Full.Type.Name: <hash>` line per type — the model's layout hash
(`ScribeDebug.LayoutHash`). Pin these in tests to catch accidental wire changes
across builds without committing a full baseline:

```sh
streamscribe hash bin/Release/net8.0/MyApp.dll MyApp.Protocol.Packet
# MyApp.Protocol.Packet: 1a2b3c4d5e6f7788
```

### `streamscribe scan CAPTURE [--prefix u8|u16|u32] [--endian little|big] [--json] [--offset N] [--length N]`

Scans a framed capture without a model (`ScribeFraming.ScanFrames`): one line per
frame with its index, offset, header/payload positions and declared length, and a
`TRUNCATED` marker on a final incomplete frame. `--json` emits
`{"frames":[…],"truncated":bool}` instead. **Exit 1 when a truncated frame is found**,
0 otherwise — suitable as a CI sanity check on recorded captures.

### `streamscribe scan-tagged CAPTURE [--json] [--offset N] [--length N]`

Scans one tagged-envelope message (`ScribeTagged.ScanFields`): one line per field
with tag, offset and declared length, marking `TRUNCATED`/`OUT-OF-ORDER` fields.
`--json` emits `{"fields":[…],"ok":bool}`. **Exit 1 when a field is truncated or a
tag goes out of order**, 0 otherwise.

### `streamscribe hexdump CAPTURE [--offset N] [--length N] [--width N]`

Plain hex dump of a capture (or a `--offset`/`--length` slice of it), `--width`
bytes per row (default 16, range 1–64). No model or assembly needed — the quickest
way to eyeball raw bytes:

```sh
streamscribe hexdump capture.bin --offset 0 --length 4096 --width 32
```

### `streamscribe watch DLL TYPE CAPTURE [--prefix u8|u16|u32] [--endian little|big] [--count N] [--poll-ms N] [--from-start] [--json]`

Tails a growing framed capture file and prints each new complete frame decoded
with `TYPE`, as bytes are appended. By default frames already present at startup
are skipped; `--from-start` decodes them first. `--count N` exits after N frames,
`--poll-ms` sets the poll interval (default 250), `--json` prints one JSON object
per frame, and Ctrl+C stops. Undecodable frames are reported on stderr and skipped:

```sh
streamscribe watch bin/Release/net8.0/MyApp.dll MyApp.Protocol.Packet capture.bin --count 5
```

### `streamscribe vectors DLL [--out DIR] [TYPE ...] [--all]`

Writes one deterministic sample payload per type (`<Type>.bin`, raw payload with
no framing) plus `manifest.txt` (`Full.Type.Name file length sha256`). Samples are
built by filling members with fixed values (strings `"sample"`, integers `1`,
booleans `true`, the first enum value, a fixed GUID/timestamp), so output is
byte-stable across runs — use it to generate conformance vectors for other
implementations:

```sh
streamscribe vectors bin/Release/net8.0/MyApp.dll --all --out vectors
```

### `streamscribe compat OLD.dll NEW.dll [--quiet]`

Compares two builds of a model assembly for wire compatibility: both are loaded
in fresh collectible contexts, their JSON schemas are diffed per type/member,
and removed or changed types/members (and removed definitions) are reported as
breaking (`-`/`~` lines), additions as `+` lines. Exits 1 when breaking changes
are found, 0 when the wire shape only grew:

```sh
streamscribe compat old/MyApp.dll new/MyApp.dll   # exit 1 = breaking wire change
```

### `streamscribe help` / `streamscribe version`

`help` (also `--help`, `-h`) prints the built-in usage summary to stdout and exits 0.
`version` (also `--version`, `-v`) prints the tool version.

## Type and assembly arguments

- `TYPE` is a full type name as in `Type.FullName`; nested types use `+`
  (e.g. `MyApp.Protocol.Outer+Inner`). Commands that take types accept several in a
  row (`baseline dump`, `baseline verify`, `layout`, `hash`).
- `DLL` is the path to your built assembly containing the `[ScribeSerializable]`
  model. Its dependencies are resolved from the assembly's own folder, so point it at
  the output directory of your build.
- `--all` (on `baseline dump`, `baseline verify`, `layout`, `hash`) discovers every
  type carrying `[ScribeSerializable]` in `DLL`, including nested types, and uses
  those in addition to any named types.

## Exit codes

| Code | Meaning |
|---|---|
| 0 | Success (for `baseline compare`/`diff`: the baselines match; for `scan`/`scan-tagged`: no truncated or out-of-order entries) |
| 1 | Baselines differ, a scan found truncation/disorder, a selected frame is truncated, `compat` found breaking changes, or the assembly/type failed to load, or the baseline/capture/model is invalid — error message on stderr |
| 2 | Wrong arguments — usage is printed to stderr |

## See also

- Library package: `StreamScribe` on NuGet
- Repository, wire-format spec and full documentation:
  <https://github.com/mar3ksoftware/StreamScribe>
