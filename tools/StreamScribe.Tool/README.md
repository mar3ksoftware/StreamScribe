# StreamScribe.Tool

Command-line tool for working with [StreamScribe](https://github.com/mar3ksoftware/StreamScribe)
serialized protocols: wire baselines, payload inspection, and schema export — without
writing glue code.

## Install

```sh
dotnet tool install --global StreamScribe.Tool
```

Then run it as `streamscribe`. To pin a version or install locally instead:

```sh
dotnet tool install --global StreamScribe.Tool --version 3.0.0
dotnet tool install streamscribe --tool-path ./tools --version 3.0.0   # local, no --global
```

## Commands

Arguments in `CAPS` are file paths or full type names (see *Type and assembly arguments*).

### `streamscribe baseline compare OLD NEW`

Compares two saved baseline text files (as produced by `ScribeDebug.DumpBaseline`).
Line order is ignored; additions count as differences. **Exit 0** when they match,
**exit 1** when they differ. Text files only — no assembly is loaded, so this is cheap
enough for CI drift checks:

```sh
streamscribe baseline compare ScribeBaseline.txt.expected ScribeBaseline.txt
```

### `streamscribe baseline verify BASELINE DLL TYPE [TYPE ...]`

Checks the given model types in your built assembly against a baseline file
(`ScribeDebug.VerifyBaseline`): removed members, renumbered orders, removed union
cases and newly required members fail; added optional members and new types pass.

```sh
streamscribe baseline verify ScribeBaseline.txt bin/Release/net8.0/MyApp.dll \
    MyApp.Protocol.Packet MyApp.Protocol.Header
```

Exit 0 = baseline holds; exit 1 = mismatch or load error (message on stderr).

### `streamscribe inspect DLL TYPE CAPTURE`

Decodes a capture file (raw bytes of one serialized `TYPE`) and prints an annotated
hex-dump — byte offsets, member paths, decoded values, and absent/truncated markers
(`ScribeDebug.Inspect`):

```sh
streamscribe inspect bin/Release/net8.0/MyApp.dll MyApp.Protocol.Packet capture.bin
```

### `streamscribe schema json DLL TYPE` / `streamscribe schema ts DLL TYPE`

Prints the model's schema: JSON Schema (draft 2020-12) or TypeScript interfaces,
generated from the model's wire plan:

```sh
streamscribe schema json bin/Release/net8.0/MyApp.dll MyApp.Protocol.Packet > packet.schema.json
streamscribe schema ts   bin/Release/net8.0/MyApp.dll MyApp.Protocol.Packet > packet.ts
```

## Type and assembly arguments

- `TYPE` is a full type name as in `Type.FullName`; nested types use `+`
  (e.g. `MyApp.Protocol.Outer+Inner`).
- `DLL` is the path to your built assembly containing the `[ScribeSerializable]`
  model. Its dependencies are resolved from the assembly's own folder, so point it at
  the output directory of your build.

## Exit codes

| Code | Meaning |
|---|---|
| 0 | Success (for `baseline compare`: the baselines match) |
| 1 | Baselines differ, or the assembly/type failed to load, or the baseline/capture/model is invalid — error message on stderr |
| 2 | Wrong arguments — usage is printed to stderr |

## See also

- Library package: `StreamScribe` on NuGet
- Repository, wire-format spec and full documentation:
  <https://github.com/mar3ksoftware/StreamScribe>
