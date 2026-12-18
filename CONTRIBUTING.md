# Contributing

Thanks for your interest in StreamScribe (.NET). This repo is the source of
truth for the wire format: if a change would alter any golden vector under
`tests/StreamScribe.Tests/WireVectors/`, it is a protocol change — land it
here first (with re-recorded vectors and a WIRE-SPEC update), then mirror it
in the TypeScript, Python and Go ports.

## Development setup

Requires a .NET SDK (11.x recommended; `global.json` rolls forward).

```sh
dotnet build -c Release --no-incremental -warnaserror
dotnet test -c Release --no-build
```

Both must be green (0 warnings, 0 errors, all tests pass) before pushing.
CI runs the same gate plus analyzer/codefix, tool-pack and trimming smokes.

## Standards

- Every public type and member carries full XML `<summary>` docs (the build
  treats missing docs as errors in practice — CS1591 is suppressed project
  wide precisely because the docs are written, not skipped).
- Editor settings live in `.editorconfig` (formatting only — it sets no
  analyzer severities).
- New wire behavior needs tests on both backends (reflection + generated)
  and, where it changes bytes, new golden vectors. Framing/tagged changes
  are additive and opt-in; the default wire format never changes.
- User-visible changes go in `CHANGELOG.md`; version bumps touch the
  csproj files, README install pins and CHANGELOG together. Published
  versions are immutable — never republish an existing version number.
- Keep the README's parity/ports tables and `docs/WIRE-SPEC.md` in sync
  when behavior changes.
