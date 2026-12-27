# Cross-language integration tests

Runs every StreamScribe port **against each other** on one machine, using
the shared conformance corpus (`tests/StreamScribe.Tests/WireVectors/conformance-corpus.json`,
byte-identical copies live in every port repo — see `CONFORMANCE.md`).

## What it proves

The per-repo suites prove each port matches frozen fixture bytes. This
harness adds the leg they cannot: **live port-vs-port checks with no
frozen fixture in between.**

1. **Encode leg** — every port encodes all 30 corpus rows. All encoded
   bytes must equal the corpus hex (hence each other); decoding the
   corpus bytes and re-encoding must reproduce them; short forms
   (truncated trailing optionals) must decode and re-encode to bytes
   starting with the short form (they cannot reproduce the full bytes:
   the missing trailing optionals decode to defaults).
2. **Exchange leg** — each port's bytes are saved to
   `results/exchange/<port>/<case>.bin`.
3. **Verify leg** — every port decodes *every other port's* `.bin` files
   and re-encodes them; re-encoded bytes must be identical. A port can
   no longer pass by agreeing only with itself or with the corpus
   generator.

## Run it

From this repo's root (fish or bash — it is one python3 command):

```sh
python3 tools/cross-language/run.py
```

Sibling repos are discovered next to this one
(`~/P/P/StreamScribe.TypeScript`, `.Python`, `.Go`, `.Dart`, `.Rust`,
`.Java` beside `~/P/P/StreamScribe`). Use `--root DIR` if they live
elsewhere.

Options:

| Flag | Effect |
|---|---|
| `--only typescript,python` | run a subset (comma-separated port names) |
| `--require-all` | a skipped port fails the run (use for the final pre-publish gate) |
| `--no-verify` | encode leg only |
| `--root DIR` | parent directory of the sibling repos |
| `--results-dir DIR` | where result JSON + exchange bins go (default `tools/cross-language/results/`, gitignored) |
| `-v` | echo every external command |

Exit code is non-zero iff any check failed. A port with a missing repo
or toolchain is **SKIP**, not FAIL (unless `--require-all`), so partial
setups still give useful signal. Per-port JSON results land in
`results/<port>-encode.json` / `<port>-verify.json` for inspection.

## Prerequisites per port

| Port | Toolchain | Adapter |
|---|---|---|
| .NET (`dotnet`) | `dotnet` SDK | `tools/cross-language/StreamScribe.CrossLanguage/` (this repo) |
| TypeScript | `bun` (preferred) or `node`+`npm` | `tools/cross-language/adapter.mjs` — builds `dist/` on first run if missing |
| Python | `python3` (stdlib only) | `tools/cross-language/adapter.py` |
| Go | `go` | `tools/cross-language/main.go` (`go run ./tools/cross-language`) |
| Dart | `dart` | `tool/cross_language.dart` (`dart pub get` on first run if needed) |
| Rust | `cargo` | `examples/cross_language.rs` (`cargo run --example cross_language`; uses the existing `serde_json` dev-dependency) |
| Java | JDK + `mvn` (or `./mvnw`) | `CrossLanguageMain` in test sources (not shipped in the jar); runner does `mvn -q test-compile` once, then `java -cp target/classes:target/test-classes ...` |

All adapters share one CLI contract:

```
adapter encode <corpus.json> <out.json>
adapter verify <corpus.json> <exchangeDir> <out.json>
```

## Adding a corpus case

Add the model/case to the canonical corpus in this repo
(`tests/StreamScribe.Tests/WireVectors/conformance-corpus.json`), then
copy the file verbatim to each port's fixture location (paths in
`CONFORMANCE.md`) so the per-repo suites stay in lockstep. Adapters
build schemas generically from the corpus JSON, so no adapter changes
are needed for new models/cases using the existing field vocabulary
(scalar types, formats, length prefixes, encodings, bit fields,
`countFrom`, `when`, `optional`, `padAfter`, enums, nested models,
unions, `crc32` converter).

## Notes

- Adapters deliberately use each port's public schema/row API (the
  `defineModel`-style describe-once API), not internals — a failure here
  is a failure users would hit.
- The .NET leg uses hand-written attribute POCOs (`Models.cs`) because
  .NET has no generic row API; keep them in sync with the corpus.
- This harness is a development/CI gate, not a shipped artifact: it
  lives under `tools/` and does not affect library builds or packages.
