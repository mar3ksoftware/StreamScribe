# StreamScribe benchmarks

Micro-benchmarks (BenchmarkDotNet) for the core hot paths: serialize,
deserialize, frame scanning, and entry inspection over a representative
packet (primitives, string, bytes, list, nested model, `When`-gated and
optional members).

```
dotnet run --project benchmarks/StreamScribe.Benchmarks -c Release
```

Notes:

- Run in **Release** (BenchmarkDotNet refuses/run warns otherwise) and expect
  the first run to take a few minutes: it builds and spawns child processes
  per benchmark.
- Results (mean time + allocated memory per operation) land in
  `BenchmarkDotNet.Artifacts/` next to the project. Compare runs by keeping
  the summary tables; there is intentionally no pass/fail gate in CI — this
  project is **not** part of `StreamScribe.sln`, so it never slows down or
  breaks the shipping build.
- For quick smoke runs use `--filter "*Serialize*"` / `--job short`.
