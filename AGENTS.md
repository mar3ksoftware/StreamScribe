# AGENTS.md — StreamScribe

Guidance for AI coding agents working on StreamScribe. Read this before
changing anything.

## What this project is

StreamScribe is a schema-driven binary serialization library: models are
declared with attributes (C#) / decorators (Python) / schema objects
(TypeScript, Go), and serialized to a compact, frozen wire format.

The same wire format is implemented in four repos, kept in lockstep:

| Repo | Package | Registry |
|---|---|---|
| **This repo (.NET)** — `mar3ksoftware/StreamScribe` | `StreamScribe`, `StreamScribe.Tool` | NuGet |
| `mar3ksoftware/StreamScribe.TypeScript` | `@mar3ksoftware/streamscribe` | npm |
| `mar3ksoftware/StreamScribe.Python` | `streamscribe` | PyPI |
| `mar3ksoftware/StreamScribe.Go` | `github.com/mar3ksoftware/streamscribe-go/v3` | Go module proxy (git tags) |

Copy this file to each port repo's root; the "Per-repo commands" section
below has the row for whichever repo you are in.

## Non-negotiable rules

1. **The wire format is frozen.** `docs/WIRE-SPEC.md` (in this repo) is the
   byte-level contract, guarded by golden vectors. Never change an encoding
   in one port only. A format change requires: spec update + all four
   implementations + re-recorded golden vectors everywhere + review of the
   `.bin` diffs.
2. **.NET is the source of truth.** New behavior is designed and verified
   here first; ports mirror the public API surface. Full feature parity
   across ports is a hard requirement — every public API in one port gets
   its equivalent in the others (same names where the language allows,
   e.g. `ScribeSchema.ToPythonModel` ↔ `to_python_model` ↔
   `ToPythonModel`).
3. **Generated code must match reflection byte-for-byte.** The Roslyn
   source generator (`src/StreamScribe.Generators`) and the reflection
   backend must produce identical bytes and identical accept/reject
   decisions. Differential tests enforce this; keep them green.
4. **Document every public member.** C#: full XML `<summary>` docs (the
   library builds with `GenerateDocumentationFile`; missing docs are
   treated as defects). Equivalents are mandatory in ports: JSDoc,
   docstrings, Go doc comments.
5. **Versions move in lockstep and are never reused.** All four trees
   share one version (3.2.0 as of this writing). A published version on
   NuGet/npm/PyPI can never be re-uploaded — fold fixes into the next,
   unpublished version instead of bumping early. PyPI 3.0.0/3.1.0 are
   broken on Python <3.12 (superseded by 3.1.1); do not yank them.
6. **Update tests and the CHANGELOG in the same change.** Each repo has
   its own `CHANGELOG.md` with an "unreleased/next" section per version;
   add the bullet when you add the feature. READMEs ship inside the
   packages (NuGet/npm/PyPI readmes), so README fixes only reach users
   with the next publish.

## Repo layout (this repo)

- `src/StreamScribe/` — the library. `Serialization/` holds attributes,
  `ScribeSerializer`, the shared `ScribeWire` backend, `ScribeTypePlan`,
  converters, `ScribeSchema` (all export generators: JSON Schema,
  TypeScript, Python, Go, Rust, Dart, Kotlin, C#, proto, plus annotated
  `ToTypeScriptModel`/`ToPythonModel`/`ToGoModel`), debug/inspect APIs
  (`InspectEntries`, `ScanFrames`, `ScanFields`).
- `src/StreamScribe.Generators/` — Roslyn generator + analyzer
  (SS1001–SS1016) + shared `ScribeModel` classifier. New diagnostics
  require entries in `AnalyzerReleases.Shipped.md` /
  `AnalyzerReleases.Unshipped.md` (RS2008).
- `tools/StreamScribe.Tool/` — the `streamscribe` dotnet CLI
  (`baseline`, `inspect`, `schema`, `layout`, `hash`, `scan`, `watch`,
  `vectors`, `compat`).
- `tools/StreamScribe.Studio/` — Avalonia GUI capture debugger. Demo
  models live in `Models/DemoModel.cs`; full manual in `USER_MANUAL.md`.
  It uses reflection bindings — **never publish it trimmed**.
- `tests/StreamScribe.Tests/` — xUnit suite: golden vectors
  (`WireVectors/*.bin`), generated/reflection differential tests, seeded
  fuzz (deliberately no FsCheck dependency).
- `benchmarks/`, `samples/` — BenchmarkDotNet harnesses (incl.
  MemoryPack/MessagePack/protobuf-net comparisons) and smoke samples
  (trim/NativeAOT, cross-language).

Golden vectors exist per port and must stay identical copies:
.NET `tests/StreamScribe.Tests/WireVectors/*.bin`,
TypeScript/Python `fixtures/golden/*.bin`, Go `testdata/golden/*.bin`.
Re-record .NET vectors only with `SCRIBE_RECORD_VECTORS=1 dotnet test`
and review the binary diff before committing.

## Per-repo commands

.NET (this repo):
```sh
dotnet build -c Release --no-incremental -warnaserror
dotnet test -c Release --no-build        # 370 tests at 3.2.0
dotnet run --project tools/StreamScribe.Studio -c Release
```

TypeScript (Bun is the primary toolchain; Node is only for CI parity):
```sh
bun run build                            # tsc, strict — must be clean
bun test test/golden.test.ts             # 49 tests at 3.2.0
```
CI additionally runs a Node job (`npm ci && npm test` on `dist/`).
Both lockfiles are tracked on purpose — `bun.lock` **and**
`package-lock.json`. If you touch dependencies or the version, refresh
both (`bun install`, `npm install --package-lock-only`) and commit them;
a missing/stale `package-lock.json` fails CI at `npm ci` before any test
runs (this happened at the 3.2.0 release).

Python:
```sh
python -m unittest discover -s tests -v  # 54 tests at 3.2.0
```
Tests are stdlib `unittest` — pytest is not a dependency (don't add
pytest-only features to tests). `requires-python >= 3.9` is a hard
contract (see the 3.1.1 incident): no 3.10+ syntax (no `X | Y` unions,
no backslash-escaped quotes in f-string expressions), ruff targets
py39. Optional Brotli is the `brotli` extra; `build`/`twine`/`ruff`
are the `dev` extra.

Go:
```sh
gofmt -w . && go vet ./... && go test ./...
```
Module is `github.com/mar3ksoftware/streamscribe-go/v3`, Go 1.21.
Git tags **must** be `vX.Y.Z` — the module proxy ignores bare `3.2.0`
tags (the 3.1.0/3.2.0 tags initially shipped without the `v`).

Maintainer shell is fish on CachyOS: write loops in fish syntax
(`for x in ... end`) or wrap bash snippets in `bash -c '...'`.

## Publishing (read before tagging anything)

- Publish workflows trigger on `v*` tags in the .NET, TypeScript and
  Python repos. The 3.2.0 release actually used bare `3.2.0` tags +
  manual publication, so the workflows never fired. **Pick one
  convention per release and make tag name and workflow trigger agree**
  before pushing anything.
- NuGet: the pack must contain
  `analyzers/dotnet/cs/StreamScribe.Generators.dll` **and**
  `lib/net11.0/*` — the workflow verifies this before pushing; check
  local packs the same way (`dotnet pack` output filenames must show
  the new version; delete stale `artifacts/` first).
- npm: provenance (`--provenance`) is only issued when publishing from
  GitHub Actions. Manual `bun publish` / `npm publish` ship the same
  tarball without provenance.
- PyPI: trusted publishing (OIDC) via workflow; never upload the same
  version twice by two routes.
- Studio release binaries: per-RID self-contained single-file publishes
  (`win/linux/osx` × `x64`/`arm64`), **no trimming** (reflection
  bindings), zipped per RID on the GitHub release. Binaries are
  unsigned — note SmartScreen/Gatekeeper in release notes.
- Registry versions are immutable. If a publish goes wrong, the fix is
  a new version, never a re-upload.

## Deliberate pins — do not bump casually

- `Tmds.DBus.Protocol` **0.92.0 exactly** (Studio csproj comment explains:
  0.93+ breaks Avalonia.FreeDesktop at runtime; older trips a CVE).
- Avalonia **11.3.24**, `System.IO.Ports` 10.0.16, `Jint` 4.0.0,
  `Microsoft.CodeAnalysis.CSharp` 4.8.0 — pinned on purpose; bump
  deliberately with a test run, not implicitly via floating versions.

## Style notes

- C# warnings are treated as errors in release gates
  (`-warnaserror`); XML-doc completeness and analyzer-release bookkeeping
  are part of that.
- Fuzz/property tests use seeded `Random` — keep them deterministic.
- Match surrounding code: ports transliterate .NET logic function-for-
  function (same helper names/structure where idiomatic), which is what
  makes cross-port parity auditable.
- Deliver changes as complete files/patches that apply cleanly over the
  repo root; never commit `bin/`, `obj/`, `artifacts/`, `dist/` or
  `venv/` (all gitignored — verify with `git status` before committing).
